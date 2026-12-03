using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

// Ages in seconds rather than timestamps: they are differences on the agent's own
// clock, so a site PC with a wrong clock still reports correctly. Null means "has
// not happened since the agent started".
public record AgentDeviceHealthReport(int DeviceId, int? SecondsSinceReached, int? SecondsSinceError, string? LastError);

// Devices is optional so agents older than the health report keep working.
public record AgentHeartbeatRequest(string? AgentVersion, List<AgentDeviceHealthReport>? Devices);

public record AgentDeviceConfig(int Id, string Name, string IpAddress, int Port, string? SerialNumber);

public record AgentHeartbeatResponse(DateTime ServerTimeUtc, string TimeZoneId, List<AgentDeviceConfig> Devices);

public record AgentUsersRequest(int DeviceId, List<DeviceUserRecord> Users);

// LocalTime is the terminal's own wall clock, exactly as read from the device and
// with no offset - devices are set to office time. The server converts it, so the
// timezone rule lives in one place (BusinessTime) for every ingest path.
public record AgentPunch(string DeviceUserId, DateTime LocalTime, int VerifyMode, int InOutMode);

public record AgentPunchesRequest(int DeviceId, List<AgentPunch> Punches);

public record AgentPunchesResponse(int Received, int Inserted, int Rejected, int DayRowsWritten);

public record AgentUsersResponse(int Received);

public record AgentCommandPayload(
    int Id, AgentCommandType Type, int? DeviceId, DateOnly? FromDate, DateOnly? ToDate, int Attempt);

public record AgentCommandResultRequest(bool Success, string? Message);

// The API a Site Agent calls. Every endpoint is authenticated by the agent's API key
// and scoped to the agent's location: an agent can only read the configuration of,
// and upload data for, Agent-connected devices at its own site.
[ApiController]
[Route("api/agent")]
[Authorize(AuthenticationSchemes = AgentClaims.Scheme)]
public class AgentController(
    AttendanceDbContext db,
    DeviceSyncService syncService,
    AgentCommandService commands,
    ILogger<AgentController> logger) : ControllerBase
{
    // Bounds one request's memory in the x86 process. The agent splits larger
    // uploads; a busy terminal holds far fewer punches per day than this.
    private const int MaxRecordsPerRequest = 5000;

    // A punch dated further ahead than this is a wrong device clock, not a punch.
    private static readonly TimeSpan MaxClockAhead = TimeSpan.FromDays(1);

    // One agent reads a handful of devices; anything beyond this is not a real report.
    private const int MaxHealthReports = 200;

    // Older than this is not useful status, and keeps AddSeconds well in range.
    private const int MaxHealthAgeSeconds = 90 * 24 * 60 * 60;

    private static readonly TimeSpan HealthTimeTolerance = TimeSpan.FromSeconds(10);

    // Also the agent's "who am I and what should I read" call, made on start-up and
    // every minute: it returns the devices to pull, so device changes in the UI reach
    // the site without touching the agent's configuration.
    [HttpPost("heartbeat")]
    public async Task<ActionResult<AgentHeartbeatResponse>> Heartbeat(AgentHeartbeatRequest request, CancellationToken ct)
    {
        var agentId = User.GetAgentId();
        var locationId = User.GetAgentLocationId();

        var version = request.AgentVersion?.Trim();
        if (version is { Length: > 50 }) version = version[..50];
        await db.SiteAgents
            .Where(a => a.Id == agentId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.AgentVersion, version), ct);

        if (request.Devices is { Count: > 0 } reports)
        {
            await ApplyDeviceHealthAsync(locationId, reports, ct);
        }

        var devices = await db.Devices
            .AsNoTracking()
            .Where(d => d.LocationId == locationId && d.ConnectionType == DeviceConnectionType.Agent)
            .OrderBy(d => d.Name)
            .Select(d => new AgentDeviceConfig(d.Id, d.Name, d.IpAddress, d.Port, d.SerialNumber))
            .ToListAsync(ct);

        return new AgentHeartbeatResponse(DateTime.UtcNow, BusinessTime.IanaTimeZoneId, devices);
    }

    [HttpPost("users")]
    public async Task<ActionResult<AgentUsersResponse>> UploadUsers(AgentUsersRequest request, CancellationToken ct)
    {
        if (request.Users.Count > MaxRecordsPerRequest)
        {
            return BadRequest($"Send at most {MaxRecordsPerRequest} users per request.");
        }

        var (device, error) = await FindOwnDeviceAsync(request.DeviceId, ct);
        if (device is null) return error;

        var users = request.Users.Where(u => !string.IsNullOrWhiteSpace(u.DeviceUserId)).ToList();
        await syncService.UpsertEmployeesAsync(device.LocationId, users, ct);
        return new AgentUsersResponse(users.Count);
    }

    [HttpPost("punches")]
    public async Task<ActionResult<AgentPunchesResponse>> UploadPunches(AgentPunchesRequest request, CancellationToken ct)
    {
        if (request.Punches.Count > MaxRecordsPerRequest)
        {
            return BadRequest($"Send at most {MaxRecordsPerRequest} punches per request.");
        }

        var (device, error) = await FindOwnDeviceAsync(request.DeviceId, ct);
        if (device is null) return error;

        var latestAllowed = DateTime.UtcNow + MaxClockAhead;
        var records = new List<DeviceAttendanceRecord>(request.Punches.Count);
        var rejected = 0;
        foreach (var punch in request.Punches)
        {
            var utc = BusinessTime.ToUtc(punch.LocalTime);
            if (string.IsNullOrWhiteSpace(punch.DeviceUserId) || punch.DeviceUserId.Length > 50 || utc > latestAllowed)
            {
                rejected++;
                continue;
            }
            records.Add(new DeviceAttendanceRecord(punch.DeviceUserId.Trim(), utc, punch.VerifyMode, punch.InOutMode));
        }

        if (rejected > 0)
        {
            logger.LogWarning(
                "Agent {AgentId} sent {Rejected} unusable punches for device {DeviceId} (blank/oversized user ID or a timestamp more than {MaxAhead} ahead - check the device clock)",
                User.GetAgentId(), rejected, device.Id, MaxClockAhead);
        }

        var insert = await syncService.InsertNewLogsAsync(device, records, ct);
        device.LastSyncedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return new AgentPunchesResponse(request.Punches.Count, insert.InsertedCount, rejected, insert.DayRowsWritten);
    }

    [HttpGet("commands")]
    public async Task<ActionResult<List<AgentCommandPayload>>> TakeCommands(CancellationToken ct)
    {
        var due = await commands.TakeDueAsync(User.GetAgentId(), ct);
        return due
            .Select(c => new AgentCommandPayload(c.Id, c.Type, c.DeviceId, c.FromDate, c.ToDate, c.Attempts))
            .ToList();
    }

    [HttpPost("commands/{id:int}/result")]
    public async Task<IActionResult> ReportResult(int id, AgentCommandResultRequest request, CancellationToken ct)
    {
        var found = await commands.CompleteAsync(User.GetAgentId(), id, request.Success, request.Message, ct);
        return found ? NoContent() : NotFound();
    }

    // Times only ever move forward, so a restarted agent (which reports nothing until
    // it has read each device again) never erases what is already known.
    private async Task ApplyDeviceHealthAsync(int locationId, List<AgentDeviceHealthReport> reports, CancellationToken ct)
    {
        var byId = reports
            .Take(MaxHealthReports)
            .GroupBy(r => r.DeviceId)
            .ToDictionary(g => g.Key, g => g.Last());
        var ids = byId.Keys.ToList();

        var devices = await db.Devices
            .Where(d => ids.Contains(d.Id)
                && d.LocationId == locationId
                && d.ConnectionType == DeviceConnectionType.Agent)
            .ToListAsync(ct);
        if (devices.Count == 0) return;

        var now = DateTime.UtcNow;
        foreach (var device in devices)
        {
            var report = byId[device.Id];

            if (ToUtc(report.SecondsSinceReached, now) is { } reached && IsNewer(reached, device.LastReachedAt))
            {
                device.LastReachedAt = reached;
            }

            if (ToUtc(report.SecondsSinceError, now) is { } failed && IsNewer(failed, device.LastErrorAt))
            {
                device.LastErrorAt = failed;
                var message = string.IsNullOrWhiteSpace(report.LastError) ? "Read failed" : report.LastError.Trim();
                device.LastError = message.Length > Device.MaxErrorLength ? message[..Device.MaxErrorLength] : message;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    // The same event is re-reported every heartbeat and its computed time jitters by
    // the request latency; ignoring tiny moves keeps each heartbeat from rewriting
    // every device row.
    private static bool IsNewer(DateTime candidate, DateTime? current) =>
        current is not { } existing || candidate - existing > HealthTimeTolerance;

    private static DateTime? ToUtc(int? secondsAgo, DateTime now) => secondsAgo switch
    {
        null => null,
        < 0 => now,
        > MaxHealthAgeSeconds => null,
        { } s => now.AddSeconds(-s),
    };

    // A device the calling agent may write for: at its location, and configured to be
    // read through an agent. A device at another site reads as "not found" rather
    // than "forbidden", so one site's key cannot probe another site's device IDs.
    private async Task<(Device? Device, ActionResult Error)> FindOwnDeviceAsync(int deviceId, CancellationToken ct)
    {
        var locationId = User.GetAgentLocationId();
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.LocationId == locationId, ct);
        if (device is null) return (null, NotFound("No such device at this agent's location."));

        if (device.ConnectionType != DeviceConnectionType.Agent)
        {
            return (null, Conflict($"{device.Name} is not set to connect through a Site Agent."));
        }
        return (device, NoContent());
    }
}

using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record AgentHeartbeatRequest(string? AgentVersion);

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

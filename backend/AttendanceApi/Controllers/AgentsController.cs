using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record CreateAgentRequest(string Name, int LocationId);

public record SiteAgentResponse(
    int Id,
    string Name,
    int LocationId,
    string LocationName,
    string KeyPrefix,
    DateTime CreatedAt,
    DateTime? LastSeenAt,
    string? AgentVersion,
    string Status,
    int DeviceCount,
    int DevicesNeedingAttention,
    int OpenCommandCount);

// The agent plus the devices it reads, each with its health.
public record SiteAgentDetailResponse(SiteAgentResponse Agent, List<DeviceResponse> Devices);

// The only response that ever contains the API key. It is not stored, so it cannot
// be shown again - a lost key is replaced with rotate-key.
public record AgentKeyResponse(SiteAgentResponse Agent, string ApiKey);

public record AgentCommandResponse(
    int Id,
    AgentCommandType Type,
    int? DeviceId,
    string? DeviceName,
    DateOnly? FromDate,
    DateOnly? ToDate,
    AgentCommandStatus Status,
    int Attempts,
    DateTime CreatedAt,
    DateTime? SentAt,
    DateTime? CompletedAt,
    string? ResultMessage);

// Operator-facing management of Site Agents: issue and rotate their keys, see when
// each last checked in and how its devices are doing, and queue work for them.
[ApiController]
[Route("api/agents")]
public class AgentsController(AttendanceDbContext db, AgentCommandService commands) : ControllerBase
{
    private const int MaxNameLength = 100;
    private const int DefaultCommandHistory = 20;
    private const int MaxCommandHistory = 100;

    private record DeviceStats(int Count, int NeedingAttention);

    [HttpGet]
    public async Task<ActionResult<List<SiteAgentResponse>>> GetAll(CancellationToken ct)
    {
        var rows = await db.SiteAgents
            .AsNoTracking()
            .OrderBy(a => a.Location!.Name)
            .ThenBy(a => a.Name)
            .Select(a => new
            {
                Agent = a,
                LocationName = a.Location!.Name,
                OpenCommandCount = db.AgentCommands.Count(c => c.SiteAgentId == a.Id
                    && (c.Status == AgentCommandStatus.Pending || c.Status == AgentCommandStatus.Sent)),
            })
            .ToListAsync(ct);

        var stats = await AgentDeviceStatsAsync(null, ct);
        var now = DateTime.UtcNow;
        return rows
            .Select(r => ToResponse(r.Agent, r.LocationName, stats.GetValueOrDefault(r.Agent.LocationId), r.OpenCommandCount, now))
            .ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<SiteAgentDetailResponse>> Get(int id, CancellationToken ct)
    {
        var row = await db.SiteAgents
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new { Agent = a, LocationName = a.Location!.Name })
            .FirstOrDefaultAsync(ct);
        if (row is null) return NotFound();

        var devices = await DeviceResponses.ListAsync(
            db,
            db.Devices.Where(d => d.LocationId == row.Agent.LocationId && d.ConnectionType == DeviceConnectionType.Agent),
            ct);
        var stats = new DeviceStats(devices.Count, devices.Count(d => DeviceHealth.NeedsAttention(d.Health)));
        var openCommands = await CountOpenCommandsAsync(id, ct);

        return new SiteAgentDetailResponse(
            ToResponse(row.Agent, row.LocationName, stats, openCommands, DateTime.UtcNow), devices);
    }

    [HttpPost]
    public async Task<ActionResult<AgentKeyResponse>> Create(CreateAgentRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) return BadRequest("Name is required.");
        if (name.Length > MaxNameLength) return BadRequest($"Name must be at most {MaxNameLength} characters.");

        var location = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == request.LocationId, ct);
        if (location is null) return BadRequest("Choose the location this agent is installed at.");

        var key = AgentApiKey.Generate();
        var agent = new SiteAgent
        {
            Name = name,
            LocationId = location.Id,
            ApiKeyHash = AgentApiKey.Hash(key),
            KeyPrefix = AgentApiKey.DisplayPrefix(key),
            CreatedAt = DateTime.UtcNow,
        };
        db.SiteAgents.Add(agent);
        await db.SaveChangesAsync(ct);

        var stats = await AgentDeviceStatsAsync(location.Id, ct);
        return CreatedAtAction(
            nameof(Get),
            new { id = agent.Id },
            new AgentKeyResponse(
                ToResponse(agent, location.Name, stats.GetValueOrDefault(location.Id), 0, DateTime.UtcNow), key));
    }

    // Issues a new key and invalidates the old one immediately - the installed agent
    // stops authenticating until its configuration is updated with the new key.
    [HttpPost("{id:int}/rotate-key")]
    public async Task<ActionResult<AgentKeyResponse>> RotateKey(int id, CancellationToken ct)
    {
        var agent = await db.SiteAgents.Include(a => a.Location).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (agent is null) return NotFound();

        var key = AgentApiKey.Generate();
        agent.ApiKeyHash = AgentApiKey.Hash(key);
        agent.KeyPrefix = AgentApiKey.DisplayPrefix(key);
        await db.SaveChangesAsync(ct);

        var stats = await AgentDeviceStatsAsync(agent.LocationId, ct);
        var openCommands = await CountOpenCommandsAsync(agent.Id, ct);
        return new AgentKeyResponse(
            ToResponse(agent, agent.Location?.Name ?? "", stats.GetValueOrDefault(agent.LocationId), openCommands,
                DateTime.UtcNow),
            key);
    }

    // Revokes the agent's key at once and drops its queued commands. Punches it
    // already uploaded stay - they belong to the devices, not the agent.
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var deleted = await db.SiteAgents.Where(a => a.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? NotFound() : NoContent();
    }

    [HttpGet("{id:int}/commands")]
    public async Task<ActionResult<List<AgentCommandResponse>>> GetCommands(
        int id, [FromQuery] int take = DefaultCommandHistory, CancellationToken ct = default)
    {
        if (!await db.SiteAgents.AnyAsync(a => a.Id == id, ct)) return NotFound();

        take = Math.Clamp(take, 1, MaxCommandHistory);
        return await db.AgentCommands
            .AsNoTracking()
            .Where(c => c.SiteAgentId == id)
            .OrderByDescending(c => c.Id)
            .Take(take)
            .Select(c => new AgentCommandResponse(
                c.Id, c.Type, c.DeviceId, c.Device == null ? null : c.Device.Name, c.FromDate, c.ToDate,
                c.Status, c.Attempts, c.CreatedAt, c.SentAt, c.CompletedAt, c.ResultMessage))
            .ToListAsync(ct);
    }

    [HttpPost("{id:int}/commands")]
    public async Task<ActionResult<AgentCommandResponse>> QueueCommand(
        int id, QueueCommandRequest request, CancellationToken ct)
    {
        try
        {
            var c = await commands.QueueAsync(id, request, ct);
            var deviceName = c.DeviceId is { } deviceId
                ? await db.Devices.Where(d => d.Id == deviceId).Select(d => d.Name).FirstOrDefaultAsync(ct)
                : null;

            return CreatedAtAction(nameof(GetCommands), new { id }, new AgentCommandResponse(
                c.Id, c.Type, c.DeviceId, deviceName, c.FromDate, c.ToDate,
                c.Status, c.Attempts, c.CreatedAt, c.SentAt, c.CompletedAt, c.ResultMessage));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidAgentCommandException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    // Agent-connected devices per location, and how many of them need attention.
    // locationId narrows it to one location; null covers every location.
    private async Task<Dictionary<int, DeviceStats>> AgentDeviceStatsAsync(int? locationId, CancellationToken ct)
    {
        var query = db.Devices.Where(d => d.ConnectionType == DeviceConnectionType.Agent);
        if (locationId is { } only) query = query.Where(d => d.LocationId == only);

        var devices = await DeviceResponses.ListAsync(db, query, ct);
        return devices
            .GroupBy(d => d.LocationId)
            .ToDictionary(
                g => g.Key,
                g => new DeviceStats(g.Count(), g.Count(d => DeviceHealth.NeedsAttention(d.Health))));
    }

    private Task<int> CountOpenCommandsAsync(int agentId, CancellationToken ct) =>
        db.AgentCommands.CountAsync(c => c.SiteAgentId == agentId
            && (c.Status == AgentCommandStatus.Pending || c.Status == AgentCommandStatus.Sent), ct);

    private static SiteAgentResponse ToResponse(
        SiteAgent a, string locationName, DeviceStats? stats, int openCommandCount, DateTime now) => new(
        a.Id, a.Name, a.LocationId, locationName, a.KeyPrefix, a.CreatedAt, a.LastSeenAt, a.AgentVersion,
        ResolveStatus(a.LastSeenAt, now), stats?.Count ?? 0, stats?.NeedingAttention ?? 0, openCommandCount);

    private static string ResolveStatus(DateTime? lastSeenAt, DateTime now)
    {
        if (lastSeenAt is null) return "never";
        return AgentPresence.IsOnline(lastSeenAt, now) ? "online" : "offline";
    }
}

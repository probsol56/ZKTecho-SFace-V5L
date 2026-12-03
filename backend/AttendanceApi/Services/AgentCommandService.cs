using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

public record QueueCommandRequest(AgentCommandType Type, int? DeviceId, DateOnly? FromDate, DateOnly? ToDate);

// Thrown for a command that can never be valid as asked - the caller's input, not a
// server fault. Controllers turn it into a 400.
public class InvalidAgentCommandException(string message) : Exception(message);

public class AgentCommandService(AttendanceDbContext db, ILogger<AgentCommandService> logger)
{
    // Re-downloads are an exception path for a few days at a time, and a device log
    // is read in one go on the agent - keep a single command bounded.
    public const int MaxDownloadDays = 31;

    // A command the agent took but never reported on - it crashed, lost the network,
    // or was restarted - goes out again after this long.
    public static readonly TimeSpan RedeliverAfter = TimeSpan.FromMinutes(10);

    public async Task<AgentCommand> QueueAsync(int agentId, QueueCommandRequest request, CancellationToken ct)
    {
        var agent = await db.SiteAgents.AsNoTracking().FirstOrDefaultAsync(a => a.Id == agentId, ct)
            ?? throw new KeyNotFoundException($"Site agent {agentId} not found.");

        if (!Enum.IsDefined(request.Type)) throw new InvalidAgentCommandException("Unknown command type.");

        if (request.DeviceId is { } deviceId)
        {
            var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId, ct);
            if (device is null || device.LocationId != agent.LocationId)
            {
                throw new InvalidAgentCommandException("That device is not at this agent's location.");
            }
            if (device.ConnectionType != DeviceConnectionType.Agent)
            {
                throw new InvalidAgentCommandException(
                    $"{device.Name} is not connected through a Site Agent. Change its connection type first.");
            }
        }

        var (from, to) = request.Type == AgentCommandType.DownloadLogs
            ? ValidateRange(request.FromDate, request.ToDate)
            : (null, null);

        var command = new AgentCommand
        {
            SiteAgentId = agentId,
            Type = request.Type,
            DeviceId = request.DeviceId,
            FromDate = from,
            ToDate = to,
            Status = AgentCommandStatus.Pending,
            CreatedAt = DateTime.UtcNow,
        };
        db.AgentCommands.Add(command);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Queued {Type} command {CommandId} for agent {AgentId} (device {DeviceId}, {From}..{To})",
            command.Type, command.Id, agentId, command.DeviceId, from, to);
        return command;
    }

    // Hands the agent everything it should work on now: new commands, plus ones it
    // took earlier but never finished. Commands delivered MaxAttempts times are
    // expired instead of looping forever on an agent that keeps dying on them.
    public async Task<List<AgentCommand>> TakeDueAsync(int agentId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var redeliverBefore = now - RedeliverAfter;

        var due = await db.AgentCommands
            .Where(c => c.SiteAgentId == agentId
                && (c.Status == AgentCommandStatus.Pending
                    || (c.Status == AgentCommandStatus.Sent && c.SentAt < redeliverBefore)))
            .OrderBy(c => c.Id)
            .ToListAsync(ct);

        var deliver = new List<AgentCommand>();
        foreach (var command in due)
        {
            if (command.Attempts >= AgentCommand.MaxAttempts)
            {
                command.Status = AgentCommandStatus.Expired;
                command.CompletedAt = now;
                command.ResultMessage = $"No result after {AgentCommand.MaxAttempts} deliveries.";
                logger.LogWarning("Agent command {CommandId} expired after {Attempts} deliveries", command.Id, command.Attempts);
                continue;
            }

            command.Status = AgentCommandStatus.Sent;
            command.SentAt = now;
            command.Attempts++;
            deliver.Add(command);
        }

        await db.SaveChangesAsync(ct);
        return deliver;
    }

    // Idempotent: a result reported twice (the agent retried after a timeout) keeps
    // the first. Returns false when the command does not belong to this agent.
    public async Task<bool> CompleteAsync(
        int agentId, int commandId, bool success, string? message, CancellationToken ct)
    {
        var command = await db.AgentCommands.FirstOrDefaultAsync(c => c.Id == commandId && c.SiteAgentId == agentId, ct);
        if (command is null) return false;

        if (command.Status is AgentCommandStatus.Succeeded or AgentCommandStatus.Failed or AgentCommandStatus.Expired)
        {
            return true;
        }

        command.Status = success ? AgentCommandStatus.Succeeded : AgentCommandStatus.Failed;
        command.CompletedAt = DateTime.UtcNow;
        command.ResultMessage = Truncate(message, 1000);
        await db.SaveChangesAsync(ct);

        if (!success)
        {
            logger.LogWarning("Agent {AgentId} reported command {CommandId} failed: {Message}", agentId, commandId, command.ResultMessage);
        }
        return true;
    }

    private static (DateOnly? From, DateOnly? To) ValidateRange(DateOnly? from, DateOnly? to)
    {
        if (from is null || to is null) throw new InvalidAgentCommandException("A download needs a from and to date.");
        if (to < from) throw new InvalidAgentCommandException("The end date must not be before the start date.");
        if (to > BusinessTime.Today()) throw new InvalidAgentCommandException("The end date must not be in the future.");

        var days = to.Value.DayNumber - from.Value.DayNumber + 1;
        if (days > MaxDownloadDays)
        {
            throw new InvalidAgentCommandException($"A download can cover at most {MaxDownloadDays} days.");
        }
        return (from, to);
    }

    private static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}

using System.Text.Json.Serialization;

namespace AttendanceApi.Models;

// Stored as ints - never renumber.
[JsonConverter(typeof(JsonStringEnumConverter<AgentCommandType>))]
public enum AgentCommandType
{
    // Re-read the device's attendance log for [From, To] and upload it. How a past
    // day gets re-downloaded from a site the server cannot reach.
    DownloadLogs = 1,

    // Re-read the device's user list and upload it.
    SyncUsers = 2,
}

[JsonConverter(typeof(JsonStringEnumConverter<AgentCommandStatus>))]
public enum AgentCommandStatus
{
    Pending = 0,
    Sent = 1,
    Succeeded = 2,
    Failed = 3,

    // Delivered MaxAttempts times without a result - the agent kept dying or
    // dropping it. Not retried further.
    Expired = 4,
}

// Work queued for one Site Agent, delivered when the agent polls. The agent can be
// offline for hours, so commands wait rather than fail.
public class AgentCommand
{
    public const int MaxAttempts = 3;

    public int Id { get; set; }

    public int SiteAgentId { get; set; }
    public SiteAgent? SiteAgent { get; set; }

    public AgentCommandType Type { get; set; }

    // Which device to act on. Null means every agent-connected device at the
    // agent's location.
    public int? DeviceId { get; set; }
    public Device? Device { get; set; }

    // Business (Dhaka) dates, inclusive. Only used by DownloadLogs.
    public DateOnly? FromDate { get; set; }
    public DateOnly? ToDate { get; set; }

    public AgentCommandStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ResultMessage { get; set; }
}

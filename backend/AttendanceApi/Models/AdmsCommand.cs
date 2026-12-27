using System.Text.Json.Serialization;

namespace AttendanceApi.Models;

// Stored as ints - never renumber.
[JsonConverter(typeof(JsonStringEnumConverter<AdmsCommandStatus>))]
public enum AdmsCommandStatus
{
    Pending = 0,
    Sent = 1,
    Succeeded = 2,
    Failed = 3,
}

// Outbound command queued for an ADMS-connected terminal, delivered on its next
// GET /iclock/getrequest poll as "C:<Id>:<CommandText>" and confirmed when the
// terminal posts "ID=<Id>&Return=<code>" to POST /iclock/devicecmd.
public class AdmsCommand
{
    public int Id { get; set; }

    public int DeviceId { get; set; }
    public Device? Device { get; set; }

    public required string CommandText { get; set; }
    public required string Description { get; set; }

    public string? DeviceUserId { get; set; }
    public string? BatchId { get; set; }

    public AdmsCommandStatus Status { get; set; }
    public int? ReturnCode { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

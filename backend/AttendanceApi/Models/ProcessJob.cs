using System.Text.Json.Serialization;

namespace AttendanceApi.Models;

// Stored as ints - never renumber.
[JsonConverter(typeof(JsonStringEnumConverter<ProcessJobStatus>))]
public enum ProcessJobStatus
{
    Queued = 0,
    Downloading = 1,
    Processing = 2,
    Succeeded = 3,

    // Processed, but at least one device's data could not be refreshed first -
    // its days may be missing punches. The steps say which and why.
    Partial = 4,

    Failed = 5,
}

[JsonConverter(typeof(JsonStringEnumConverter<ProcessStepStatus>))]
public enum ProcessStepStatus
{
    Pending = 0,

    // Download requested from the site's agent; waiting for its result.
    Waiting = 1,

    Succeeded = 2,
    Failed = 3,

    // Nothing to do for this device (e.g. ADMS pushes on its own), or it could not
    // be asked (no agent at the location, agent offline). Message says which.
    Skipped = 4,

    TimedOut = 5,
}

// One "process attendance for these dates at these locations" request: optionally
// re-download the range from every device first, then rebuild the daily summaries.
// Replaces running a download app and then a processing app by hand.
public class ProcessJob
{
    public int Id { get; set; }

    // Business (Dhaka) dates, inclusive.
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }
    public bool Redownload { get; set; }

    public ProcessJobStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? Message { get; set; }

    public int DaysProcessed { get; set; }
    public int RowsWritten { get; set; }
    public int AbsencesCreated { get; set; }

    public List<ProcessJobLocation> Locations { get; set; } = [];
    public List<ProcessJobStep> Steps { get; set; } = [];
}

public class ProcessJobLocation
{
    public int ProcessJobId { get; set; }
    public int LocationId { get; set; }
    public Location? Location { get; set; }
}

// The download step for one device. DeviceName is a snapshot so a job's history
// still reads correctly after the device is renamed or removed.
public class ProcessJobStep
{
    public int Id { get; set; }
    public int ProcessJobId { get; set; }

    public int? DeviceId { get; set; }
    public required string DeviceName { get; set; }
    public DeviceConnectionType ConnectionType { get; set; }

    public int? AgentCommandId { get; set; }

    public ProcessStepStatus Status { get; set; }
    public string? Message { get; set; }
}

using System.Text.Json.Serialization;
using SiteAgent.Devices;

namespace SiteAgent.Server;

// Wire contracts of the server's /api/agent/* endpoints (AgentController.cs).
// JSON is camelCase both ways (JsonSerializerDefaults.Web).

// Seconds since the agent last read the device / last failed to; null when that has
// not happened since the agent started.
public record DeviceHealthReport(int DeviceId, int? SecondsSinceReached, int? SecondsSinceError, string? LastError);

public record HeartbeatRequest(string AgentVersion, List<DeviceHealthReport> Devices);

public record AgentDeviceConfig(int Id, string Name, string IpAddress, int Port, string? SerialNumber);

public record HeartbeatResponse(DateTime ServerTimeUtc, string TimeZoneId, List<AgentDeviceConfig> Devices);

public record UsersRequest(int DeviceId, IReadOnlyList<DeviceUser> Users);

public record UsersResponse(int Received);

public record PunchesRequest(int DeviceId, IReadOnlyList<DevicePunch> Punches);

public record PunchesResponse(int Received, int Inserted, int Rejected, int DayRowsWritten);

[JsonConverter(typeof(JsonStringEnumConverter<AgentCommandType>))]
public enum AgentCommandType
{
    DownloadLogs = 1,
    SyncUsers = 2,
}

public record AgentCommand(int Id, AgentCommandType Type, int? DeviceId, DateOnly? FromDate, DateOnly? ToDate, int Attempt);

public record CommandResultRequest(bool Success, string? Message);

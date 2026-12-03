namespace AttendanceApi.Models;

public class Device
{
    public const int MaxErrorLength = 500;

    public int Id { get; set; }
    public required string Name { get; set; }
    public required string IpAddress { get; set; }
    public int Port { get; set; } = 4370;
    public string? SerialNumber { get; set; }

    // When punches were last stored for this device. A Site Agent only uploads when
    // there is something new, so overnight this ages even though the device is fine -
    // LastReachedAt is what says "the device is alive".
    public DateTime? LastSyncedAt { get; set; }

    // Reported by the Site Agent (Agent-connected devices only): when it last read the
    // device successfully, and when and why a read last failed. The device counts as
    // unreachable while LastErrorAt is newer than LastReachedAt.
    public DateTime? LastReachedAt { get; set; }
    public DateTime? LastErrorAt { get; set; }
    public string? LastError { get; set; }

    public int LocationId { get; set; }
    public Location? Location { get; set; }

    public DeviceConnectionType ConnectionType { get; set; } = DeviceConnectionType.Direct;

    public List<AttendanceLog> AttendanceLogs { get; set; } = [];
}

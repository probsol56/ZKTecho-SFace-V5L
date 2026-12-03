namespace SiteAgent.Devices;

public record DeviceUser(string DeviceUserId, string Name, string? CardNumber, int Role);

// LocalTime is the terminal's own wall clock, untouched. The server owns the
// timezone rule and converts it; the agent never guesses at offsets.
public record DevicePunch(string DeviceUserId, DateTime LocalTime, int VerifyMode, int InOutMode);

public record DeviceTarget(int Id, string Name, string IpAddress, int Port);

// Reads one terminal. Implementations connect per call and always disconnect, so a
// device that drops off the network cannot leave a dangling session behind.
public interface IDeviceReader
{
    Task<IReadOnlyList<DeviceUser>> ReadUsersAsync(DeviceTarget device, CancellationToken ct);

    // The terminal's whole attendance log. zkemkeeper cannot filter on the device
    // side across all firmwares, so callers filter by time themselves.
    Task<IReadOnlyList<DevicePunch>> ReadPunchesAsync(DeviceTarget device, CancellationToken ct);
}

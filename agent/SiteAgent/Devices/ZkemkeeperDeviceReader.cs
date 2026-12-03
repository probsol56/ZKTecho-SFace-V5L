using System.Runtime.InteropServices;
using zkemkeeper;

namespace SiteAgent.Devices;

// Reads a ZKTeco terminal (SpeedFace-V5L and other standalone models) over TCP:4370
// with the zkemkeeper COM SDK - the same calls as the API's ZkemkeeperDeviceClient,
// minus template transfer, and returning device-local times instead of UTC.
//
// The SDK's reads are cursor-based: ReadAllUserID / ReadGeneralLogData load the
// whole table into the connection's buffer, then SSR_Get* drain it row by row.
public class ZkemkeeperDeviceReader(ILogger<ZkemkeeperDeviceReader> logger) : IDeviceReader
{
    // After Connect_Net opens a single-device session the SDK addresses it as 1.
    private const int MachineNumber = 1;

    public Task<IReadOnlyList<DeviceUser>> ReadUsersAsync(DeviceTarget device, CancellationToken ct) =>
        RunAsync(device, ct, zk =>
        {
            var users = new List<DeviceUser>();
            if (!zk.ReadAllUserID(MachineNumber)) return users;

            while (zk.SSR_GetAllUserInfo(MachineNumber, out var userId, out var name, out _, out var privilege, out _))
            {
                zk.GetStrCardNumber(out var cardNumber);
                users.Add(new DeviceUser(
                    userId.Trim(),
                    string.IsNullOrWhiteSpace(name) ? userId.Trim() : name.Trim(),
                    string.IsNullOrWhiteSpace(cardNumber) || cardNumber == "0" ? null : cardNumber,
                    privilege));
            }
            return users;
        });

    public Task<IReadOnlyList<DevicePunch>> ReadPunchesAsync(DeviceTarget device, CancellationToken ct) =>
        RunAsync(device, ct, zk =>
        {
            var punches = new List<DevicePunch>();
            if (!zk.ReadGeneralLogData(MachineNumber)) return punches;

            var workCode = 0; // [in, out] - the SDK ignores it as input
            while (zk.SSR_GetGeneralLogData(
                       MachineNumber, out var userId, out var verifyMode, out var inOutMode,
                       out var year, out var month, out var day, out var hour, out var minute, out var second,
                       ref workCode))
            {
                punches.Add(new DevicePunch(
                    userId.Trim(), new DateTime(year, month, day, hour, minute, second), verifyMode, inOutMode));
            }
            return punches;
        });

    // COM calls block and cannot be cancelled once started, so cancellation is only
    // honoured before connecting. Task.Run keeps the blocking I/O off the caller.
    private Task<IReadOnlyList<T>> RunAsync<T>(DeviceTarget device, CancellationToken ct, Func<CZKEMClass, List<T>> read)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run<IReadOnlyList<T>>(() =>
        {
            var zk = new CZKEMClass();
            try
            {
                if (!zk.Connect_Net(device.IpAddress, device.Port))
                {
                    var errorCode = 0;
                    zk.GetLastError(ref errorCode);
                    throw new DeviceUnreachableException(
                        $"Could not connect to {device.Name} at {device.IpAddress}:{device.Port} (SDK error {errorCode}).");
                }

                try
                {
                    return read(zk);
                }
                finally
                {
                    zk.Disconnect();
                }
            }
            finally
            {
                // The service runs for months; leaked RCWs would pin a COM object
                // and its socket per read.
                Marshal.FinalReleaseComObject(zk);
                logger.LogDebug("Released zkemkeeper session for {Device}", device.Name);
            }
        }, ct);
    }
}

public class DeviceUnreachableException(string message) : Exception(message);

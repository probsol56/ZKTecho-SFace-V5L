namespace SiteAgent.Devices;

// A fake terminal for demos and testing - enabled with SiteAgent:UseSimulator.
//
// Every value is derived from (device id, user, date), never from a random source,
// so reading the same device twice returns exactly the same punches - just as a real
// terminal does - and the server's de-duplication is exercised realistically.
// Punches appear as the clock passes them: a check-out at 17:40 only exists after
// 17:40 local time.
public class SimulatedDeviceReader(TimeProvider clock) : IDeviceReader
{
    private const int UsersPerDevice = 8;
    private const int HistoryDays = 45;

    private static readonly string[] Names =
    [
        "Rahim Uddin", "Karim Hossain", "Nusrat Jahan", "Farhana Akter",
        "Tanvir Ahmed", "Sadia Islam", "Mahmud Hasan", "Ayesha Siddiqua",
    ];

    // Friday and Saturday, matching the default office weekend.
    private static readonly DayOfWeek[] Weekend = [DayOfWeek.Friday, DayOfWeek.Saturday];

    private static readonly TimeZoneInfo OfficeZone = ResolveOfficeZone();

    public Task<IReadOnlyList<DeviceUser>> ReadUsersAsync(DeviceTarget device, CancellationToken ct)
    {
        IReadOnlyList<DeviceUser> users = Enumerable.Range(0, UsersPerDevice)
            .Select(i => new DeviceUser(UserId(device, i), Names[i % Names.Length], null, 0))
            .ToList();
        return Task.FromResult(users);
    }

    public Task<IReadOnlyList<DevicePunch>> ReadPunchesAsync(DeviceTarget device, CancellationToken ct)
    {
        var nowLocal = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), OfficeZone).DateTime;
        var today = DateOnly.FromDateTime(nowLocal);

        var punches = new List<DevicePunch>();
        for (var date = today.AddDays(-HistoryDays); date <= today; date = date.AddDays(1))
        {
            if (Weekend.Contains(date.DayOfWeek)) continue;

            for (var i = 0; i < UsersPerDevice; i++)
            {
                var seed = Seed(device.Id, i, date);
                if (seed % 17 == 0) continue; // roughly one absence in seventeen days

                // Arrivals spread 08:40-09:34 (some late), departures 17:20-18:49.
                var checkIn = date.ToDateTime(new TimeOnly(8, 40)).AddMinutes(seed % 55);
                var checkOut = date.ToDateTime(new TimeOnly(17, 20)).AddMinutes(seed / 7 % 90);

                if (checkIn <= nowLocal) punches.Add(new DevicePunch(UserId(device, i), checkIn, 15, 0));
                if (checkOut <= nowLocal && seed % 23 != 0) // the odd forgotten check-out
                {
                    punches.Add(new DevicePunch(UserId(device, i), checkOut, 15, 1));
                }
            }
        }

        return Task.FromResult<IReadOnlyList<DevicePunch>>(punches);
    }

    // Distinct per device so two simulated sites never share people.
    private static string UserId(DeviceTarget device, int index) => $"{device.Id}{index + 1:00}";

    // Stable across processes and runs, unlike string.GetHashCode.
    private static int Seed(int deviceId, int userIndex, DateOnly date)
    {
        unchecked
        {
            var h = 17;
            h = h * 31 + deviceId;
            h = h * 31 + userIndex;
            h = h * 31 + date.DayNumber;
            return h & int.MaxValue;
        }
    }

    private static TimeZoneInfo ResolveOfficeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Dhaka");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Bangladesh Standard Time");
        }
    }
}

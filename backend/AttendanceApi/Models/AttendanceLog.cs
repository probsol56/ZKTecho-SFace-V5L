namespace AttendanceApi.Models;

// One punch exactly as the terminal reported it: "user ID X punched on device Y at
// time Z". Its identity is (DeviceId, DeviceUserId, Timestamp) - never the employee,
// because a punch can arrive before the user record it belongs to (ADMS pushes them
// separately, and a site may enroll someone between two syncs).
//
// EmployeeId is null until a matching employee exists at the device's location.
// DeviceSyncService links such unmatched punches as soon as that employee is synced.
public class AttendanceLog
{
    public int Id { get; set; }
    public required string DeviceUserId { get; set; }
    public int? EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public int DeviceId { get; set; }
    public Device Device { get; set; } = null!;
    public required DateTime Timestamp { get; set; }
    public int VerifyMode { get; set; }
    public int InOutMode { get; set; }
}

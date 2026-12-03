namespace AttendanceApi.Models;

// Keyed by (LocationId, DeviceUserId). Each site enrolls its own staff, so a
// terminal user ID is only unique within one location. Inside a location the same
// person carries the same ID on every unit, so one row covers all of its devices.
public class Employee
{
    public int Id { get; set; }
    public required string DeviceUserId { get; set; }
    public required string Name { get; set; }
    public string? CardNumber { get; set; }
    public int Role { get; set; }

    // Taken from the device the person was synced from - sync never moves it.
    public int LocationId { get; set; }
    public Location? Location { get; set; }

    // Drive absence generation: a day with no punch only counts against someone who
    // is still employed and had already joined. Device sync never clears these.
    public bool IsActive { get; set; } = true;
    public DateOnly? JoinDate { get; set; }

    public List<AttendanceLog> AttendanceLogs { get; set; } = [];
}

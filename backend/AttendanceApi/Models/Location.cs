namespace AttendanceApi.Models;

// A physical site with its own devices and its own staff. Employee IDs are only
// unique within a location: PIN 101 at two sites is two different people.
//
// Deliberately has no Devices/Employees collections - entities are returned
// straight from some endpoints, and a back-reference would make the JSON cyclic.
public class Location
{
    public const int DefaultId = 1;

    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Address { get; set; }
}

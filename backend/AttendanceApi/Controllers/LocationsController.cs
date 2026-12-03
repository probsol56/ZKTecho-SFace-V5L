using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record SaveLocationRequest(string Name, string? Address);

public record LocationResponse(int Id, string Name, string? Address, int DeviceCount, int EmployeeCount);

[ApiController]
[Route("api/[controller]")]
public class LocationsController(AttendanceDbContext db) : ControllerBase
{
    private const int MaxNameLength = 100;
    private const int MaxAddressLength = 250;

    [HttpGet]
    public async Task<ActionResult<List<LocationResponse>>> GetAll(CancellationToken ct)
    {
        return await db.Locations
            .AsNoTracking()
            .OrderBy(l => l.Name)
            .Select(l => new LocationResponse(
                l.Id,
                l.Name,
                l.Address,
                db.Devices.Count(d => d.LocationId == l.Id),
                db.Employees.Count(e => e.LocationId == l.Id)))
            .ToListAsync(ct);
    }

    [HttpPost]
    public async Task<ActionResult<LocationResponse>> Create(SaveLocationRequest request, CancellationToken ct)
    {
        var error = await ValidateAsync(request, excludeId: null, ct);
        if (error is not null) return error;

        var location = new Location { Name = request.Name.Trim(), Address = NormalizeAddress(request.Address) };
        db.Locations.Add(location);
        await db.SaveChangesAsync(ct);

        return CreatedAtAction(
            nameof(GetAll),
            new { id = location.Id },
            new LocationResponse(location.Id, location.Name, location.Address, 0, 0));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<LocationResponse>> Update(int id, SaveLocationRequest request, CancellationToken ct)
    {
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (location is null) return NotFound();

        var error = await ValidateAsync(request, excludeId: id, ct);
        if (error is not null) return error;

        location.Name = request.Name.Trim();
        location.Address = NormalizeAddress(request.Address);
        await db.SaveChangesAsync(ct);

        return new LocationResponse(
            location.Id,
            location.Name,
            location.Address,
            await db.Devices.CountAsync(d => d.LocationId == id, ct),
            await db.Employees.CountAsync(e => e.LocationId == id, ct));
    }

    // Only an empty location can go. Devices and employees are never cascaded away:
    // they carry punch history, and moving them is an explicit operator decision.
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var location = await db.Locations.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (location is null) return NotFound();

        var deviceCount = await db.Devices.CountAsync(d => d.LocationId == id, ct);
        var employeeCount = await db.Employees.CountAsync(e => e.LocationId == id, ct);
        if (deviceCount > 0 || employeeCount > 0)
        {
            return Conflict(
                $"{location.Name} still has {deviceCount} device(s) and {employeeCount} employee(s). " +
                "Move or remove them before deleting the location.");
        }

        db.Locations.Remove(location);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<ActionResult?> ValidateAsync(SaveLocationRequest request, int? excludeId, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) return BadRequest("Name is required.");
        if (name.Length > MaxNameLength) return BadRequest($"Name must be at most {MaxNameLength} characters.");
        if ((request.Address?.Trim().Length ?? 0) > MaxAddressLength)
        {
            return BadRequest($"Address must be at most {MaxAddressLength} characters.");
        }

        // Case-insensitive so "Dhaka" and "dhaka" cannot both exist; the unique index
        // only catches exact duplicates.
        var lowered = name.ToLower();
        var taken = await db.Locations.AnyAsync(
            l => l.Name.ToLower() == lowered && (excludeId == null || l.Id != excludeId), ct);

        return taken ? Conflict($"A location named \"{name}\" already exists.") : null;
    }

    private static string? NormalizeAddress(string? address) =>
        string.IsNullOrWhiteSpace(address) ? null : address.Trim();
}

using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record UpdateEmployeeRequest(string Name, bool IsActive, DateOnly? JoinDate);

public record EmployeeResponse(
    int Id,
    string DeviceUserId,
    string Name,
    string? CardNumber,
    int Role,
    bool IsActive,
    DateOnly? JoinDate,
    int LocationId,
    string LocationName);

[ApiController]
[Route("api/[controller]")]
public class EmployeesController(AttendanceDbContext db) : ControllerBase
{
    private const int MaxPageSize = 200;
    private const int DefaultPageSize = 20;

    [HttpGet]
    public async Task<ActionResult<PagedResult<EmployeeResponse>>> GetAll(
        [FromQuery] int? locationId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultPageSize,
        CancellationToken ct = default)
    {
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        page = Math.Max(page, 1);

        var query = db.Employees.AsNoTracking();
        if (locationId is not null) query = query.Where(e => e.LocationId == locationId);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(e => e.Name)
            .ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new EmployeeResponse(
                e.Id, e.DeviceUserId, e.Name, e.CardNumber, e.Role, e.IsActive, e.JoinDate,
                e.LocationId, e.Location!.Name))
            .ToListAsync(ct);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        return new PagedResult<EmployeeResponse>(items, page, pageSize, totalCount, totalPages);
    }

    // Employees are created by device sync, but IsActive and JoinDate are HR facts the
    // terminal knows nothing about - they decide who absence is generated for.
    // DeviceUserId, CardNumber, Role and LocationId stay device-owned and are not
    // editable here.
    [HttpPut("{id:int}")]
    public async Task<ActionResult<EmployeeResponse>> Update(
        int id,
        [FromBody] UpdateEmployeeRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return BadRequest("Name is required.");

        var employee = await db.Employees.Include(e => e.Location).FirstOrDefaultAsync(e => e.Id == id, ct);
        if (employee is null) return NotFound();

        employee.Name = request.Name.Trim();
        employee.IsActive = request.IsActive;
        employee.JoinDate = request.JoinDate;

        await db.SaveChangesAsync(ct);

        return ToResponse(employee);
    }

    private static EmployeeResponse ToResponse(Employee e) => new(
        e.Id, e.DeviceUserId, e.Name, e.CardNumber, e.Role, e.IsActive, e.JoinDate,
        e.LocationId, e.Location?.Name ?? "");
}

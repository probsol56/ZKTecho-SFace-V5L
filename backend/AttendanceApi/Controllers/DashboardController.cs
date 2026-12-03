using AttendanceApi.Data;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record DeviceStatusResponse(
    int Id,
    string Name,
    string IpAddress,
    string? SerialNumber,
    DateTime? LastSyncedAt,
    DeviceHealthStatus Health,
    int TodayLogCount);

public record DashboardSummaryResponse(
    int TotalDevices,
    int OnlineDevices,
    int DevicesNeedingAttention,
    int TotalEmployees,
    int TodayLogCount,
    int UnmatchedLogCount,
    List<DeviceStatusResponse> Devices);

// Aggregates device health and today's sync activity for the landing dashboard.
// Health comes from DeviceHealth, the same rule the Devices and Site agents pages use.
[ApiController]
[Route("api/[controller]")]
public class DashboardController(AttendanceDbContext db) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<ActionResult<DashboardSummaryResponse>> GetSummary(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var (todayStart, todayEnd) = BusinessTime.UtcRange(BusinessTime.Today());

        var devices = await db.Devices.AsNoTracking().OrderBy(d => d.Name).ToListAsync(ct);
        var agentSeen = await DeviceHealth.AgentLastSeenByLocationAsync(db, ct);

        var todayLogCountsByDevice = await db.AttendanceLogs
            .Where(l => l.Timestamp >= todayStart && l.Timestamp < todayEnd)
            .GroupBy(l => l.DeviceId)
            .Select(g => new { DeviceId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.DeviceId, g => g.Count, ct);

        var deviceStatuses = devices
            .Select(d => new DeviceStatusResponse(
                d.Id,
                d.Name,
                d.IpAddress,
                d.SerialNumber,
                d.LastSyncedAt,
                DeviceHealth.Evaluate(d, agentSeen.GetValueOrDefault(d.LocationId), now),
                todayLogCountsByDevice.GetValueOrDefault(d.Id)))
            .ToList();

        var totalEmployees = await db.Employees.CountAsync(ct);

        // All-time, not just today: an unmatched punch is missing from someone's
        // attendance until their user record syncs, however old it is.
        var unmatchedLogCount = await db.AttendanceLogs.CountAsync(l => l.EmployeeId == null, ct);

        return new DashboardSummaryResponse(
            TotalDevices: deviceStatuses.Count,
            OnlineDevices: deviceStatuses.Count(d => d.Health == DeviceHealthStatus.Online),
            DevicesNeedingAttention: deviceStatuses.Count(d => DeviceHealth.NeedsAttention(d.Health)),
            TotalEmployees: totalEmployees,
            TodayLogCount: todayLogCountsByDevice.Values.Sum(),
            UnmatchedLogCount: unmatchedLogCount,
            Devices: deviceStatuses);
    }
}

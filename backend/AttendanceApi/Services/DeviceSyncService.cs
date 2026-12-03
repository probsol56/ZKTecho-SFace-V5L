using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

public record SyncResult(int UsersUpserted, int LogsInserted);

public record InsertLogsResult(int InsertedCount, int DayRowsWritten);

public class DeviceSyncService(
    AttendanceDbContext db,
    IZkDeviceClient deviceClient,
    AttendanceDayService attendanceDays,
    ILogger<DeviceSyncService> logger)
{
    public async Task<SyncResult> SyncAsync(int deviceId, CancellationToken ct = default)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId, ct)
            ?? throw new KeyNotFoundException($"Device {deviceId} not found");

        var users = await deviceClient.GetUsersAsync(device.IpAddress, device.Port);
        var usersUpserted = await UpsertEmployeesAsync(device.LocationId, users, ct);

        var logs = await deviceClient.GetAttendanceLogsAsync(device.IpAddress, device.Port);
        var insert = await InsertNewLogsAsync(device, logs, ct);

        device.LastSyncedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Synced device {DeviceName} ({DeviceId}): {UsersUpserted} users, {LogsInserted} new logs, {DayRowsWritten} attendance days updated",
            device.Name, device.Id, usersUpserted, insert.InsertedCount, insert.DayRowsWritten);

        return new SyncResult(usersUpserted, insert.InsertedCount);
    }

    // Device user IDs are only unique within a location, so every lookup is scoped to
    // the location of the device the users came from.
    public async Task<int> UpsertEmployeesAsync(
        int locationId, IReadOnlyList<DeviceUserRecord> users, CancellationToken ct)
    {
        if (users.Count == 0) return 0;

        var deviceUserIds = users.Select(u => u.DeviceUserId).ToList();
        var existing = await db.Employees
            .Where(e => e.LocationId == locationId && deviceUserIds.Contains(e.DeviceUserId))
            .ToDictionaryAsync(e => e.DeviceUserId, ct);

        foreach (var user in users)
        {
            if (existing.TryGetValue(user.DeviceUserId, out var employee))
            {
                employee.Name = user.Name;
                employee.CardNumber = user.CardNumber;
                employee.Role = user.Role;
            }
            else
            {
                db.Employees.Add(new Employee
                {
                    LocationId = locationId,
                    DeviceUserId = user.DeviceUserId,
                    Name = user.Name,
                    CardNumber = user.CardNumber,
                    Role = user.Role,
                });
            }
        }

        await db.SaveChangesAsync(ct);

        await LinkUnmatchedPunchesAsync(locationId, deviceUserIds, ct);
        return users.Count;
    }

    // Attaches punches that arrived before their user record to the employee who now
    // exists for them, then rebuilds those employees' days. Scoped to the location:
    // an unmatched "101" at another site belongs to a different person.
    private async Task LinkUnmatchedPunchesAsync(
        int locationId, IReadOnlyCollection<string> deviceUserIds, CancellationToken ct)
    {
        var unmatched = await db.AttendanceLogs
            .AsNoTracking()
            .Where(l => l.EmployeeId == null
                && l.Device.LocationId == locationId
                && deviceUserIds.Contains(l.DeviceUserId))
            .Select(l => new { l.Id, l.DeviceUserId, l.Timestamp })
            .ToListAsync(ct);
        if (unmatched.Count == 0) return;

        var employeeIdsByDeviceUserId = await db.Employees
            .Where(e => e.LocationId == locationId && deviceUserIds.Contains(e.DeviceUserId))
            .ToDictionaryAsync(e => e.DeviceUserId, e => e.Id, ct);

        var affectedDays = new HashSet<AttendanceDayKey>();
        foreach (var group in unmatched.GroupBy(l => l.DeviceUserId))
        {
            if (!employeeIdsByDeviceUserId.TryGetValue(group.Key, out var employeeId)) continue;

            var logIds = group.Select(l => l.Id).ToList();
            await db.AttendanceLogs
                .Where(l => logIds.Contains(l.Id) && l.EmployeeId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.EmployeeId, employeeId), ct);

            foreach (var log in group)
            {
                affectedDays.Add(new AttendanceDayKey(employeeId, BusinessTime.ToBusinessDate(log.Timestamp)));
            }
        }

        logger.LogInformation(
            "Linked {PunchCount} previously unmatched punches at location {LocationId} to their employees",
            unmatched.Count, locationId);

        await RecomputeWithoutFailingAsync(affectedDays, $"linking punches at location {locationId}", ct);
    }

    // Recomputes the affected days itself rather than leaving it to callers, so both
    // ingest paths (ADMS push and device pull) stay in sync by construction.
    public async Task<InsertLogsResult> InsertNewLogsAsync(
        Device device, IReadOnlyList<DeviceAttendanceRecord> logs, CancellationToken ct)
    {
        if (logs.Count == 0) return new InsertLogsResult(0, 0);

        var deviceUserIds = logs.Select(l => l.DeviceUserId).Distinct().ToList();
        var employeeIdsByDeviceUserId = await db.Employees
            .Where(e => e.LocationId == device.LocationId && deviceUserIds.Contains(e.DeviceUserId))
            .ToDictionaryAsync(e => e.DeviceUserId, e => e.Id, ct);

        var earliestTimestamp = logs.Min(l => l.Timestamp);
        var existingKeys = await db.AttendanceLogs
            .Where(l => l.DeviceId == device.Id
                && l.Timestamp >= earliestTimestamp
                && deviceUserIds.Contains(l.DeviceUserId))
            .Select(l => new { l.DeviceUserId, l.Timestamp })
            .ToListAsync(ct);
        var seen = existingKeys.Select(k => (k.DeviceUserId, k.Timestamp)).ToHashSet();

        var inserted = 0;
        var unmatched = 0;
        var affectedDays = new HashSet<AttendanceDayKey>();
        foreach (var log in logs)
        {
            // Also catches the same punch repeated within one batch.
            if (!seen.Add((log.DeviceUserId, log.Timestamp))) continue;

            // Unknown users are stored too, unmatched: dropping them would lose the
            // punch for good if the user record only arrives later.
            int? employeeId = employeeIdsByDeviceUserId.TryGetValue(log.DeviceUserId, out var id) ? id : null;

            db.AttendanceLogs.Add(new AttendanceLog
            {
                DeviceUserId = log.DeviceUserId,
                EmployeeId = employeeId,
                DeviceId = device.Id,
                Timestamp = log.Timestamp,
                VerifyMode = log.VerifyMode,
                InOutMode = log.InOutMode,
            });
            inserted++;

            if (employeeId is { } matchedId)
            {
                affectedDays.Add(new AttendanceDayKey(matchedId, BusinessTime.ToBusinessDate(log.Timestamp)));
            }
            else
            {
                unmatched++;
            }
        }

        await db.SaveChangesAsync(ct);

        if (unmatched > 0)
        {
            logger.LogWarning(
                "Stored {Unmatched} punches from device {DeviceId} for users not yet known at its location; they are linked when those users sync",
                unmatched, device.Id);
        }

        var dayRowsWritten = await RecomputeWithoutFailingAsync(affectedDays, $"device {device.Id}", ct);
        return new InsertLogsResult(inserted, dayRowsWritten);
    }

    // Punches are already committed and irreplaceable; the summary is a derived,
    // idempotent projection that the nightly finaliser and the recompute endpoint
    // both heal. Never fail the ingest over it - on the ADMS path a non-"OK"
    // response makes the terminal retry the batch forever.
    private async Task<int> RecomputeWithoutFailingAsync(
        IReadOnlyCollection<AttendanceDayKey> days, string source, CancellationToken ct)
    {
        try
        {
            var outcome = await attendanceDays.RecomputeAsync(days, ct);
            return outcome.RowsWritten;
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Stored punches from {Source} but failed to update {DayCount} attendance days; they will be rebuilt by the nightly finaliser",
                source, days.Count);
            return 0;
        }
    }
}

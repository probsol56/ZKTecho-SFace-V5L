using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AttendanceApi.Data;

public class AttendanceDbContext(DbContextOptions<AttendanceDbContext> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<AttendanceLog> AttendanceLogs => Set<AttendanceLog>();
    public DbSet<WorkSchedule> WorkSchedules => Set<WorkSchedule>();
    public DbSet<DailyAttendance> DailyAttendance => Set<DailyAttendance>();
    public DbSet<Location> Locations => Set<Location>();

    // Every DateTime in this model is a UTC instant. SQL Server's datetime2 stores no
    // offset, so values read back as DateTimeKind.Unspecified - and serialize to JSON
    // without a "Z", which browsers then parse as their own local time. Re-stamp them
    // as UTC on the way out; on the way in, convert anything still in local time.
    // Applies to DateTime? properties as well.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Location>(entity =>
        {
            entity.HasIndex(l => l.Name).IsUnique();
            entity.Property(l => l.Name).HasMaxLength(100);
            entity.Property(l => l.Address).HasMaxLength(250);

            // A starting location so the first device can be added straight away.
            // Operators rename it rather than delete it; the seed value is frozen for
            // the same reason as WorkSchedule's below.
            entity.HasData(new Location { Id = Location.DefaultId, Name = "Default" });
        });

        modelBuilder.Entity<Device>(entity =>
        {
            // Restrict: deleting a location must never silently take its devices and
            // their punch history with it.
            entity.HasOne(d => d.Location)
                .WithMany()
                .HasForeignKey(d => d.LocationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Employee>(entity =>
        {
            entity.HasIndex(e => new { e.LocationId, e.DeviceUserId }).IsUnique();

            entity.HasOne(e => e.Location)
                .WithMany()
                .HasForeignKey(e => e.LocationId)
                .OnDelete(DeleteBehavior.Restrict);

            // Required, or the AddColumn migration backfills every existing employee to
            // false. Side effect: EF treats false as the CLR default on insert and omits
            // it, so an employee cannot be *created* inactive - only updated to inactive.
            entity.Property(e => e.IsActive).HasDefaultValue(true);
        });

        modelBuilder.Entity<AttendanceLog>(entity =>
        {
            entity.HasIndex(l => new { l.EmployeeId, l.DeviceId, l.Timestamp }).IsUnique();

            // The unique index above leads with EmployeeId, so it cannot serve the
            // whole-day range scans the daily rollup runs.
            entity.HasIndex(l => l.Timestamp);
        });

        modelBuilder.Entity<WorkSchedule>(entity =>
        {
            entity.ToTable(t => t.HasCheckConstraint("CK_WorkSchedules_SingleRow", "[Id] = 1"));

            // Seed values are frozen: the row is operator-editable, so changing them here
            // would make EF emit an UpdateData that silently reverts their edits.
            entity.HasData(new WorkSchedule
            {
                Id = WorkSchedule.SingletonId,
                StartTime = new TimeOnly(9, 0),
                EndTime = new TimeOnly(19, 0),
                GraceMinutes = 10,
                WeekendDaysMask = WorkSchedule.MaskFor([DayOfWeek.Friday, DayOfWeek.Saturday]),
                UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            });
        });

        modelBuilder.Entity<DailyAttendance>(entity =>
        {
            // Pinned: AttendanceDayService upserts into this table by name via raw SQL.
            entity.ToTable("DailyAttendance");

            entity.HasIndex(d => new { d.EmployeeId, d.WorkDate }).IsUnique();
            entity.HasIndex(d => d.WorkDate);

            entity.HasOne(d => d.Employee)
                .WithMany()
                .HasForeignKey(d => d.EmployeeId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

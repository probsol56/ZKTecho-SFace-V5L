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
    public DbSet<SiteAgent> SiteAgents => Set<SiteAgent>();
    public DbSet<AgentCommand> AgentCommands => Set<AgentCommand>();
    public DbSet<ProcessJob> ProcessJobs => Set<ProcessJob>();
    public DbSet<ProcessJobStep> ProcessJobSteps => Set<ProcessJobStep>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<DeviceBiometricTemplate> DeviceBiometricTemplates => Set<DeviceBiometricTemplate>();
    public DbSet<AdmsCommand> AdmsCommands => Set<AdmsCommand>();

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

        modelBuilder.Entity<SiteAgent>(entity =>
        {
            // Every agent request is authenticated by looking its key's hash up here.
            entity.HasIndex(a => a.ApiKeyHash).IsUnique();
            entity.Property(a => a.ApiKeyHash).HasMaxLength(64);
            entity.Property(a => a.KeyPrefix).HasMaxLength(16);
            entity.Property(a => a.Name).HasMaxLength(100);
            entity.Property(a => a.AgentVersion).HasMaxLength(50);

            entity.HasOne(a => a.Location)
                .WithMany()
                .HasForeignKey(a => a.LocationId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.HasIndex(u => u.UserName).IsUnique();
            entity.Property(u => u.UserName).HasMaxLength(AppUser.MaxUserNameLength);
            entity.Property(u => u.DisplayName).HasMaxLength(AppUser.MaxDisplayNameLength);
            entity.Property(u => u.PasswordHash).HasMaxLength(200);
        });

        modelBuilder.Entity<UserSession>(entity =>
        {
            // Every UI request is authenticated by looking its token's hash up here.
            entity.HasIndex(s => s.TokenHash).IsUnique();
            entity.Property(s => s.TokenHash).HasMaxLength(64);

            entity.HasOne(s => s.AppUser)
                .WithMany()
                .HasForeignKey(s => s.AppUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentCommand>(entity =>
        {
            // The poll query: this agent's commands that still need delivering.
            entity.HasIndex(c => new { c.SiteAgentId, c.Status });
            entity.Property(c => c.ResultMessage).HasMaxLength(1000);

            // Commands are only meaningful for the agent/device they were queued for.
            entity.HasOne(c => c.SiteAgent)
                .WithMany()
                .HasForeignKey(c => c.SiteAgentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(c => c.Device)
                .WithMany()
                .HasForeignKey(c => c.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProcessJob>(entity =>
        {
            // The worker picks up unfinished jobs by status, oldest first.
            entity.HasIndex(j => j.Status);
            entity.Property(j => j.Message).HasMaxLength(1000);
        });

        modelBuilder.Entity<ProcessJobLocation>(entity =>
        {
            entity.HasKey(l => new { l.ProcessJobId, l.LocationId });
            entity.HasOne<ProcessJob>()
                .WithMany(j => j.Locations)
                .HasForeignKey(l => l.ProcessJobId)
                .OnDelete(DeleteBehavior.Cascade);

            // Job history must not block deleting an (already empty) location.
            entity.HasOne(l => l.Location)
                .WithMany()
                .HasForeignKey(l => l.LocationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProcessJobStep>(entity =>
        {
            entity.Property(s => s.DeviceName).HasMaxLength(200);
            entity.Property(s => s.Message).HasMaxLength(1000);
            entity.HasOne<ProcessJob>()
                .WithMany(j => j.Steps)
                .HasForeignKey(s => s.ProcessJobId)
                .OnDelete(DeleteBehavior.Cascade);

            // A removed device leaves its step in history under the snapshot name.
            entity.HasOne<Device>()
                .WithMany()
                .HasForeignKey(s => s.DeviceId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Device>(entity =>
        {
            // Restrict: deleting a location must never silently take its devices and
            // their punch history with it.
            entity.HasOne(d => d.Location)
                .WithMany()
                .HasForeignKey(d => d.LocationId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(d => d.LastError).HasMaxLength(Device.MaxErrorLength);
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
            // A punch's natural identity, matched or not. Ingest de-duplicates on it, so
            // a device re-sending its whole log (every pull does) inserts nothing twice.
            entity.HasIndex(l => new { l.DeviceId, l.DeviceUserId, l.Timestamp }).IsUnique();
            entity.Property(l => l.DeviceUserId).HasMaxLength(50);

            // The unique index above leads with DeviceId, so it cannot serve the
            // whole-day range scans the daily rollup runs.
            entity.HasIndex(l => l.Timestamp);

            // Covers only the unmatched punches, so finding the ones a newly synced
            // employee owns stays cheap however large the table grows.
            entity.HasIndex(l => l.DeviceUserId)
                .HasDatabaseName("IX_AttendanceLogs_Unmatched")
                .HasFilter("[EmployeeId] IS NULL");

            // Punches are irreplaceable: removing an employee turns their punches back
            // into unmatched ones instead of deleting them.
            entity.HasOne(l => l.Employee)
                .WithMany(e => e.AttendanceLogs)
                .HasForeignKey(l => l.EmployeeId)
                .OnDelete(DeleteBehavior.SetNull);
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

        modelBuilder.Entity<DeviceBiometricTemplate>(entity =>
        {
            entity.HasIndex(t => new { t.DeviceId, t.DeviceUserId, t.Kind, t.BioType, t.SlotIndex }).IsUnique();
            entity.Property(t => t.DeviceUserId).HasMaxLength(50);

            entity.HasOne(t => t.Device)
                .WithMany()
                .HasForeignKey(t => t.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AdmsCommand>(entity =>
        {
            entity.HasIndex(c => new { c.DeviceId, c.Status });
            entity.HasIndex(c => c.BatchId);
            entity.Property(c => c.Description).HasMaxLength(200);
            entity.Property(c => c.DeviceUserId).HasMaxLength(50);
            entity.Property(c => c.BatchId).HasMaxLength(64);

            entity.HasOne(c => c.Device)
                .WithMany()
                .HasForeignKey(c => c.DeviceId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

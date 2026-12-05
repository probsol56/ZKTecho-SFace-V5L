namespace AttendanceApi.Models;

// An IT staff login for the web UI. Every user has the same rights - the app is
// run by a small IT team, so there are no roles.
//
// Users are deactivated rather than deleted, so a former colleague's account can
// never be signed into again but stays on record.
public class AppUser
{
    public const int MaxUserNameLength = 50;
    public const int MaxDisplayNameLength = 100;

    public int Id { get; set; }

    // Compared case-insensitively (SQL Server's default collation), so "Arif" and
    // "arif" are the same account.
    public required string UserName { get; set; }
    public required string DisplayName { get; set; }

    // ASP.NET Core Identity's PasswordHasher format (PBKDF2, salted).
    public required string PasswordHash { get; set; }

    public bool IsActive { get; set; }

    // Brute-force protection: after too many wrong passwords in a row the account is
    // locked until LockedUntil, whatever password is tried.
    public int FailedLoginCount { get; set; }
    public DateTime? LockedUntil { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

namespace AttendanceApi.Models;

// One signed-in browser. The token itself is never stored - only its SHA-256 hash,
// the same way Site Agent keys are kept - so a database leak hands out no sessions.
// Deleting the row signs that browser out immediately.
public class UserSession
{
    public long Id { get; set; }

    public int AppUserId { get; set; }
    public AppUser? AppUser { get; set; }

    public required string TokenHash { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime LastSeenAt { get; set; }

    // Absolute end of the session, however active it is.
    public DateTime ExpiresAt { get; set; }
}

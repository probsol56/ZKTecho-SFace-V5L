using System.Text.RegularExpressions;
using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

public abstract record LoginResult
{
    public sealed record Success(string Token, DateTime ExpiresAt, AppUser User) : LoginResult;

    // Wrong user name or password, or a deactivated account - deliberately one case,
    // so the response does not reveal which user names exist.
    public sealed record Invalid : LoginResult;

    public sealed record Locked(DateTime Until) : LoginResult;
}

// Signing in and out, password rules and session lifetime for IT users.
public partial class UserAccountService(AttendanceDbContext db, IPasswordHasher<AppUser> hasher)
{
    public const int MinPasswordLength = 10;
    public const int MaxPasswordLength = 128;
    private const int MinUserNameLength = 3;

    // A session ends after this long without a request, or at ExpiresAt, whichever
    // comes first - so a browser left signed in at a shared desk does not stay so.
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(12);
    public static readonly TimeSpan MaxSessionLifetime = TimeSpan.FromDays(7);

    // Five wrong passwords in a row lock the account for 15 minutes. Per account, not
    // per IP: every login reaches the API from the Next.js server, so the client IP
    // is always the same.
    private const int LockoutThreshold = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    // Checked against an unknown user name so a miss costs the same PBKDF2 work as a
    // wrong password - otherwise response time would reveal which user names exist.
    private static readonly AppUser TimingDummy = new() { UserName = "", DisplayName = "", PasswordHash = "" };
    private readonly Lazy<string> _dummyHash = new(() => hasher.HashPassword(TimingDummy, Guid.NewGuid().ToString()));

    public static bool IsExpired(DateTime lastSeenAt, DateTime expiresAt, DateTime now) =>
        now >= expiresAt || now - lastSeenAt >= IdleTimeout;

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex UserNamePattern();

    public static string? ValidateUserName(string userName)
    {
        if (userName.Length < MinUserNameLength || userName.Length > AppUser.MaxUserNameLength)
        {
            return $"User name must be {MinUserNameLength} to {AppUser.MaxUserNameLength} characters.";
        }
        return UserNamePattern().IsMatch(userName)
            ? null
            : "User name may only contain letters, digits, dots, dashes and underscores.";
    }

    public static string? ValidateDisplayName(string displayName) =>
        displayName.Length == 0 ? "Name is required."
        : displayName.Length > AppUser.MaxDisplayNameLength ? $"Name must be at most {AppUser.MaxDisplayNameLength} characters."
        : null;

    public static string? ValidatePassword(string password, string userName)
    {
        if (password.Length < MinPasswordLength) return $"Password must be at least {MinPasswordLength} characters.";
        if (password.Length > MaxPasswordLength) return $"Password must be at most {MaxPasswordLength} characters.";
        if (password.Contains(userName, StringComparison.OrdinalIgnoreCase)) return "Password must not contain the user name.";
        return null;
    }

    public void SetPassword(AppUser user, string password)
    {
        user.PasswordHash = hasher.HashPassword(user, password);
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
    }

    public bool VerifyPassword(AppUser user, string password) =>
        hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;

    public async Task<LoginResult> LoginAsync(string userName, string password, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.UserName == userName.Trim(), ct);

        if (user is null || !user.IsActive)
        {
            hasher.VerifyHashedPassword(TimingDummy, _dummyHash.Value, password);
            return new LoginResult.Invalid();
        }

        if (user.LockedUntil is { } lockedUntil && lockedUntil > now) return new LoginResult.Locked(lockedUntil);

        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= LockoutThreshold)
            {
                user.FailedLoginCount = 0;
                user.LockedUntil = now + LockoutDuration;
            }
            await db.SaveChangesAsync(ct);
            return user.LockedUntil is { } until && until > now ? new LoginResult.Locked(until) : new LoginResult.Invalid();
        }

        // The hasher's defaults get stronger between .NET versions; upgrade old hashes.
        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, password);
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.LastLoginAt = now;

        // Housekeeping: drop this user's dead sessions so the table does not grow forever.
        var idleCutoff = now - IdleTimeout;
        await db.UserSessions
            .Where(s => s.AppUserId == user.Id && (s.ExpiresAt <= now || s.LastSeenAt <= idleCutoff))
            .ExecuteDeleteAsync(ct);

        var token = SessionToken.Generate();
        var session = new UserSession
        {
            AppUserId = user.Id,
            TokenHash = SessionToken.Hash(token),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now + MaxSessionLifetime,
        };
        db.UserSessions.Add(session);
        await db.SaveChangesAsync(ct);

        return new LoginResult.Success(token, session.ExpiresAt, user);
    }

    public Task SignOutAsync(long sessionId, CancellationToken ct) =>
        db.UserSessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync(ct);

    // After a password change or deactivation: every other browser signed in as this
    // user must sign in again. keepSessionId spares the one making the change.
    public Task RevokeSessionsAsync(int userId, long? keepSessionId, CancellationToken ct) =>
        db.UserSessions
            .Where(s => s.AppUserId == userId && s.Id != keepSessionId)
            .ExecuteDeleteAsync(ct);
}

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using AttendanceApi.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AttendanceApi.Services;

// Web UI session tokens: 32 random bytes, so - like agent keys - a fast unsalted
// hash is enough to store them. The distinct prefix lets the two auth handlers tell
// a session token from an agent key ("sfpl_") without a database lookup.
public static class SessionToken
{
    public const string Prefix = "sfpsess_";

    public static string Generate() =>
        Prefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class UserClaims
{
    public const string Scheme = "UserSession";
    public const string UserId = "sfpl:user_id";
    public const string SessionId = "sfpl:session_id";
    public const string DisplayName = "sfpl:display_name";

    public static int GetUserId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(UserId), out var id)
            ? id
            : throw new InvalidOperationException($"User principal is missing the '{UserId}' claim.");

    public static long GetSessionId(this ClaimsPrincipal user) =>
        long.TryParse(user.FindFirstValue(SessionId), out var id)
            ? id
            : throw new InvalidOperationException($"User principal is missing the '{SessionId}' claim.");
}

// Authenticates "Authorization: Bearer <session token>" against UserSessions. The
// Next.js server keeps the token in an httpOnly cookie and forwards it on every call;
// the browser never talks to this API directly.
public class UserSessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    AttendanceDbContext db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    private const string BearerPrefix = "Bearer ";

    // A busy page makes several calls a second; one LastSeenAt write a minute is plenty.
    private static readonly TimeSpan LastSeenWriteInterval = TimeSpan.FromMinutes(1);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;
        if (header is null || !header.StartsWith(BearerPrefix, StringComparison.Ordinal))
        {
            return AuthenticateResult.NoResult();
        }

        var token = header[BearerPrefix.Length..].Trim();
        // Not a session token (e.g. an agent key) - leave it to the other scheme.
        if (!token.StartsWith(SessionToken.Prefix, StringComparison.Ordinal)) return AuthenticateResult.NoResult();

        var hash = SessionToken.Hash(token);
        var session = await db.UserSessions
            .AsNoTracking()
            .Where(s => s.TokenHash == hash)
            .Select(s => new
            {
                s.Id,
                s.LastSeenAt,
                s.ExpiresAt,
                s.AppUserId,
                s.AppUser!.UserName,
                s.AppUser.DisplayName,
                s.AppUser.IsActive,
            })
            .FirstOrDefaultAsync(Context.RequestAborted);

        // Never log the token, or anything derived from it.
        if (session is null) return AuthenticateResult.Fail("Unknown or signed-out session.");

        var now = DateTime.UtcNow;
        if (!session.IsActive || UserAccountService.IsExpired(session.LastSeenAt, session.ExpiresAt, now))
        {
            return AuthenticateResult.Fail("Session expired.");
        }

        if (now - session.LastSeenAt >= LastSeenWriteInterval)
        {
            await db.UserSessions
                .Where(s => s.Id == session.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastSeenAt, now), Context.RequestAborted);
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(UserClaims.UserId, session.AppUserId.ToString()),
                new Claim(UserClaims.SessionId, session.Id.ToString()),
                new Claim(ClaimTypes.Name, session.UserName),
                new Claim(UserClaims.DisplayName, session.DisplayName),
            ],
            Scheme.Name);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}

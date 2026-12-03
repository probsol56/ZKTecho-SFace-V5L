using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using AttendanceApi.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AttendanceApi.Services;

// Site Agent API keys: 32 random bytes, so a fast unsalted hash is enough to store
// them - there is nothing to brute-force, unlike a human-chosen password.
public static class AgentApiKey
{
    private const string Prefix = "sfpl_";
    private const int DisplayPrefixLength = 12;

    public static string Generate() =>
        Prefix + Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string key) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    // Enough to tell keys apart in the UI ("sfpl_Ab3dE9x"), far too little to use.
    public static string DisplayPrefix(string key) => key[..Math.Min(DisplayPrefixLength, key.Length)];

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class AgentClaims
{
    public const string Scheme = "AgentApiKey";
    public const string AgentId = "sfpl:agent_id";
    public const string LocationId = "sfpl:location_id";

    public static int GetAgentId(this ClaimsPrincipal user) => ReadInt(user, AgentId);

    public static int GetAgentLocationId(this ClaimsPrincipal user) => ReadInt(user, LocationId);

    // Only reachable behind [Authorize(AuthenticationSchemes = Scheme)], which
    // guarantees both claims - a missing one is a programming error, not bad input.
    private static int ReadInt(ClaimsPrincipal user, string type) =>
        int.TryParse(user.FindFirstValue(type), out var value)
            ? value
            : throw new InvalidOperationException($"Agent principal is missing the '{type}' claim.");
}

// Authenticates "Authorization: Bearer <key>" against SiteAgents.ApiKeyHash and
// records the call as the agent's last-seen time.
public class AgentAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    AttendanceDbContext db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    private const string BearerPrefix = "Bearer ";

    // Agents call several times a minute; one LastSeenAt write per window is plenty.
    private static readonly TimeSpan LastSeenWriteInterval = TimeSpan.FromSeconds(15);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;
        if (header is null || !header.StartsWith(BearerPrefix, StringComparison.Ordinal))
        {
            return AuthenticateResult.NoResult();
        }

        var key = header[BearerPrefix.Length..].Trim();
        if (key.Length == 0) return AuthenticateResult.Fail("Empty API key.");

        var hash = AgentApiKey.Hash(key);
        var agent = await db.SiteAgents
            .AsNoTracking()
            .Where(a => a.ApiKeyHash == hash)
            .Select(a => new { a.Id, a.LocationId, a.LastSeenAt })
            .FirstOrDefaultAsync(Context.RequestAborted);

        // Never log the key, or anything derived from it.
        if (agent is null) return AuthenticateResult.Fail("Unknown or revoked API key.");

        var now = DateTime.UtcNow;
        if (agent.LastSeenAt is null || now - agent.LastSeenAt.Value >= LastSeenWriteInterval)
        {
            await db.SiteAgents
                .Where(a => a.Id == agent.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.LastSeenAt, now), Context.RequestAborted);
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(AgentClaims.AgentId, agent.Id.ToString()),
                new Claim(AgentClaims.LocationId, agent.LocationId.ToString()),
            ],
            Scheme.Name);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}

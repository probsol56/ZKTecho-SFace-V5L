using System.ComponentModel.DataAnnotations;

namespace SiteAgent;

// Bound from the "SiteAgent" configuration section. ServerUrl and ApiKey come from
// the service's environment (SiteAgent__ServerUrl / SiteAgent__ApiKey, set by
// install-service.ps1) so the key never sits in a file next to the executable.
public class AgentOptions
{
    public const string Section = "SiteAgent";

    [Required]
    public string ServerUrl { get; set; } = "";

    [Required]
    public string ApiKey { get; set; } = "";

    // Plain HTTP sends the API key in clear text. Allowed for localhost always, and
    // elsewhere only when explicitly switched on (e.g. a LAN-only demo server).
    public bool AllowInsecureHttp { get; set; }

    // Reads punches from a generated fake terminal instead of zkemkeeper - for demos
    // with more sites than physical devices, and for testing on machines without the
    // SDK. Never enable on a production site.
    public bool UseSimulator { get; set; }

    [Range(typeof(TimeSpan), "00:00:15", "01:00:00")]
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromMinutes(1);

    [Range(typeof(TimeSpan), "00:00:05", "00:30:00")]
    public TimeSpan CommandPollInterval { get; set; } = TimeSpan.FromSeconds(30);

    [Range(typeof(TimeSpan), "00:00:30", "06:00:00")]
    public TimeSpan PunchPullInterval { get; set; } = TimeSpan.FromMinutes(5);

    [Range(typeof(TimeSpan), "00:05:00", "1.00:00:00")]
    public TimeSpan UserSyncInterval { get; set; } = TimeSpan.FromHours(1);

    // How far back the very first pull of a device goes. Older history is fetched
    // on demand with a DownloadLogs command rather than flooding the first upload.
    [Range(1, 366)]
    public int InitialBackfillDays { get; set; } = 7;

    // Where the per-device upload cursors live. Defaults to
    // %ProgramData%\SFPL\SiteAgent, which survives reinstalls and upgrades.
    public string? StateDirectory { get; set; }

    public string ResolveStateDirectory() =>
        string.IsNullOrWhiteSpace(StateDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SFPL", "SiteAgent")
            : StateDirectory;
}

public class AgentOptionsValidator : Microsoft.Extensions.Options.IValidateOptions<AgentOptions>
{
    public Microsoft.Extensions.Options.ValidateOptionsResult Validate(string? name, AgentOptions options)
    {
        if (!Uri.TryCreate(options.ServerUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return Microsoft.Extensions.Options.ValidateOptionsResult.Fail(
                "SiteAgent:ServerUrl must be an absolute http(s) URL, e.g. https://attendance.example.com");
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback && !options.AllowInsecureHttp)
        {
            return Microsoft.Extensions.Options.ValidateOptionsResult.Fail(
                "SiteAgent:ServerUrl uses plain HTTP, which would send the API key unencrypted. " +
                "Use https, or set SiteAgent:AllowInsecureHttp=true for a trusted LAN-only setup.");
        }

        if (!options.ApiKey.StartsWith("sfpl_", StringComparison.Ordinal))
        {
            return Microsoft.Extensions.Options.ValidateOptionsResult.Fail(
                "SiteAgent:ApiKey is missing or not an agent key. Copy it from the Site agents page.");
        }

        return Microsoft.Extensions.Options.ValidateOptionsResult.Success;
    }
}

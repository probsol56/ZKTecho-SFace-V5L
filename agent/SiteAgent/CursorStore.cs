using System.Text.Json;
using Microsoft.Extensions.Options;

namespace SiteAgent;

// Remembers, per device, the newest punch the server has confirmed. Each pull only
// uploads punches at or after it, so the terminal itself is the outage buffer: while
// the internet is down nothing is confirmed, the cursor stays put, and the next
// successful pull sends everything since. Re-sending the boundary punch is harmless
// - the server de-duplicates on (device, user, time).
//
// Single-threaded by design: only AgentWorker's loop touches it.
public class CursorStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string path;
    private readonly ILogger<CursorStore> logger;
    private readonly Dictionary<int, DateTime> cursors;

    public CursorStore(IOptions<AgentOptions> options, ILogger<CursorStore> logger)
    {
        this.logger = logger;
        var directory = options.Value.ResolveStateDirectory();
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, "cursors.json");
        cursors = Load();
    }

    public DateTime? Get(int deviceId) => cursors.TryGetValue(deviceId, out var value) ? value : null;

    // Only ever moves forward: a re-download of an old range must not rewind the
    // cursor and make the next regular pull re-send weeks of punches.
    public void Advance(int deviceId, DateTime localTime)
    {
        if (cursors.TryGetValue(deviceId, out var current) && current >= localTime) return;
        cursors[deviceId] = localTime;
        Save();
    }

    private Dictionary<int, DateTime> Load()
    {
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<int, DateTime>>(File.ReadAllText(path), Json) ?? [];
        }
        catch (JsonException ex)
        {
            // Losing cursors only costs a bigger next upload (bounded by the initial
            // backfill window) - never data, since the server de-duplicates.
            logger.LogWarning(ex, "Cursor file {Path} is unreadable; starting from the initial backfill window", path);
            return [];
        }
    }

    // Write-then-rename, so a crash or power cut mid-write leaves the old file intact
    // rather than a truncated one.
    private void Save()
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(cursors, Json));
        File.Move(temp, path, overwrite: true);
    }
}

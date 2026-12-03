using SiteAgent.Server;

namespace SiteAgent;

// What the agent knows about each device's reachability since it started, reported
// to the server with every heartbeat so the web UI can show which device is down and
// why. Only touched from AgentWorker's single loop, so it needs no locking.
public class DeviceHealthTracker
{
    private const int MaxErrorLength = 500;

    private readonly Dictionary<int, State> states = [];

    public void Reached(int deviceId) => Get(deviceId).LastReachedUtc = DateTime.UtcNow;

    public void Failed(int deviceId, string error)
    {
        var state = Get(deviceId);
        state.LastErrorUtc = DateTime.UtcNow;
        state.LastError = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
    }

    // Ages rather than timestamps: the server turns them into times on its own clock,
    // so a wrong clock on this PC does not distort the status.
    public List<DeviceHealthReport> Snapshot(IEnumerable<int> deviceIds)
    {
        var now = DateTime.UtcNow;
        var reports = new List<DeviceHealthReport>();
        foreach (var id in deviceIds)
        {
            if (!states.TryGetValue(id, out var state)) continue;
            reports.Add(new DeviceHealthReport(id, SecondsSince(state.LastReachedUtc, now),
                SecondsSince(state.LastErrorUtc, now), state.LastError));
        }
        return reports;
    }

    private static int? SecondsSince(DateTime? at, DateTime now) =>
        at is { } t ? (int)Math.Max(0, (now - t).TotalSeconds) : null;

    private State Get(int deviceId)
    {
        if (!states.TryGetValue(deviceId, out var state))
        {
            state = new State();
            states[deviceId] = state;
        }
        return state;
    }

    private class State
    {
        public DateTime? LastReachedUtc { get; set; }
        public DateTime? LastErrorUtc { get; set; }
        public string? LastError { get; set; }
    }
}

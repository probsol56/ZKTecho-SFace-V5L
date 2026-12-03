using System.Text.Json.Serialization;
using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

[JsonConverter(typeof(JsonStringEnumConverter<DeviceHealthStatus>))]
public enum DeviceHealthStatus
{
    // Heard from within StaleAfter.
    Online,

    // Was working, but nothing for longer than StaleAfter.
    Stale,

    // The Site Agent's last attempt to read it failed (see Device.LastError).
    Unreachable,

    // Agent-connected, but the location's agent is offline or missing, so nothing
    // is known about the device itself.
    AgentOffline,

    // Never heard from yet - newly added, or its agent has not reported it.
    Waiting,

    // Direct: only read when someone presses Sync, so there is no health to track.
    Manual,
}

// One definition of "is this device working", used by the device list, the agent
// pages and the dashboard so they never disagree.
public static class DeviceHealth
{
    // The agent pulls every 5 minutes and ADMS terminals check in every 30 seconds,
    // so 15 minutes is several missed cycles - not a single slow one.
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    public static bool NeedsAttention(DeviceHealthStatus status) =>
        status is DeviceHealthStatus.Stale or DeviceHealthStatus.Unreachable or DeviceHealthStatus.AgentOffline;

    // agentLastSeenAt: the most recently seen agent at the device's location, or
    // null when the location has none. Only used for Agent-connected devices.
    public static DeviceHealthStatus Evaluate(Device device, DateTime? agentLastSeenAt, DateTime nowUtc)
    {
        switch (device.ConnectionType)
        {
            case DeviceConnectionType.Direct:
                return DeviceHealthStatus.Manual;

            case DeviceConnectionType.Adms:
                return ByAge(device.LastSyncedAt, nowUtc);

            case DeviceConnectionType.Agent:
            default:
                if (!AgentPresence.IsOnline(agentLastSeenAt, nowUtc)) return DeviceHealthStatus.AgentOffline;
                var lastContact = LastAgentContact(device);
                if (device.LastErrorAt is { } failed && (lastContact is not { } reached || failed > reached))
                {
                    return DeviceHealthStatus.Unreachable;
                }
                return ByAge(lastContact, nowUtc);
        }
    }

    // Stored punches also prove the agent read the device, which keeps status working
    // for agents older than the health report (they never send LastReachedAt).
    public static DateTime? LastAgentContact(Device device) =>
        (device.LastReachedAt, device.LastSyncedAt) switch
        {
            ({ } reached, { } synced) => reached > synced ? reached : synced,
            (var reached, var synced) => reached ?? synced,
        };

    // Last-seen time of the most recently active agent per location, for Evaluate.
    public static Task<Dictionary<int, DateTime?>> AgentLastSeenByLocationAsync(
        AttendanceDbContext db, CancellationToken ct) =>
        db.SiteAgents
            .AsNoTracking()
            .GroupBy(a => a.LocationId)
            .Select(g => new { LocationId = g.Key, LastSeenAt = g.Max(a => a.LastSeenAt) })
            .ToDictionaryAsync(g => g.LocationId, g => g.LastSeenAt, ct);

    private static DeviceHealthStatus ByAge(DateTime? lastHeard, DateTime nowUtc)
    {
        if (lastHeard is not { } heard) return DeviceHealthStatus.Waiting;
        return nowUtc - heard <= StaleAfter ? DeviceHealthStatus.Online : DeviceHealthStatus.Stale;
    }
}

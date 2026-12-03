using System.Reflection;
using Microsoft.Extensions.Options;
using SiteAgent.Devices;
using SiteAgent.Server;

namespace SiteAgent;

// The agent's single loop. Three schedules share it - heartbeat (which also fetches
// the device list), command polling, and the regular punch pull - so device I/O is
// strictly sequential: zkemkeeper sessions never overlap, and the cursor store and
// device list need no locking.
public class AgentWorker(
    ServerClient server,
    IDeviceReader reader,
    CursorStore cursors,
    IOptions<AgentOptions> options,
    ILogger<AgentWorker> logger) : BackgroundService
{
    private static readonly TimeSpan LoopTick = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan UnauthorizedBackoff = TimeSpan.FromMinutes(5);

    // Mirrors the server's own guard: a punch this far ahead is a wrong device
    // clock. Kept out of the upload so it cannot drag the cursor into the future
    // and hide every real punch behind it.
    private static readonly TimeSpan MaxClockAhead = TimeSpan.FromDays(1);

    private static readonly string Version =
        typeof(AgentWorker).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";

    private readonly AgentOptions settings = options.Value;
    private readonly Dictionary<int, DateTime> lastUserSyncUtc = [];
    private readonly DeviceHealthTracker health = new();

    private List<DeviceTarget>? devices;
    private DateTime nextHeartbeat = DateTime.MinValue;
    private DateTime nextCommandPoll = DateTime.MinValue;
    private DateTime nextPull = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "Site Agent {Version} starting: server {Server}, reader {Reader}, state in {StateDirectory}",
            Version, settings.ServerUrl, reader.GetType().Name, settings.ResolveStateDirectory());

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunDueWorkAsync(stoppingToken);
                await Task.Delay(LoopTick, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (AgentUnauthorizedException ex)
            {
                logger.LogCritical("{Message} Retrying in {Backoff}.", ex.Message, UnauthorizedBackoff);
                await Task.Delay(UnauthorizedBackoff, stoppingToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // Server or internet down. Nothing is lost: cursors only advance on
                // confirmed uploads, so the next successful pull catches up.
                logger.LogWarning("Server unreachable ({Message}); will retry on the next cycle", ex.Message);
                await Task.Delay(LoopTick, stoppingToken);
            }
            catch (Exception ex)
            {
                // A service must not die on one bad cycle; Windows would only restart
                // it into the same failure.
                logger.LogError(ex, "Unexpected error in the agent loop; continuing");
                await Task.Delay(LoopTick, stoppingToken);
            }
        }

        logger.LogInformation("Site Agent stopping");
    }

    private async Task RunDueWorkAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        if (devices is null || now >= nextHeartbeat)
        {
            // Scheduled before the call: an unreachable server is retried on the
            // normal interval, not hammered every tick.
            nextHeartbeat = now + settings.HeartbeatInterval;
            await RefreshDevicesAsync(ct);
        }

        if (devices is null) return;

        if (now >= nextCommandPoll)
        {
            nextCommandPoll = now + settings.CommandPollInterval;
            await RunCommandsAsync(ct);
        }

        if (now >= nextPull)
        {
            nextPull = now + settings.PunchPullInterval;
            foreach (var device in devices)
            {
                await PullDeviceAsync(device, ct);
            }
        }
    }

    private async Task RefreshDevicesAsync(CancellationToken ct)
    {
        var report = health.Snapshot(devices?.Select(d => d.Id) ?? []);
        var response = await server.HeartbeatAsync(Version, report, ct);
        var latest = response.Devices
            .Select(d => new DeviceTarget(d.Id, d.Name, d.IpAddress, d.Port))
            .ToList();

        if (devices is null || !devices.SequenceEqual(latest))
        {
            logger.LogInformation(
                "Devices assigned to this agent: {Devices}",
                latest.Count == 0
                    ? "none - set a device's connection to Site Agent at this location"
                    : string.Join(", ", latest.Select(d => $"{d.Name} ({d.IpAddress}:{d.Port})")));
        }
        devices = latest;
    }

    // The regular pull: users when due, then every punch at or after the cursor.
    // Failures stay local to the device so one switched-off terminal cannot stop the
    // others at the site.
    private async Task PullDeviceAsync(DeviceTarget device, CancellationToken ct)
    {
        try
        {
            if (!lastUserSyncUtc.TryGetValue(device.Id, out var lastSync)
                || DateTime.UtcNow - lastSync >= settings.UserSyncInterval)
            {
                await SyncUsersAsync(device, ct);
                lastUserSyncUtc[device.Id] = DateTime.UtcNow;
            }

            var since = cursors.Get(device.Id)
                ?? DateTime.Today.AddDays(-settings.InitialBackfillDays);

            var all = await reader.ReadPunchesAsync(device, ct);
            health.Reached(device.Id);
            var pending = Plausible(all, device).Where(p => p.LocalTime >= since).ToList();
            if (pending.Count == 0) return;

            var result = await server.UploadPunchesAsync(
                device.Id, pending, stored => cursors.Advance(device.Id, stored), ct);

            if (result.Inserted > 0 || result.Rejected > 0)
            {
                logger.LogInformation(
                    "{Device}: uploaded {Sent} punches since {Since:yyyy-MM-dd HH:mm}, {Inserted} new, {Rejected} rejected",
                    device.Name, result.Received, since, result.Inserted, result.Rejected);
            }
        }
        catch (DeviceUnreachableException ex)
        {
            health.Failed(device.Id, ex.Message);
            logger.LogWarning("{Message} Will retry on the next pull.", ex.Message);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is not null)
        {
            // The server answered but refused this device (e.g. its connection type
            // was changed). Refresh the device list soon rather than in a minute.
            logger.LogWarning("Server refused data for {Device}: {Message}", device.Name, ex.Message);
            nextHeartbeat = DateTime.MinValue;
        }
    }

    private async Task<int> SyncUsersAsync(DeviceTarget device, CancellationToken ct)
    {
        var users = await reader.ReadUsersAsync(device, ct);
        health.Reached(device.Id);
        var received = await server.UploadUsersAsync(device.Id, users, ct);
        logger.LogInformation("{Device}: synced {Count} users", device.Name, received);
        return received;
    }

    private async Task RunCommandsAsync(CancellationToken ct)
    {
        var commands = await server.TakeCommandsAsync(ct);
        foreach (var command in commands)
        {
            logger.LogInformation(
                "Running command {Id}: {Type} device {DeviceId} {From}..{To} (attempt {Attempt})",
                command.Id, command.Type, command.DeviceId?.ToString() ?? "all", command.FromDate, command.ToDate, command.Attempt);

            var (success, message) = await ExecuteAsync(command, ct);
            await server.ReportResultAsync(command.Id, success, message, ct);

            if (success) logger.LogInformation("Command {Id} done: {Message}", command.Id, message);
            else logger.LogWarning("Command {Id} failed: {Message}", command.Id, message);
        }
    }

    private async Task<(bool Success, string Message)> ExecuteAsync(AgentCommand command, CancellationToken ct)
    {
        var targets = await ResolveTargetsAsync(command.DeviceId, ct);
        if (targets.Count == 0)
        {
            return (false, command.DeviceId is null
                ? "No devices are assigned to this agent."
                : $"Device {command.DeviceId} is not assigned to this agent (is its connection set to Site Agent?).");
        }

        var outcomes = new List<string>();
        var allSucceeded = true;
        foreach (var device in targets)
        {
            try
            {
                outcomes.Add(command.Type switch
                {
                    AgentCommandType.DownloadLogs => await DownloadRangeAsync(device, command, ct),
                    AgentCommandType.SyncUsers => $"{device.Name}: {await SyncUsersAsync(device, ct)} users synced",
                    _ => throw new NotSupportedException($"This agent version does not support {command.Type}."),
                });
            }
            catch (Exception ex) when (ex is DeviceUnreachableException or NotSupportedException
                                           or HttpRequestException { StatusCode: not null })
            {
                if (ex is DeviceUnreachableException) health.Failed(device.Id, ex.Message);
                allSucceeded = false;
                outcomes.Add($"{device.Name}: {ex.Message}");
            }
        }

        return (allSucceeded, string.Join("; ", outcomes));
    }

    // Re-reads the device and uploads only the requested business dates. The cursor
    // is only ever advanced, never rewound, so this cannot disturb the regular pull.
    private async Task<string> DownloadRangeAsync(DeviceTarget device, AgentCommand command, CancellationToken ct)
    {
        if (command.FromDate is not { } from || command.ToDate is not { } to)
        {
            throw new NotSupportedException("DownloadLogs needs a from and to date.");
        }

        var all = await reader.ReadPunchesAsync(device, ct);
        health.Reached(device.Id);
        var inRange = Plausible(all, device)
            .Where(p => DateOnly.FromDateTime(p.LocalTime) is var day && day >= from && day <= to)
            .ToList();

        if (inRange.Count == 0)
        {
            return $"{device.Name}: no punches on the device for {from:yyyy-MM-dd}..{to:yyyy-MM-dd} " +
                   $"(it holds {all.Count} in total - older ones may have been cleared)";
        }

        var result = await server.UploadPunchesAsync(device.Id, inRange, stored => cursors.Advance(device.Id, stored), ct);
        return $"{device.Name}: {result.Received} punches for {from:yyyy-MM-dd}..{to:yyyy-MM-dd}, {result.Inserted} new";
    }

    private async Task<List<DeviceTarget>> ResolveTargetsAsync(int? deviceId, CancellationToken ct)
    {
        if (deviceId is null) return devices ?? [];

        var match = devices?.Where(d => d.Id == deviceId).ToList() ?? [];
        if (match.Count > 0) return match;

        // The device may have been switched to Site Agent after the last heartbeat.
        await RefreshDevicesAsync(ct);
        return devices?.Where(d => d.Id == deviceId).ToList() ?? [];
    }

    private IEnumerable<DevicePunch> Plausible(IReadOnlyList<DevicePunch> punches, DeviceTarget device)
    {
        var latest = DateTime.Now + MaxClockAhead;
        var future = punches.Count(p => p.LocalTime > latest);
        if (future > 0)
        {
            logger.LogWarning(
                "{Device} holds {Count} punches dated more than a day ahead - check the device's clock. They are not uploaded.",
                device.Name, future);
        }
        return punches.Where(p => p.LocalTime <= latest);
    }
}

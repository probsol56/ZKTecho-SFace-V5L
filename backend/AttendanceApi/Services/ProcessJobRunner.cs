using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

// Runs one ProcessJob: (1) optionally re-download the date range from every device
// at the chosen locations, each by its own route, then (2) rebuild those locations'
// daily summaries for the range. Every step is idempotent, so a job interrupted by a
// restart is simply run again from the top.
public class ProcessJobRunner(
    AttendanceDbContext db,
    AgentCommandService commands,
    DeviceSyncService syncService,
    AttendanceDayService attendanceDays,
    ILogger<ProcessJobRunner> logger)
{
    // How long a job waits for site agents to report back. Downloads still running
    // after this keep going on the agent; their punches are processed on arrival.
    public static readonly TimeSpan AgentWaitTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AgentPollInterval = TimeSpan.FromSeconds(3);

    private const int MaxMessageLength = 1000;

    // REGDB_E_CLASSNOTREG: zkemkeeper is not registered for this process's bitness.
    private const int ClassNotRegistered = unchecked((int)0x80040154);

    public async Task RunAsync(int jobId, CancellationToken ct)
    {
        var job = await db.ProcessJobs
            .Include(j => j.Locations)
            .Include(j => j.Steps)
            .FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null || job.Status is ProcessJobStatus.Succeeded or ProcessJobStatus.Partial or ProcessJobStatus.Failed)
        {
            return;
        }

        job.StartedAt = DateTime.UtcNow;
        job.Message = null;
        try
        {
            if (job.Redownload && job.Steps.Count > 0)
            {
                job.Status = ProcessJobStatus.Downloading;
                await db.SaveChangesAsync(ct);
                await DownloadAsync(job, ct);
            }

            job.Status = ProcessJobStatus.Processing;
            await db.SaveChangesAsync(ct);
            await ProcessAsync(job, ct);

            var problems = job.Steps.Count(s => s.Status is ProcessStepStatus.Failed or ProcessStepStatus.TimedOut);
            job.Status = problems == 0 ? ProcessJobStatus.Succeeded : ProcessJobStatus.Partial;
            job.Message = problems == 0
                ? null
                : $"{problems} device(s) could not be refreshed first, so their punches for these dates may be incomplete. " +
                  "Process again once they are back.";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down: leave the job unfinished so the worker re-runs it on start.
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Process job {JobId} failed", job.Id);
            job.Status = ProcessJobStatus.Failed;
            job.Message = Truncate($"Processing failed: {ex.Message}");
        }

        job.CompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);

        logger.LogInformation(
            "Process job {JobId} {Status}: {From}..{To}, {Days} employee-days, {Absences} absences",
            job.Id, job.Status, job.FromDate, job.ToDate, job.DaysProcessed, job.AbsencesCreated);
    }

    private async Task DownloadAsync(ProcessJob job, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var deviceIds = job.Steps.Where(s => s.DeviceId is not null).Select(s => s.DeviceId).ToList();
        var devices = await db.Devices.AsNoTracking()
            .Where(d => deviceIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, ct);

        // The most recently seen agent per location, if several were installed.
        var locationIds = devices.Values.Select(d => d.LocationId).Distinct().ToList();
        var agents = (await db.SiteAgents.AsNoTracking()
                .Where(a => locationIds.Contains(a.LocationId))
                .ToListAsync(ct))
            .GroupBy(a => a.LocationId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.LastSeenAt ?? DateTime.MinValue).First());

        foreach (var step in job.Steps.Where(s => s.Status is ProcessStepStatus.Pending or ProcessStepStatus.Waiting))
        {
            if (step.DeviceId is not { } deviceId || !devices.TryGetValue(deviceId, out var device))
            {
                Finish(step, ProcessStepStatus.Skipped, "The device was removed after this job was created.");
                continue;
            }

            switch (device.ConnectionType)
            {
                case DeviceConnectionType.Adms:
                    Finish(step, ProcessStepStatus.Skipped, "Pushes to the server on its own - nothing to download.");
                    break;

                case DeviceConnectionType.Direct:
                    await DownloadDirectAsync(step, device.Id, ct);
                    break;

                case DeviceConnectionType.Agent:
                    await RequestAgentDownloadAsync(job, step, device, agents.GetValueOrDefault(device.LocationId), now, ct);
                    break;
            }

            await db.SaveChangesAsync(ct);
        }

        await WaitForAgentsAsync(job, ct);
    }

    private async Task DownloadDirectAsync(ProcessJobStep step, int deviceId, CancellationToken ct)
    {
        try
        {
            var result = await syncService.SyncAsync(deviceId, ct);
            Finish(step, ProcessStepStatus.Succeeded, $"{result.LogsInserted} new punches, {result.UsersUpserted} users");
        }
        catch (System.Runtime.InteropServices.COMException ex) when (ex.HResult == ClassNotRegistered)
        {
            // The SDK itself is missing, not the device - say what to fix.
            logger.LogError(ex, "zkemkeeper is not available to the API process");
            Finish(step, ProcessStepStatus.Failed,
                "The server cannot load the ZKTeco SDK (zkemkeeper). Register it with the 32-bit regsvr32 " +
                "and make sure the API runs as x86 - or set this device to connect through a Site Agent.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // zkemkeeper reports an unreachable or busy terminal as a plain exception.
            logger.LogWarning(ex, "Direct download from device {DeviceId} failed", deviceId);
            Finish(step, ProcessStepStatus.Failed, $"Could not read the device: {ex.Message}");
        }
    }

    private async Task RequestAgentDownloadAsync(
        ProcessJob job, ProcessJobStep step, Device device, SiteAgent? agent, DateTime now, CancellationToken ct)
    {
        if (agent is null)
        {
            Finish(step, ProcessStepStatus.Failed, "No Site Agent is set up for this device's location.");
            return;
        }

        // A re-run after a restart reuses the command it already queued.
        if (step.AgentCommandId is null)
        {
            try
            {
                var command = await commands.QueueAsync(
                    agent.Id,
                    new QueueCommandRequest(AgentCommandType.DownloadLogs, device.Id, job.FromDate, job.ToDate),
                    ct);
                step.AgentCommandId = command.Id;
            }
            catch (InvalidAgentCommandException ex)
            {
                Finish(step, ProcessStepStatus.Failed, ex.Message);
                return;
            }
        }

        if (AgentPresence.IsOnline(agent.LastSeenAt, now))
        {
            step.Status = ProcessStepStatus.Waiting;
            step.Message = $"Waiting for {agent.Name}…";
        }
        else
        {
            // Queued anyway: the agent runs it whenever it reconnects. Not worth
            // holding the whole job for.
            var seen = agent.LastSeenAt is { } at ? $"last seen {BusinessTime.ToLocal(at):yyyy-MM-dd HH:mm}" : "never connected";
            Finish(step, ProcessStepStatus.Failed,
                $"{agent.Name} is offline ({seen}). The download is queued and runs when it reconnects; process again afterwards.");
        }
    }

    private async Task WaitForAgentsAsync(ProcessJob job, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + AgentWaitTimeout;
        while (true)
        {
            var waiting = job.Steps.Where(s => s.Status == ProcessStepStatus.Waiting && s.AgentCommandId is not null).ToList();
            if (waiting.Count == 0) return;

            var commandIds = waiting.Select(s => s.AgentCommandId).ToList();
            var results = await db.AgentCommands.AsNoTracking()
                .Where(c => commandIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, ct);

            var changed = false;
            foreach (var step in waiting)
            {
                if (step.AgentCommandId is not { } commandId) continue;
                if (!results.TryGetValue(commandId, out var command))
                {
                    Finish(step, ProcessStepStatus.Failed, "The download request was removed (was the agent deleted?).");
                    changed = true;
                    continue;
                }

                switch (command.Status)
                {
                    case AgentCommandStatus.Succeeded:
                        Finish(step, ProcessStepStatus.Succeeded, command.ResultMessage ?? "Downloaded.");
                        changed = true;
                        break;
                    case AgentCommandStatus.Failed:
                    case AgentCommandStatus.Expired:
                        Finish(step, ProcessStepStatus.Failed, command.ResultMessage ?? "The agent could not download.");
                        changed = true;
                        break;
                }
            }

            if (changed) await db.SaveChangesAsync(ct);

            if (DateTime.UtcNow >= deadline)
            {
                foreach (var step in job.Steps.Where(s => s.Status == ProcessStepStatus.Waiting))
                {
                    Finish(step, ProcessStepStatus.TimedOut,
                        $"No result within {AgentWaitTimeout.TotalMinutes:0} minutes. The agent may still finish it; process again afterwards.");
                }
                await db.SaveChangesAsync(ct);
                return;
            }

            await Task.Delay(AgentPollInterval, ct);
        }
    }

    // Absences are only written for days that are over. Recomputing today with
    // absences would mark everyone who has not arrived yet as absent.
    private async Task ProcessAsync(ProcessJob job, CancellationToken ct)
    {
        var locationIds = job.Locations.Select(l => l.LocationId).ToList();
        var employeeIds = await db.Employees.AsNoTracking()
            .Where(e => locationIds.Contains(e.LocationId))
            .Select(e => e.Id)
            .ToListAsync(ct);

        var today = BusinessTime.Today();
        var outcome = RecomputeOutcome.Empty;

        var lastPastDay = job.ToDate < today ? job.ToDate : today.AddDays(-1);
        if (job.FromDate <= lastPastDay)
        {
            outcome = outcome.Add(await attendanceDays.RecomputeRangeAsync(
                job.FromDate, lastPastDay, employeeIds, includeAbsences: true, ct));
        }

        if (job.ToDate >= today)
        {
            var start = job.FromDate > today ? job.FromDate : today;
            outcome = outcome.Add(await attendanceDays.RecomputeRangeAsync(
                start, job.ToDate, employeeIds, includeAbsences: false, ct));
        }

        job.DaysProcessed = outcome.DaysProcessed;
        job.RowsWritten = outcome.RowsWritten;
        job.AbsencesCreated = outcome.AbsencesCreated;
    }

    private static void Finish(ProcessJobStep step, ProcessStepStatus status, string message)
    {
        step.Status = status;
        step.Message = Truncate(message);
    }

    private static string Truncate(string message) =>
        message.Length <= MaxMessageLength ? message : message[..MaxMessageLength];
}

using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

// Runs process jobs one at a time, in the order they were requested. One at a time
// on purpose: jobs over overlapping locations would otherwise recompute the same
// days concurrently, and the API is a 32-bit process with little memory to spare.
public class ProcessJobWorker(
    ProcessJobQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<ProcessJobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ResumeUnfinishedAsync(stoppingToken);

        await foreach (var jobId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var runner = scope.ServiceProvider.GetRequiredService<ProcessJobRunner>();
                await runner.RunAsync(jobId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // BackgroundServiceExceptionBehavior defaults to StopHost - one bad
                // job must not take the API down.
                logger.LogError(ex, "Process job {JobId} crashed the runner", jobId);
            }
        }
    }

    // Jobs queued or running when the server stopped are lost from the in-memory
    // queue; pick them back up. Re-running from the top is safe - every step is
    // idempotent, and a step that already queued an agent command reuses it.
    private async Task ResumeUnfinishedAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AttendanceDbContext>();
            var unfinished = await db.ProcessJobs.AsNoTracking()
                .Where(j => j.Status == ProcessJobStatus.Queued
                    || j.Status == ProcessJobStatus.Downloading
                    || j.Status == ProcessJobStatus.Processing)
                .OrderBy(j => j.Id)
                .Select(j => j.Id)
                .ToListAsync(ct);

            foreach (var id in unfinished) queue.Enqueue(id);
            if (unfinished.Count > 0)
            {
                logger.LogInformation("Resuming {Count} unfinished process job(s)", unfinished.Count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not load unfinished process jobs; they will not resume until the next restart");
        }
    }
}

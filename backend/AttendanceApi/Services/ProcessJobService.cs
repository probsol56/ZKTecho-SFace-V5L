using System.Threading.Channels;
using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

public record CreateProcessJobRequest(DateOnly From, DateOnly To, List<int> LocationIds, bool Redownload);

public class InvalidProcessJobException(string message) : Exception(message);

// Hand-off from the request that creates a job to the single background worker
// that runs jobs one at a time. Unbounded: a job id is tiny, and jobs that never
// made it into the channel (server restart) are re-read from the database.
public class ProcessJobQueue
{
    private readonly Channel<int> channel = Channel.CreateUnbounded<int>(new UnboundedChannelOptions { SingleReader = true });

    public void Enqueue(int jobId) => channel.Writer.TryWrite(jobId);

    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
}

public class ProcessJobService(AttendanceDbContext db, ProcessJobQueue queue)
{
    // Same bound as one agent DownloadLogs command - manual processing is an
    // exception path for a few days, not a bulk backfill.
    public const int MaxDays = AgentCommandService.MaxDownloadDays;

    public async Task<ProcessJob> CreateAsync(CreateProcessJobRequest request, CancellationToken ct)
    {
        if (request.To < request.From) throw new InvalidProcessJobException("The end date must not be before the start date.");
        if (request.To > BusinessTime.Today()) throw new InvalidProcessJobException("The end date must not be in the future.");
        if (request.To.DayNumber - request.From.DayNumber + 1 > MaxDays)
        {
            throw new InvalidProcessJobException($"Process at most {MaxDays} days at a time.");
        }

        var locationIds = request.LocationIds.Distinct().ToList();
        if (locationIds.Count == 0) throw new InvalidProcessJobException("Choose at least one location.");

        var known = await db.Locations.CountAsync(l => locationIds.Contains(l.Id), ct);
        if (known != locationIds.Count) throw new InvalidProcessJobException("One of the chosen locations no longer exists.");

        var job = new ProcessJob
        {
            FromDate = request.From,
            ToDate = request.To,
            Redownload = request.Redownload,
            Status = ProcessJobStatus.Queued,
            CreatedAt = DateTime.UtcNow,
            Locations = locationIds.Select(id => new ProcessJobLocation { LocationId = id }).ToList(),
        };

        // Steps are fixed at creation so the page can show every device immediately,
        // and the record says exactly what was asked even if devices change later.
        if (request.Redownload)
        {
            job.Steps = await db.Devices
                .AsNoTracking()
                .Where(d => locationIds.Contains(d.LocationId))
                .OrderBy(d => d.Location!.Name)
                .ThenBy(d => d.Name)
                .Select(d => new ProcessJobStep
                {
                    DeviceId = d.Id,
                    DeviceName = d.Name,
                    ConnectionType = d.ConnectionType,
                    Status = ProcessStepStatus.Pending,
                })
                .ToListAsync(ct);
        }

        db.ProcessJobs.Add(job);
        await db.SaveChangesAsync(ct);

        queue.Enqueue(job.Id);
        return job;
    }
}

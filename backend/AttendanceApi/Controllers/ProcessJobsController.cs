using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record ProcessJobLocationResponse(int Id, string Name);

public record ProcessJobStepResponse(
    int Id, string DeviceName, DeviceConnectionType ConnectionType, ProcessStepStatus Status, string? Message);

public record ProcessJobResponse(
    int Id,
    DateOnly FromDate,
    DateOnly ToDate,
    bool Redownload,
    ProcessJobStatus Status,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    string? Message,
    int DaysProcessed,
    int RowsWritten,
    int AbsencesCreated,
    List<ProcessJobLocationResponse> Locations,
    List<ProcessJobStepResponse> Steps);

// "Process attendance for these dates at these locations" - optionally re-download
// from the devices first. Jobs run in the background; poll GET /{id} for progress.
[ApiController]
[Route("api/process-jobs")]
public class ProcessJobsController(AttendanceDbContext db, ProcessJobService jobs) : ControllerBase
{
    private const int DefaultHistory = 10;
    private const int MaxHistory = 50;

    [HttpPost]
    public async Task<ActionResult<ProcessJobResponse>> Create(CreateProcessJobRequest request, CancellationToken ct)
    {
        try
        {
            var job = await jobs.CreateAsync(request, ct);
            var response = await LoadAsync(job.Id, ct);
            return AcceptedAtAction(nameof(Get), new { id = job.Id }, response);
        }
        catch (InvalidProcessJobException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet]
    public async Task<ActionResult<List<ProcessJobResponse>>> GetRecent(
        [FromQuery] int take = DefaultHistory, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, MaxHistory);
        var ids = await db.ProcessJobs.AsNoTracking()
            .OrderByDescending(j => j.Id)
            .Take(take)
            .Select(j => j.Id)
            .ToListAsync(ct);

        var result = new List<ProcessJobResponse>(ids.Count);
        foreach (var id in ids)
        {
            if (await LoadAsync(id, ct) is { } job) result.Add(job);
        }
        return result;
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProcessJobResponse>> Get(int id, CancellationToken ct)
    {
        var job = await LoadAsync(id, ct);
        return job is null ? NotFound() : job;
    }

    private async Task<ProcessJobResponse?> LoadAsync(int id, CancellationToken ct)
    {
        var job = await db.ProcessJobs.AsNoTracking()
            .Include(j => j.Steps)
            .Include(j => j.Locations).ThenInclude(l => l.Location)
            .AsSplitQuery()
            .FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job is null) return null;

        return new ProcessJobResponse(
            job.Id, job.FromDate, job.ToDate, job.Redownload, job.Status,
            job.CreatedAt, job.StartedAt, job.CompletedAt, job.Message,
            job.DaysProcessed, job.RowsWritten, job.AbsencesCreated,
            job.Locations
                .Select(l => new ProcessJobLocationResponse(l.LocationId, l.Location?.Name ?? "(removed)"))
                .OrderBy(l => l.Name)
                .ToList(),
            job.Steps
                .OrderBy(s => s.Id)
                .Select(s => new ProcessJobStepResponse(s.Id, s.DeviceName, s.ConnectionType, s.Status, s.Message))
                .ToList());
    }
}

using System.Text.Json;
using System.Threading.Channels;
using AttendanceApi.Data;
using AttendanceApi.Models;
using AttendanceApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Controllers;

public record SaveDeviceRequest(
    string Name,
    string IpAddress,
    int Port,
    string? SerialNumber,
    int LocationId,
    DeviceConnectionType? ConnectionType);

public record DeviceResponse(
    int Id,
    string Name,
    string IpAddress,
    int Port,
    string? SerialNumber,
    DateTime? LastSyncedAt,
    int LocationId,
    string LocationName,
    DeviceConnectionType ConnectionType,
    DeviceHealthStatus Health,
    DateTime? LastReachedAt,
    DateTime? LastErrorAt,
    string? LastError);

// Builds DeviceResponses with their health, for every endpoint that lists devices.
public static class DeviceResponses
{
    public static async Task<List<DeviceResponse>> ListAsync(
        AttendanceDbContext db, IQueryable<Device> devices, CancellationToken ct)
    {
        var rows = await devices
            .AsNoTracking()
            .OrderBy(d => d.Location!.Name)
            .ThenBy(d => d.Name)
            .Select(d => new { Device = d, LocationName = d.Location!.Name })
            .ToListAsync(ct);

        var agentSeen = await DeviceHealth.AgentLastSeenByLocationAsync(db, ct);
        var now = DateTime.UtcNow;
        return rows
            .Select(r => From(r.Device, r.LocationName, agentSeen.GetValueOrDefault(r.Device.LocationId), now))
            .ToList();
    }

    public static async Task<DeviceResponse> OneAsync(AttendanceDbContext db, Device device, CancellationToken ct)
    {
        var locationName = await db.Locations
            .Where(l => l.Id == device.LocationId)
            .Select(l => l.Name)
            .FirstAsync(ct);
        var agentSeen = await db.SiteAgents
            .Where(a => a.LocationId == device.LocationId)
            .MaxAsync(a => a.LastSeenAt, ct);

        return From(device, locationName, agentSeen, DateTime.UtcNow);
    }

    private static DeviceResponse From(Device d, string locationName, DateTime? agentLastSeenAt, DateTime now) => new(
        d.Id, d.Name, d.IpAddress, d.Port, d.SerialNumber, d.LastSyncedAt, d.LocationId, locationName,
        d.ConnectionType, DeviceHealth.Evaluate(d, agentLastSeenAt, now),
        d.ConnectionType == DeviceConnectionType.Agent ? DeviceHealth.LastAgentContact(d) : null,
        d.LastErrorAt, d.LastError);
}

public record TransferTemplatesRequest(int SourceDeviceId, int TargetDeviceId, List<DeviceUserRecord> Employees);

public record TransferStreamErrorPayload(string Message);

[ApiController]
[Route("api/[controller]")]
public class DevicesController(
    AttendanceDbContext db,
    DeviceSyncService syncService,
    DeviceTemplateTransferService transferService,
    AdmsTemplateService admsTemplates,
    IZkDeviceClient deviceClient) : ControllerBase
{
    private static readonly JsonSerializerOptions SseJsonOptions = new(JsonSerializerDefaults.Web);

    [HttpGet]
    public async Task<ActionResult<List<DeviceResponse>>> GetAll(
        [FromQuery] int? locationId, CancellationToken ct)
    {
        var query = db.Devices.AsQueryable();
        if (locationId is not null) query = query.Where(d => d.LocationId == locationId);

        return await DeviceResponses.ListAsync(db, query, ct);
    }

    [HttpPost]
    public async Task<ActionResult<DeviceResponse>> Create(SaveDeviceRequest request, CancellationToken ct)
    {
        var error = await ValidateAsync(request, ct);
        if (error is not null) return error;

        var device = new Device
        {
            Name = request.Name.Trim(),
            IpAddress = request.IpAddress.Trim(),
            Port = request.Port == 0 ? 4370 : request.Port,
            SerialNumber = request.SerialNumber,
            LocationId = request.LocationId,
            ConnectionType = request.ConnectionType ?? DeviceConnectionType.Direct,
        };
        db.Devices.Add(device);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetAll), new { id = device.Id }, await ToResponseAsync(device, ct));
    }

    // Moving a device to another location only affects punches synced afterwards:
    // they resolve employees in the new location. Stored history keeps its links.
    [HttpPut("{id:int}")]
    public async Task<ActionResult<DeviceResponse>> Update(int id, SaveDeviceRequest request, CancellationToken ct)
    {
        var device = await db.Devices.FindAsync([id], ct);
        if (device is null) return NotFound();

        var error = await ValidateAsync(request, ct);
        if (error is not null) return error;

        device.Name = request.Name.Trim();
        device.IpAddress = request.IpAddress.Trim();
        device.Port = request.Port == 0 ? 4370 : request.Port;
        device.SerialNumber = request.SerialNumber;
        device.LocationId = request.LocationId;
        device.ConnectionType = request.ConnectionType ?? device.ConnectionType;
        await db.SaveChangesAsync(ct);
        return Ok(await ToResponseAsync(device, ct));
    }

    private async Task<ActionResult?> ValidateAsync(SaveDeviceRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.IpAddress))
        {
            return BadRequest("Name and IP address are required.");
        }

        if (request.ConnectionType is { } type && !Enum.IsDefined(type))
        {
            return BadRequest("Unknown connection type.");
        }

        if (!await db.Locations.AnyAsync(l => l.Id == request.LocationId, ct))
        {
            return BadRequest("Choose a location for this device.");
        }

        return null;
    }

    private Task<DeviceResponse> ToResponseAsync(Device device, CancellationToken ct) =>
        DeviceResponses.OneAsync(db, device, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var device = await db.Devices.FindAsync(id);
        if (device is null) return NotFound();

        db.Devices.Remove(device);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:int}/sync")]
    public async Task<ActionResult<SyncResult>> Sync(int id, CancellationToken ct)
    {
        try
        {
            var result = await syncService.SyncAsync(id, ct);
            return Ok(result);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    // Streams one Server-Sent Event per employee as their transfer completes,
    // rather than one response after the whole batch finishes - so a UI can show
    // live per-employee progress instead of a single opaque "transferring…" wait.
    // A Channel bridges the synchronous onProgress callback (invoked from the
    // background thread doing the actual device I/O, see ZkemkeeperDeviceClient)
    // to this async request handler, which awaits and flushes each event in order.
    [HttpPost("transfer-templates")]
    public async Task TransferTemplates(TransferTemplatesRequest request, CancellationToken ct)
    {
        if (request.Employees.Count == 0)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            await Response.WriteAsync("At least one employee is required.", ct);
            return;
        }

        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";

        var channel = Channel.CreateUnbounded<TemplateTransferOutcome>();

        var transferTask = Task.Run(async () =>
        {
            try
            {
                await transferService.TransferAsync(
                    request.SourceDeviceId, request.TargetDeviceId, request.Employees,
                    outcome => channel.Writer.TryWrite(outcome), ct);
                channel.Writer.Complete();
            }
            catch (Exception ex)
            {
                channel.Writer.Complete(ex);
            }
        }, ct);

        try
        {
            await foreach (var outcome in channel.Reader.ReadAllAsync(ct))
            {
                await WriteSseEventAsync("outcome", outcome, ct);
            }
            await WriteSseEventAsync("done", new { }, ct);
        }
        catch (KeyNotFoundException ex)
        {
            await WriteSseEventAsync("error", new TransferStreamErrorPayload(ex.Message), ct);
        }
        catch (ArgumentException ex)
        {
            await WriteSseEventAsync("error", new TransferStreamErrorPayload(ex.Message), ct);
        }
        catch (InvalidOperationException ex)
        {
            await WriteSseEventAsync("error", new TransferStreamErrorPayload(ex.Message), ct);
        }

        await transferTask;
    }

    private async Task WriteSseEventAsync<T>(string eventName, T payload, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(payload, SseJsonOptions);
        await Response.WriteAsync($"event: {eventName}\ndata: {json}\n\n", ct);
        await Response.Body.FlushAsync(ct);
    }

    // Queries the terminal directly rather than the Employees table, so the
    // transfer page always shows exactly who is enrolled on that specific
    // device - the DB's Employees table has no per-device mapping (see
    // Employee.cs) and can drift from what a given terminal actually holds.
    [HttpGet("{id:int}/live-users")]
    public async Task<ActionResult<List<DeviceUserRecord>>> GetLiveUsers(int id, CancellationToken ct)
    {
        var device = await db.Devices.FindAsync([id], ct);
        if (device is null) return NotFound();

        try
        {
            var users = await deviceClient.GetUsersAsync(device.IpAddress, device.Port);
            return Ok(users.OrderBy(u => u.Name).ToList());
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status502BadGateway, ex.Message);
        }
    }

    [HttpGet("{id:int}/adms-templates")]
    public async Task<ActionResult<AdmsDeviceTemplateSummary>> GetAdmsTemplateSummary(int id, CancellationToken ct)
    {
        try
        {
            return Ok(await admsTemplates.GetDeviceSummaryAsync(id, ct));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("{id:int}/adms-pull-templates")]
    public async Task<ActionResult<object>> PullAdmsTemplates(int id, CancellationToken ct)
    {
        try
        {
            var queued = await admsTemplates.QueuePullTemplatesAsync(id, ct);
            return Ok(new { queuedCommands = queued });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpPost("adms-transfer-templates")]
    public async Task<ActionResult<QueueAdmsTransferResponse>> QueueAdmsTransfer(
        TransferTemplatesRequest request, CancellationToken ct)
    {
        if (request.Employees.Count == 0)
        {
            return BadRequest("At least one employee is required.");
        }

        try
        {
            var result = await admsTemplates.QueueTransferAsync(
                request.SourceDeviceId, request.TargetDeviceId, request.Employees, ct);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("adms-transfer-batches/{batchId}")]
    public async Task<ActionResult<AdmsBatchStatusResponse>> GetAdmsTransferBatch(
        string batchId, CancellationToken ct)
    {
        var status = await admsTemplates.GetBatchStatusAsync(batchId, ct);
        return status is null ? NotFound() : Ok(status);
    }
}

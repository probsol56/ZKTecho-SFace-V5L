using AttendanceApi.Data;
using AttendanceApi.Models;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

public record ParsedAdmsTemplate(
    string DeviceUserId,
    BiometricTemplateKind Kind,
    int BioType,
    int SlotIndex,
    string RawPayload);

public record AdmsDeviceTemplateSummary(
    int DeviceId,
    string? SerialNumber,
    DateTime? LastAdmsContactAt,
    int TotalFaceTemplates,
    int PendingCommands,
    List<string> FaceUserIds);

public record AdmsTransferEmployeeStatus(
    string DeviceUserId,
    string EmployeeName,
    int FaceCommands,
    int FingerprintCommands,
    string Status,
    string? Error);

public record AdmsBatchStatusResponse(
    string BatchId,
    int TotalCommands,
    int PendingCommands,
    int SentCommands,
    int SucceededCommands,
    int FailedCommands,
    bool IsComplete,
    List<AdmsBatchCommandItem> Commands);

public record AdmsBatchCommandItem(
    int Id,
    string? DeviceUserId,
    string Description,
    AdmsCommandStatus Status,
    int? ReturnCode,
    DateTime CreatedAt,
    DateTime? SentAt,
    DateTime? CompletedAt);

public record QueueAdmsTransferResponse(
    string BatchId,
    int QueuedCommands,
    List<AdmsTransferEmployeeStatus> Employees);

public class AdmsTemplateService(AttendanceDbContext db, ILogger<AdmsTemplateService> logger)
{
    private const int MaxCommandsPerPoll = 10;
    private const int MaxPayloadBytesPerPoll = 200 * 1024;
    private static readonly TimeSpan StaleSentTimeout = TimeSpan.FromMinutes(2);

    public async Task<int> UpsertTemplatesAsync(
        int deviceId, IReadOnlyList<ParsedAdmsTemplate> templates, CancellationToken ct)
    {
        if (templates.Count == 0) return 0;

        var userIds = templates.Select(t => t.DeviceUserId).Distinct().ToList();
        var existing = await db.DeviceBiometricTemplates
            .Where(t => t.DeviceId == deviceId && userIds.Contains(t.DeviceUserId))
            .ToListAsync(ct);

        var byKey = existing.ToDictionary(t => (t.DeviceUserId, t.Kind, t.BioType, t.SlotIndex));
        var now = DateTime.UtcNow;
        var count = 0;

        foreach (var item in templates)
        {
            var key = (item.DeviceUserId, item.Kind, item.BioType, item.SlotIndex);
            if (byKey.TryGetValue(key, out var row))
            {
                row.RawPayload = item.RawPayload;
                row.UpdatedAt = now;
            }
            else
            {
                row = new DeviceBiometricTemplate
                {
                    DeviceId = deviceId,
                    DeviceUserId = item.DeviceUserId,
                    Kind = item.Kind,
                    BioType = item.BioType,
                    SlotIndex = item.SlotIndex,
                    RawPayload = item.RawPayload,
                    UpdatedAt = now,
                };
                db.DeviceBiometricTemplates.Add(row);
                byKey[key] = row;
            }
            count++;
        }

        await db.SaveChangesAsync(ct);
        return count;
    }

    public async Task<AdmsDeviceTemplateSummary> GetDeviceSummaryAsync(int deviceId, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId, ct)
            ?? throw new KeyNotFoundException($"Device {deviceId} not found");

        var faceUserIds = await db.DeviceBiometricTemplates
            .AsNoTracking()
            .Where(t => t.DeviceId == deviceId
                && (t.Kind == BiometricTemplateKind.BioPhoto
                    || (t.Kind == BiometricTemplateKind.BioData && t.BioType == 9)))
            .Select(t => t.DeviceUserId)
            .Distinct()
            .ToListAsync(ct);

        var pendingCommands = await db.AdmsCommands
            .AsNoTracking()
            .CountAsync(c => c.DeviceId == deviceId
                && (c.Status == AdmsCommandStatus.Pending || c.Status == AdmsCommandStatus.Sent), ct);

        return new AdmsDeviceTemplateSummary(
            device.Id,
            device.SerialNumber,
            device.LastSyncedAt,
            faceUserIds.Count,
            pendingCommands,
            faceUserIds);
    }

    public async Task<int> QueuePullTemplatesAsync(int deviceId, CancellationToken ct)
    {
        var device = await db.Devices.FindAsync([deviceId], ct)
            ?? throw new KeyNotFoundException($"Device {deviceId} not found");

        if (string.IsNullOrWhiteSpace(device.SerialNumber))
        {
            throw new InvalidOperationException(
                $"Device '{device.Name}' has no Serial Number configured. Set its Serial Number and point its ADMS Cloud Server Setting to this server first.");
        }

        var now = DateTime.UtcNow;
        var commands = new[]
        {
            new AdmsCommand
            {
                DeviceId = deviceId,
                CommandText = "DATA QUERY tablename=BIOPHOTO,fielddesc=*,filter=*",
                Description = "Pull Visible Light face templates (BIOPHOTO)",
                Status = AdmsCommandStatus.Pending,
                CreatedAt = now,
            },
            new AdmsCommand
            {
                DeviceId = deviceId,
                CommandText = "DATA QUERY tablename=BIODATA,fielddesc=*,filter=Type=9",
                Description = "Pull Visible Light face templates (BIODATA Type=9)",
                Status = AdmsCommandStatus.Pending,
                CreatedAt = now,
            },
            new AdmsCommand
            {
                DeviceId = deviceId,
                CommandText = "CHECK",
                Description = "Trigger device sync check",
                Status = AdmsCommandStatus.Pending,
                CreatedAt = now,
            },
        };

        db.AdmsCommands.AddRange(commands);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Queued {Count} ADMS template pull command(s) for device {DeviceName} (SN={SerialNumber})",
            commands.Length, device.Name, device.SerialNumber);

        return commands.Length;
    }

    public async Task<QueueAdmsTransferResponse> QueueTransferAsync(
        int sourceDeviceId, int targetDeviceId, IReadOnlyList<DeviceUserRecord> employees, CancellationToken ct)
    {
        if (sourceDeviceId == targetDeviceId)
        {
            throw new ArgumentException("Source and target device must be different.");
        }

        var source = await db.Devices.FindAsync([sourceDeviceId], ct)
            ?? throw new KeyNotFoundException($"Device {sourceDeviceId} not found");
        var target = await db.Devices.FindAsync([targetDeviceId], ct)
            ?? throw new KeyNotFoundException($"Device {targetDeviceId} not found");

        if (string.IsNullOrWhiteSpace(target.SerialNumber))
        {
            throw new InvalidOperationException(
                $"Target device '{target.Name}' has no Serial Number configured for ADMS.");
        }

        var userIds = employees.Select(e => e.DeviceUserId).Distinct().ToList();
        var cachedTemplates = await db.DeviceBiometricTemplates
            .AsNoTracking()
            .Where(t => t.DeviceId == sourceDeviceId && userIds.Contains(t.DeviceUserId))
            .ToListAsync(ct);

        var templatesByUser = cachedTemplates
            .GroupBy(t => t.DeviceUserId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var batchId = Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;
        var commands = new List<AdmsCommand>();
        var statuses = new List<AdmsTransferEmployeeStatus>();

        foreach (var employee in employees)
        {
            if (!templatesByUser.TryGetValue(employee.DeviceUserId, out var userTemplates) || userTemplates.Count == 0)
            {
                statuses.Add(new AdmsTransferEmployeeStatus(
                    employee.DeviceUserId,
                    employee.Name ?? employee.DeviceUserId,
                    0,
                    0,
                    "Skipped",
                    "No ADMS face/biometric templates cached from source device. Click 'Pull faces (ADMS)' first."));
                continue;
            }

            // Ensure the user record exists on the target device before pushing templates.
            var safeName = (employee.Name ?? employee.DeviceUserId).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
            var safeCard = (employee.CardNumber ?? string.Empty).Replace('\t', ' ').Trim();
            commands.Add(new AdmsCommand
            {
                DeviceId = targetDeviceId,
                CommandText = $"DATA UPDATE USERINFO PIN={employee.DeviceUserId}\tName={safeName}\tPri={employee.Role}\tPasswd=\tCard={safeCard}\tGrp=1\tTZ=0000000100000000",
                Description = $"Create/update user {employee.Name} ({employee.DeviceUserId})",
                DeviceUserId = employee.DeviceUserId,
                BatchId = batchId,
                Status = AdmsCommandStatus.Pending,
                CreatedAt = now,
            });

            var faceCount = 0;
            var fpCount = 0;

            foreach (var tpl in userTemplates)
            {
                var (cmdPrefix, desc) = tpl.Kind switch
                {
                    BiometricTemplateKind.BioPhoto => ("DATA UPDATE BIOPHOTO", $"Push face (BIOPHOTO) for {employee.Name}"),
                    BiometricTemplateKind.BioData => ("DATA UPDATE BIODATA", $"Push face (BIODATA) for {employee.Name}"),
                    BiometricTemplateKind.Fingerprint => ("DATA UPDATE FINGERTMP", $"Push fingerprint for {employee.Name}"),
                    _ => ("DATA UPDATE BIODATA", $"Push biometric for {employee.Name}"),
                };

                if (tpl.Kind == BiometricTemplateKind.Fingerprint) fpCount++;
                else faceCount++;

                commands.Add(new AdmsCommand
                {
                    DeviceId = targetDeviceId,
                    CommandText = $"{cmdPrefix} {tpl.RawPayload}",
                    Description = desc,
                    DeviceUserId = employee.DeviceUserId,
                    BatchId = batchId,
                    Status = AdmsCommandStatus.Pending,
                    CreatedAt = now,
                });
            }

            statuses.Add(new AdmsTransferEmployeeStatus(
                employee.DeviceUserId,
                safeName,
                faceCount,
                fpCount,
                "Queued",
                null));
        }

        if (commands.Count > 0)
        {
            db.AdmsCommands.AddRange(commands);
            await db.SaveChangesAsync(ct);
        }

        logger.LogInformation(
            "Queued ADMS transfer batch {BatchId}: {CommandCount} command(s) from {Source} to {Target} (SN={TargetSn})",
            batchId, commands.Count, source.Name, target.Name, target.SerialNumber);

        return new QueueAdmsTransferResponse(batchId, commands.Count, statuses);
    }

    public async Task<AdmsBatchStatusResponse?> GetBatchStatusAsync(string batchId, CancellationToken ct)
    {
        var commands = await db.AdmsCommands
            .AsNoTracking()
            .Where(c => c.BatchId == batchId)
            .OrderBy(c => c.Id)
            .ToListAsync(ct);

        if (commands.Count == 0) return null;

        var pending = commands.Count(c => c.Status == AdmsCommandStatus.Pending);
        var sent = commands.Count(c => c.Status == AdmsCommandStatus.Sent);
        var succeeded = commands.Count(c => c.Status == AdmsCommandStatus.Succeeded);
        var failed = commands.Count(c => c.Status == AdmsCommandStatus.Failed);

        return new AdmsBatchStatusResponse(
            batchId,
            commands.Count,
            pending,
            sent,
            succeeded,
            failed,
            pending == 0 && sent == 0,
            commands.Select(c => new AdmsBatchCommandItem(
                c.Id, c.DeviceUserId, c.Description, c.Status, c.ReturnCode, c.CreatedAt, c.SentAt, c.CompletedAt)).ToList());
    }

    public async Task<string> DequeueCommandsForDeviceAsync(string serialNumber, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.SerialNumber == serialNumber, ct);
        if (device is null) return "OK";

        var now = DateTime.UtcNow;
        device.LastSyncedAt = now;

        var staleCutoff = now - StaleSentTimeout;
        var candidates = await db.AdmsCommands
            .Where(c => c.DeviceId == device.Id
                && (c.Status == AdmsCommandStatus.Pending
                    || (c.Status == AdmsCommandStatus.Sent && c.SentAt < staleCutoff)))
            .OrderBy(c => c.Id)
            .Take(MaxCommandsPerPoll)
            .ToListAsync(ct);

        if (candidates.Count == 0)
        {
            await db.SaveChangesAsync(ct);
            return "OK";
        }

        var lines = new List<string>();
        var totalBytes = 0;

        foreach (var cmd in candidates)
        {
            var line = $"C:{cmd.Id}:{cmd.CommandText}";
            if (lines.Count > 0 && totalBytes + line.Length > MaxPayloadBytesPerPoll)
            {
                break;
            }

            cmd.Status = AdmsCommandStatus.Sent;
            cmd.SentAt = now;
            lines.Add(line);
            totalBytes += line.Length + 1;
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Delivered {Count} ADMS command(s) ({Bytes} bytes) to {DeviceName} (SN={SerialNumber})",
            lines.Count, totalBytes, device.Name, serialNumber);

        return string.Join('\n', lines) + "\n";
    }

    public async Task AcknowledgeCommandsAsync(string serialNumber, string body, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.SerialNumber == serialNumber, ct);
        if (device is null) return;

        var parsed = ParseDeviceCmdResults(body);
        if (parsed.Count == 0) return;

        var ids = parsed.Select(p => p.CommandId).Distinct().ToList();
        var commands = await db.AdmsCommands
            .Where(c => c.DeviceId == device.Id && ids.Contains(c.Id))
            .ToListAsync(ct);

        var byId = commands.ToDictionary(c => c.Id);
        var now = DateTime.UtcNow;

        foreach (var (cmdId, returnCode) in parsed)
        {
            if (!byId.TryGetValue(cmdId, out var cmd)) continue;
            cmd.ReturnCode = returnCode;
            cmd.Status = returnCode == 0 ? AdmsCommandStatus.Succeeded : AdmsCommandStatus.Failed;
            cmd.CompletedAt = now;

            if (returnCode == 0)
            {
                logger.LogInformation(
                    "ADMS command {CmdId} ({Description}) succeeded on {DeviceName} (SN={SerialNumber})",
                    cmd.Id, cmd.Description, device.Name, serialNumber);
            }
            else
            {
                logger.LogWarning(
                    "ADMS command {CmdId} ({Description}) failed on {DeviceName} (SN={SerialNumber}) with Return={ReturnCode}",
                    cmd.Id, cmd.Description, device.Name, serialNumber, returnCode);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    // Parses BIOPHOTO, BIODATA, and FP records from OPERLOG, BIOPHOTO, BIODATA, or querydata bodies.
    public static List<ParsedAdmsTemplate> ParseBiometricLines(string body, string? tableName)
    {
        var result = new List<ParsedAdmsTemplate>();
        if (string.IsNullOrWhiteSpace(body)) return result;

        foreach (var rawLine in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim('\r').Trim();
            if (line.Length == 0) continue;

            BiometricTemplateKind? kind = null;
            string payload = line;

            if (line.StartsWith("BIOPHOTO ", StringComparison.OrdinalIgnoreCase))
            {
                kind = BiometricTemplateKind.BioPhoto;
                payload = line["BIOPHOTO ".Length..].Trim();
            }
            else if (line.StartsWith("BIODATA ", StringComparison.OrdinalIgnoreCase))
            {
                kind = BiometricTemplateKind.BioData;
                payload = line["BIODATA ".Length..].Trim();
            }
            else if (line.StartsWith("FP ", StringComparison.OrdinalIgnoreCase))
            {
                kind = BiometricTemplateKind.Fingerprint;
                payload = line["FP ".Length..].Trim();
            }
            else if (string.Equals(tableName, "BIOPHOTO", StringComparison.OrdinalIgnoreCase) && line.Contains('='))
            {
                kind = BiometricTemplateKind.BioPhoto;
            }
            else if (string.Equals(tableName, "BIODATA", StringComparison.OrdinalIgnoreCase) && line.Contains('='))
            {
                kind = BiometricTemplateKind.BioData;
            }

            if (kind is null) continue;

            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in payload.Split('\t', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = part.IndexOf('=');
                if (eq > 0)
                {
                    fields[part[..eq].Trim()] = part[(eq + 1)..].Trim();
                }
            }

            if (!fields.TryGetValue("PIN", out var pin) || string.IsNullOrWhiteSpace(pin)) continue;

            var hasContent = kind switch
            {
                BiometricTemplateKind.BioPhoto => fields.TryGetValue("Content", out var c) && !string.IsNullOrEmpty(c),
                BiometricTemplateKind.BioData => fields.TryGetValue("Tmp", out var t) && !string.IsNullOrEmpty(t),
                BiometricTemplateKind.Fingerprint => fields.TryGetValue("TMP", out var f) && !string.IsNullOrEmpty(f),
                _ => false,
            };
            if (!hasContent) continue;

            var bioType = int.TryParse(fields.GetValueOrDefault("Type"), out var parsedType)
                ? parsedType
                : kind == BiometricTemplateKind.BioPhoto ? 9 : kind == BiometricTemplateKind.Fingerprint ? 1 : 0;

            var slotIndex = 0;
            if (int.TryParse(fields.GetValueOrDefault("Index"), out var idx)) slotIndex = idx;
            else if (int.TryParse(fields.GetValueOrDefault("FID"), out var fid)) slotIndex = fid;
            else if (int.TryParse(fields.GetValueOrDefault("No"), out var no)) slotIndex = no;

            result.Add(new ParsedAdmsTemplate(pin, kind.Value, bioType, slotIndex, payload));
        }

        return result;
    }

    // Parses POST /iclock/devicecmd bodies like "ID=42&Return=0&CMD=DATA" (one per line).
    public static List<(int CommandId, int ReturnCode)> ParseDeviceCmdResults(string body)
    {
        var results = new List<(int, int)>();
        if (string.IsNullOrWhiteSpace(body)) return results;

        foreach (var rawLine in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim('\r').Trim();
            if (line.Length == 0) continue;

            int? id = null;
            int? ret = null;
            foreach (var pair in line.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                var key = pair[..eq].Trim();
                var val = pair[(eq + 1)..].Trim();

                if (key.Equals("ID", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out var parsedId))
                {
                    id = parsedId;
                }
                else if (key.Equals("Return", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out var parsedRet))
                {
                    ret = parsedRet;
                }
            }

            if (id is not null && ret is not null)
            {
                results.Add((id.Value, ret.Value));
            }
        }

        return results;
    }
}

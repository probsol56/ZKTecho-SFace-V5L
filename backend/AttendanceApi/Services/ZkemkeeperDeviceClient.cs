using zkemkeeper;

namespace AttendanceApi.Services;

// Wraps ZKTeco's zkemkeeper.dll COM SDK (CZKEM), the same component the ZKTeco
// "Att.exe" desktop software uses to talk to standalone terminals like the
// SpeedFace-V5L over TCP/IP. It's a 32-bit-only COM server registered via
// regsvr32 (ProgID zkemkeeper.ZKEM) - see AttendanceApi.csproj for the
// PlatformTarget=x86 requirement and the generated interop reference.
//
// The SDK's read APIs are cursor-based: ReadAllUserID/ReadGeneralLogData pull the
// whole table into an in-memory buffer on the device connection, then
// SSR_GetAllUserInfo/SSR_GetGeneralLogData are called repeatedly to drain one row
// at a time until they return false.
public class ZkemkeeperDeviceClient(ILogger<ZkemkeeperDeviceClient> logger) : IZkDeviceClient
{
    // The SDK addresses connections by a machine-number handle, not IP - after
    // Connect_Net establishes a single-device session this is always 1.
    private const int MachineNumber = 1;

    public Task<IReadOnlyList<DeviceUserRecord>> GetUsersAsync(string ipAddress, int port)
    {
        return Task.Run<IReadOnlyList<DeviceUserRecord>>(() =>
        {
            var zk = Connect(ipAddress, port);
            try
            {
                var users = new List<DeviceUserRecord>();
                if (zk.ReadAllUserID(MachineNumber))
                {
                    while (zk.SSR_GetAllUserInfo(
                               MachineNumber,
                               out var deviceUserId,
                               out var name,
                               out _,
                               out var privilege,
                               out _))
                    {
                        zk.GetStrCardNumber(out var cardNumber);
                        users.Add(new DeviceUserRecord(
                            deviceUserId,
                            name,
                            string.IsNullOrWhiteSpace(cardNumber) ? null : cardNumber,
                            privilege));
                    }
                }
                return users;
            }
            finally
            {
                zk.Disconnect();
            }
        });
    }

    public Task<IReadOnlyList<DeviceAttendanceRecord>> GetAttendanceLogsAsync(string ipAddress, int port)
    {
        return Task.Run<IReadOnlyList<DeviceAttendanceRecord>>(() =>
        {
            var zk = Connect(ipAddress, port);
            try
            {
                var logs = new List<DeviceAttendanceRecord>();
                var workCode = 0; // [in, out] param the SDK doesn't actually consume as input
                if (zk.ReadGeneralLogData(MachineNumber))
                {
                    while (zk.SSR_GetGeneralLogData(
                               MachineNumber,
                               out var deviceUserId,
                               out var verifyMode,
                               out var inOutMode,
                               out var year,
                               out var month,
                               out var day,
                               out var hour,
                               out var minute,
                               out var second,
                               ref workCode))
                    {
                        // The terminal reports its own wall clock, configured to the
                        // office timezone - not the API host's, which may differ.
                        var timestamp = BusinessTime.ToUtc(
                            new DateTime(year, month, day, hour, minute, second));
                        logs.Add(new DeviceAttendanceRecord(deviceUserId, timestamp, verifyMode, inOutMode));
                    }
                }
                return logs;
            }
            finally
            {
                zk.Disconnect();
            }
        });
    }

    private const int MaxFingerIndex = 9; // ZK protocol supports finger slots 0-9
    private const int LegacyFaceIndex = 50; // zkemkeeper's standard index for GetUserFaceStr/SetUserFaceStr (all face templates)
    private const int BioTemplateBufferSize = 10 * 1024 * 1024; // 10 MB for Visible Light face tables
    private const string VisibleLightFaceType = "9"; // ZKTeco unified biometric type code for Visible Light Face
    private static readonly string[] BioTemplateTables = ["pers_biotemplate", "biodata"];

    public Task<IReadOnlyDictionary<string, DeviceUserTemplates>> GetTemplatesAsync(
        string ipAddress, int port, IReadOnlyList<string> deviceUserIds)
    {
        return Task.Run<IReadOnlyDictionary<string, DeviceUserTemplates>>(() =>
        {
            var zk = Connect(ipAddress, port);
            try
            {
                var requestedIds = new HashSet<string>(deviceUserIds, StringComparer.Ordinal);
                var visibleLightByUser = ReadVisibleLightFaces(zk, ipAddress, port, requestedIds);

                var result = new Dictionary<string, DeviceUserTemplates>();
                foreach (var deviceUserId in deviceUserIds)
                {
                    var fingerprints = new List<DeviceTemplateRecord>();
                    for (var fingerIndex = 0; fingerIndex <= MaxFingerIndex; fingerIndex++)
                    {
                        if (zk.GetUserTmpExStr(
                                MachineNumber, deviceUserId, fingerIndex, out var flag, out var tmpData, out var tmpLength)
                            && tmpLength > 0)
                        {
                            fingerprints.Add(new DeviceTemplateRecord(TemplateKind.Fingerprint, fingerIndex, flag, tmpData));
                        }
                    }

                    visibleLightByUser.TryGetValue(deviceUserId, out var visibleLightFaces);
                    visibleLightFaces ??= [];

                    // Fallback to legacy GetUserFaceStr (index 50) for non-Visible-Light terminals
                    // when the device did not return a Type=9 Visible Light face template.
                    var faces = new List<DeviceTemplateRecord>();
                    if (visibleLightFaces.Count == 0)
                    {
                        var faceData = string.Empty;
                        var faceLength = 0;
                        if (zk.GetUserFaceStr(MachineNumber, deviceUserId, LegacyFaceIndex, ref faceData, ref faceLength)
                            && faceLength > 0)
                        {
                            faces.Add(new DeviceTemplateRecord(TemplateKind.Face, LegacyFaceIndex, 0, faceData));
                        }
                    }

                    var templates = new DeviceUserTemplates(fingerprints, faces, visibleLightFaces);
                    if (!templates.IsEmpty)
                    {
                        result[deviceUserId] = templates;
                    }
                }
                return result;
            }
            finally
            {
                zk.Disconnect();
            }
        });
    }

    public Task WriteTemplatesAsync(
        string ipAddress, int port,
        IReadOnlyList<(DeviceUserRecord User, DeviceUserTemplates Templates)> users,
        Action<TemplateWriteResult> onProgress)
    {
        return Task.Run(() =>
        {
            var zk = Connect(ipAddress, port);
            try
            {
                zk.BASE64 = 1;

                // Disable the device while writing so an in-progress finger/face
                // scan can't race the enrollment write for the same user.
                zk.EnableDevice(MachineNumber, false);

                foreach (var (user, templates) in users)
                {
                    // SSR_SetUserInfo has no card-number parameter - the SDK reads it
                    // from this "current" context, which persists across calls on the
                    // same connection. Always set it (blank when absent) so a card
                    // number doesn't leak from the previous user in this batch.
                    zk.SetStrCardNumber(user.CardNumber ?? string.Empty);

                    var userOk = zk.SSR_SetUserInfo(MachineNumber, user.DeviceUserId, user.Name, string.Empty, user.Role, true);
                    if (!userOk)
                    {
                        onProgress(new TemplateWriteResult(
                            user.DeviceUserId, false, 0, 0, "Failed to create or update user on the target device."));
                        continue;
                    }

                    var fingerprintsWritten = 0;
                    var fingerprintsOk = true;
                    foreach (var fingerprint in templates.Fingerprints)
                    {
                        if (zk.SetUserTmpExStr(
                                MachineNumber, user.DeviceUserId, fingerprint.Index, fingerprint.Flag, fingerprint.Data))
                        {
                            fingerprintsWritten++;
                        }
                        else
                        {
                            fingerprintsOk = false;
                        }
                    }

                    var facesWritten = 0;
                    var facesOk = true;
                    foreach (var face in templates.Faces)
                    {
                        if (zk.SetUserFaceStr(MachineNumber, user.DeviceUserId, face.Index, face.Data, face.Data.Length))
                        {
                            facesWritten++;
                        }
                        else
                        {
                            facesOk = false;
                        }
                    }

                    foreach (var vlFace in templates.VisibleLightFaces)
                    {
                        if (WriteVisibleLightFace(zk, ipAddress, port, user.DeviceUserId, vlFace))
                        {
                            facesWritten++;
                        }
                        else
                        {
                            facesOk = false;
                        }
                    }

                    var allOk = fingerprintsOk && facesOk;
                    string? error = null;
                    if (!allOk)
                    {
                        error = !facesOk && !fingerprintsOk
                            ? "Failed to write fingerprint and face templates to the target device."
                            : !facesOk
                                ? "Failed to write face template to the target device."
                                : "Failed to write fingerprint template(s) to the target device.";
                    }

                    onProgress(new TemplateWriteResult(
                        user.DeviceUserId, allOk, fingerprintsWritten, facesWritten, error));
                }

                zk.RefreshData(MachineNumber);
            }
            finally
            {
                zk.EnableDevice(MachineNumber, true);
                zk.Disconnect();
            }
        });
    }

    // Visible Light terminals (e.g., SpeedFace-V5L) store face templates in the
    // unified biometric table (pers_biotemplate or biodata) with Type=9 rather than
    // legacy GetUserFaceStr. Read once per transfer batch and index by user PIN.
    private Dictionary<string, List<VisibleLightFaceRecord>> ReadVisibleLightFaces(
        CZKEMClass zk, string ipAddress, int port, HashSet<string> requestedIds)
    {
        var byUser = new Dictionary<string, List<VisibleLightFaceRecord>>(StringComparer.Ordinal);
        zk.BASE64 = 1;

        foreach (var tableName in BioTemplateTables)
        {
            var buffer = string.Empty;
            var ok = zk.SSR_GetDeviceData(
                MachineNumber, out buffer, BioTemplateBufferSize, tableName, "*", $"Type={VisibleLightFaceType}", string.Empty);

            if (!ok || string.IsNullOrWhiteSpace(buffer))
            {
                // Some firmware builds reject filter expressions on SSR_GetDeviceData;
                // retry unfiltered and filter Type=9 in memory.
                ok = zk.SSR_GetDeviceData(
                    MachineNumber, out buffer, BioTemplateBufferSize, tableName, "*", string.Empty, string.Empty);
            }

            if (!ok)
            {
                var err = 0;
                zk.GetLastError(ref err);
                logger.LogDebug(
                    "SSR_GetDeviceData({Table}) on {Ip}:{Port} returned false (SDK error {Error})",
                    tableName, ipAddress, port, err);
                continue;
            }

            if (string.IsNullOrWhiteSpace(buffer)) continue;

            var count = ParseBioTemplateBuffer(tableName, buffer, requestedIds, byUser);
            logger.LogInformation(
                "Read {Count} Visible Light face template(s) from {Table} on {Ip}:{Port}",
                count, tableName, ipAddress, port);

            // Stop at the first table that responded successfully (even if 0 requested
            // users had faces) so we don't duplicate rows across table aliases.
            break;
        }

        return byUser;
    }

    private bool WriteVisibleLightFace(
        CZKEMClass zk, string ipAddress, int port, string deviceUserId, VisibleLightFaceRecord vlFace)
    {
        if (zk.SSR_SetDeviceData(MachineNumber, vlFace.TableName, vlFace.RowData, string.Empty))
        {
            return true;
        }

        var firstErr = 0;
        zk.GetLastError(ref firstErr);

        // If the target firmware expects the alternate table alias (pers_biotemplate vs biodata),
        // retry once with the other name before failing.
        foreach (var altTable in BioTemplateTables)
        {
            if (string.Equals(altTable, vlFace.TableName, StringComparison.OrdinalIgnoreCase)) continue;
            if (zk.SSR_SetDeviceData(MachineNumber, altTable, vlFace.RowData, string.Empty))
            {
                return true;
            }
        }

        logger.LogWarning(
            "Failed to write Visible Light face template for user {UserId} to {Ip}:{Port} via {Table} (SDK error {Error})",
            deviceUserId, ipAddress, port, vlFace.TableName, firstErr);
        return false;
    }

    internal static int ParseBioTemplateBuffer(
        string tableName,
        string buffer,
        HashSet<string> requestedIds,
        Dictionary<string, List<VisibleLightFaceRecord>> byUser)
    {
        var lines = buffer.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return 0;

        var added = 0;

        // Format A: Key=Value pairs per line (e.g., Pin=1001\tValid=1\t...\tType=9\t...\tTmp=...)
        if (lines[0].Contains('='))
        {
            foreach (var rawLine in lines)
            {
                var delimiter = rawLine.Contains('\t') ? '\t' : ',';
                var parts = rawLine.Split(delimiter, StringSplitOptions.RemoveEmptyEntries);
                string? pin = null;
                string? type = null;
                string? tmp = null;

                foreach (var part in parts)
                {
                    var eq = part.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = part[..eq].Trim();
                    var val = part[(eq + 1)..].Trim();

                    if (key.Equals("Pin", StringComparison.OrdinalIgnoreCase)) pin = val;
                    else if (key.Equals("Type", StringComparison.OrdinalIgnoreCase)) type = val;
                    else if (key.Equals("Tmp", StringComparison.OrdinalIgnoreCase)) tmp = val;
                }

                if (pin is null || type != VisibleLightFaceType || string.IsNullOrEmpty(tmp)) continue;
                if (!requestedIds.Contains(pin)) continue;

                var normalizedRow = delimiter == '\t' ? rawLine.Trim() : string.Join('\t', parts);
                AddVisibleLightFace(byUser, pin, new VisibleLightFaceRecord(tableName, normalizedRow));
                added++;
            }

            return added;
        }

        // Format B: Header line followed by delimited data rows (standard SSR_GetDeviceData output)
        var headerLine = lines[0];
        var sep = headerLine.Contains('\t') ? '\t' : ',';
        var headers = headerLine.Split(sep).Select(h => h.Trim()).ToArray();

        var pinIdx = Array.FindIndex(headers, h => h.Equals("Pin", StringComparison.OrdinalIgnoreCase));
        var typeIdx = Array.FindIndex(headers, h => h.Equals("Type", StringComparison.OrdinalIgnoreCase));
        var tmpIdx = Array.FindIndex(headers, h => h.Equals("Tmp", StringComparison.OrdinalIgnoreCase));
        if (pinIdx < 0 || typeIdx < 0 || tmpIdx < 0) return 0;

        for (var i = 1; i < lines.Length; i++)
        {
            var values = lines[i].Split(sep);
            if (values.Length < headers.Length) continue;

            var pin = values[pinIdx].Trim();
            var type = values[typeIdx].Trim();
            var tmp = values[tmpIdx].Trim();

            if (type != VisibleLightFaceType || string.IsNullOrEmpty(tmp)) continue;
            if (!requestedIds.Contains(pin)) continue;

            var kvPairs = new string[headers.Length];
            for (var col = 0; col < headers.Length; col++)
            {
                kvPairs[col] = $"{headers[col]}={values[col].Trim()}";
            }

            AddVisibleLightFace(byUser, pin, new VisibleLightFaceRecord(tableName, string.Join('\t', kvPairs)));
            added++;
        }

        return added;
    }

    private static void AddVisibleLightFace(
        Dictionary<string, List<VisibleLightFaceRecord>> byUser,
        string pin,
        VisibleLightFaceRecord record)
    {
        if (!byUser.TryGetValue(pin, out var list))
        {
            list = [];
            byUser[pin] = list;
        }
        list.Add(record);
    }

    private static CZKEMClass Connect(string ipAddress, int port)
    {
        var zk = new CZKEMClass();
        if (!zk.Connect_Net(ipAddress, port))
        {
            throw new InvalidOperationException($"Could not connect to device at {ipAddress}:{port}");
        }
        return zk;
    }
}

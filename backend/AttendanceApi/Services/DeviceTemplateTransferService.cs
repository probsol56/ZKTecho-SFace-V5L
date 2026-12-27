using AttendanceApi.Data;
using Microsoft.EntityFrameworkCore;

namespace AttendanceApi.Services;

public record TemplateTransferOutcome(
    string DeviceUserId,
    string EmployeeName,
    bool Success,
    string? Error,
    int FingerprintsTransferred = 0,
    int FacesTransferred = 0,
    bool? Verified = null);

// Transfers fingerprint/face templates directly between two terminals, keyed by
// device user ID. This deliberately never reads or writes the Employees table -
// the employee list shown for a transfer always comes from a live query of the
// source device (see DevicesController.GetLiveUsers), so what the user picks
// from is guaranteed to match what actually exists on that terminal.
public class DeviceTemplateTransferService(
    AttendanceDbContext db, IZkDeviceClient deviceClient, ILogger<DeviceTemplateTransferService> logger)
{
    // onProgress is invoked once per employee as their write completes, and once
    // more per written employee after read-back verification against the target
    // device, so a caller can stream live status and update rows in place.
    public async Task TransferAsync(
        int sourceDeviceId, int targetDeviceId, IReadOnlyList<DeviceUserRecord> employees,
        Action<TemplateTransferOutcome> onProgress, CancellationToken ct = default)
    {
        if (sourceDeviceId == targetDeviceId)
        {
            throw new ArgumentException("Source and target device must be different.");
        }

        var source = await db.Devices.FindAsync([sourceDeviceId], ct)
            ?? throw new KeyNotFoundException($"Device {sourceDeviceId} not found");
        var target = await db.Devices.FindAsync([targetDeviceId], ct)
            ?? throw new KeyNotFoundException($"Device {targetDeviceId} not found");

        var deviceUserIds = employees.Select(e => e.DeviceUserId).ToList();
        var templatesByUser = await deviceClient.GetTemplatesAsync(source.IpAddress, source.Port, deviceUserIds);

        var toWrite = new List<(DeviceUserRecord User, DeviceUserTemplates Templates)>();

        foreach (var employee in employees)
        {
            if (templatesByUser.TryGetValue(employee.DeviceUserId, out var templates))
            {
                toWrite.Add((employee, templates));
            }
            else
            {
                onProgress(new TemplateTransferOutcome(
                    employee.DeviceUserId, employee.Name, false, "No fingerprint or face templates found on the source device."));
            }
        }

        var writtenOutcomes = new List<TemplateTransferOutcome>();
        if (toWrite.Count > 0)
        {
            var namesByDeviceUserId = toWrite.ToDictionary(x => x.User.DeviceUserId, x => x.User.Name);

            await deviceClient.WriteTemplatesAsync(target.IpAddress, target.Port, toWrite, result =>
            {
                var outcome = new TemplateTransferOutcome(
                    result.DeviceUserId,
                    namesByDeviceUserId[result.DeviceUserId],
                    result.Success,
                    result.Error,
                    result.FingerprintsWritten,
                    result.FacesWritten,
                    Verified: null);

                if (result.Success)
                {
                    writtenOutcomes.Add(outcome);
                }

                onProgress(outcome);
            });
        }

        var verifiedCount = 0;
        if (writtenOutcomes.Count > 0)
        {
            try
            {
                var writtenIds = writtenOutcomes.Select(o => o.DeviceUserId).ToList();
                var targetTemplatesByUser = await deviceClient.GetTemplatesAsync(target.IpAddress, target.Port, writtenIds);

                foreach (var outcome in writtenOutcomes)
                {
                    targetTemplatesByUser.TryGetValue(outcome.DeviceUserId, out var targetTemplates);
                    var targetFingerprints = targetTemplates?.Fingerprints.Count ?? 0;
                    var targetFaces = (targetTemplates?.Faces.Count ?? 0) + (targetTemplates?.VisibleLightFaces.Count ?? 0);

                    var facesConfirmed = outcome.FacesTransferred == 0 || targetFaces > 0;
                    var fingerprintsConfirmed = outcome.FingerprintsTransferred == 0 || targetFingerprints > 0;
                    var verified = facesConfirmed && fingerprintsConfirmed;

                    if (verified) verifiedCount++;

                    string? verificationError = null;
                    if (!verified)
                    {
                        verificationError = !facesConfirmed && !fingerprintsConfirmed
                            ? "Templates were not found on the target device after transfer."
                            : !facesConfirmed
                                ? "Face template was not found on the target device after transfer."
                                : "Fingerprint template(s) were not found on the target device after transfer.";
                    }

                    onProgress(outcome with
                    {
                        Verified = verified,
                        Error = verificationError,
                    });
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Could not read back templates from target device {Target} ({Ip}:{Port}) for verification",
                    target.Name, target.IpAddress, target.Port);
            }
        }

        logger.LogInformation(
            "Transferred templates for {SuccessCount}/{TotalCount} employees ({VerifiedCount} verified on target) from device {Source} to {Target}",
            writtenOutcomes.Count, employees.Count, verifiedCount, source.Name, target.Name);
    }
}

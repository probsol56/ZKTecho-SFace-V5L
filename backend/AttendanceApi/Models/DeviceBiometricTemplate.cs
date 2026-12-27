using System.Text.Json.Serialization;

namespace AttendanceApi.Models;

// Stored as ints - never renumber.
[JsonConverter(typeof(JsonStringEnumConverter<BiometricTemplateKind>))]
public enum BiometricTemplateKind
{
    BioPhoto = 1,
    BioData = 2,
    Fingerprint = 3,
}

// Raw biometric template payload uploaded by an ADMS-connected terminal
// (e.g., SpeedFace-V5L Visible Light BIOPHOTO / BIODATA Type=9). Stored
// verbatim so it can be replayed to another terminal via DATA UPDATE without
// losing firmware-specific fields (MajorVer, MinorVer, Format, Size, etc.).
public class DeviceBiometricTemplate
{
    public int Id { get; set; }

    public int DeviceId { get; set; }
    public Device? Device { get; set; }

    public required string DeviceUserId { get; set; }
    public BiometricTemplateKind Kind { get; set; }

    // Unified biometric type code (9 = Visible Light Face, 8 = Palm, 1 = FP, 0 = N/A).
    public int BioType { get; set; }

    // Template slot index (No / Index / FID) so multiple templates per user don't collide.
    public int SlotIndex { get; set; }

    // Tab-separated Key=Value fields verbatim as received after the record prefix
    // (e.g. "PIN=2672\tNo=0\tIndex=0\tFileName=2672.jpg\tType=9\tSize=...\tContent=...").
    public required string RawPayload { get; set; }

    public DateTime UpdatedAt { get; set; }
}

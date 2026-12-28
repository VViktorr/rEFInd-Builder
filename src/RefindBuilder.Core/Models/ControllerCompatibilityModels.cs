namespace RefindBuilder.Core.Models;

public enum ControllerEvidenceLevel
{
    Unknown,
    WindowsDetection,
    UsbIdentity,
    VendorDocumentation,
    CommunityReport,
    HardwareTest,
    ManualSelection
}

public enum ControllerCompatibilityStatus
{
    Unknown,
    ConfirmedSupported,
    ConfirmedUnsupported
}

public sealed record ControllerCatalogEntry(
    string Name,
    string? VendorId,
    string? ProductId,
    string ConnectionType,
    ControllerCompatibilityStatus Status,
    ControllerEvidenceLevel Evidence,
    string EvidenceNote,
    string? EvidenceReference = null,
    string? TestedPlatform = null,
    string? TestedFirmware = null,
    DateTimeOffset? TestedAt = null)
{
    public bool HasCompleteHardwareTestEvidence =>
        Evidence == ControllerEvidenceLevel.HardwareTest &&
        !string.IsNullOrWhiteSpace(EvidenceReference) &&
        !string.IsNullOrWhiteSpace(TestedPlatform) &&
        !string.IsNullOrWhiteSpace(TestedFirmware) &&
        TestedAt.HasValue;
}

public sealed record ControllerCompatibilityMatch(
    ControllerCompatibilityStatus Status,
    ControllerEvidenceLevel Evidence,
    string? CatalogName,
    string Explanation)
{
    public bool IsConfirmed => Evidence == ControllerEvidenceLevel.HardwareTest &&
        Status is ControllerCompatibilityStatus.ConfirmedSupported or ControllerCompatibilityStatus.ConfirmedUnsupported;
}

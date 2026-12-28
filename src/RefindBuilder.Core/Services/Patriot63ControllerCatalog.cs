using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

/// <summary>
/// Device identities and protocol requirements documented by rEFInd XInput Pad — Patriot 6.3.
/// These are sourced implementation references, not proof that a controller works on the
/// current machine's firmware.
/// </summary>
public static class Patriot63ControllerCatalog
{
    public const string SourceCommit = "56b7c1710073f49036509554fd760d68bdc91393";
    public const string SourceUrl = "https://github.com/VViktorr/rEFInd-XInput-Pad/commit/56b7c1710073f49036509554fd760d68bdc91393";

    public static ControllerCompatibilityCatalog Create() => new(new[]
    {
        new ControllerCatalogEntry(
            "8BitDo Ultimate 2 receiver (XInput active)",
            "2DC8",
            "310B",
            "USB",
            ControllerCompatibilityStatus.Unknown,
            ControllerEvidenceLevel.CommunityReport,
            "Patriot 6.3 identifies PID 310B as the active XInput receiver. Its UEFI path additionally checks interface class FF, subclass 5D, protocol 01, an interrupt-IN endpoint and a 20-byte XInput report. Builder has not verified this protocol on the current firmware.",
            SourceUrl),
        new ControllerCatalogEntry(
            "8BitDo Ultimate 2 receiver (idle/docked)",
            "2DC8",
            "6013",
            "USB",
            ControllerCompatibilityStatus.Unknown,
            ControllerEvidenceLevel.CommunityReport,
            "Patriot 6.3 observes PID 6013 as the receiver's idle/docked identity; it waits for PID 310B before treating the XInput interface as active. This identity alone is not UEFI input support.",
            SourceUrl)
    });
}

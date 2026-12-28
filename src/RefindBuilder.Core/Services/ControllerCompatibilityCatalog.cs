using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

/// <summary>
/// Matches observed USB identifiers against an explicitly supplied catalog.
/// A VID/PID match identifies a device only; it never implies UEFI input support.
/// </summary>
public sealed class ControllerCompatibilityCatalog
{
    private readonly IReadOnlyList<ControllerCatalogEntry> _entries;

    public ControllerCompatibilityCatalog(IEnumerable<ControllerCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = entries.ToArray();

        foreach (var entry in _entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Name))
                throw new ArgumentException("Every catalog entry must have a name.", nameof(entries));

            if (!Enum.IsDefined(entry.Status))
                throw new ArgumentException("Every catalog entry must use a defined compatibility status.", nameof(entries));

            if (!Enum.IsDefined(entry.Evidence) || entry.Evidence == ControllerEvidenceLevel.ManualSelection)
                throw new ArgumentException(
                    "Catalog entries must use a defined evidence level; manual selection is not catalog evidence.",
                    nameof(entries));
        }
    }

    public ControllerCompatibilityMatch Match(string? vendorId, string? productId)
    {
        var vendor = NormalizeId(vendorId);
        var product = NormalizeId(productId);
        if (vendor is null || product is null)
            return Unknown("Brak kompletnego identyfikatora VID/PID; wykrycie w Windows nie identyfikuje kontrolera.");

        var matches = _entries.Where(entry =>
            NormalizeId(entry.VendorId) == vendor &&
            NormalizeId(entry.ProductId) == product).ToArray();

        if (matches.Length == 0)
            return Unknown($"Nie znaleziono VID_{vendor}&PID_{product} w lokalnym katalogu.");

        if (matches.Select(entry => entry.Status).Distinct().Count() > 1)
            return Unknown("Katalog zawiera sprzeczne wpisy dla tego VID/PID; wymagana jest weryfikacja.");

        // Evidence strength is deliberately explicit. Enum declaration order must
        // never decide which source wins, and manual selection is not catalog data.
        var strongest = matches
            .OrderByDescending(EvidencePriority)
            .First();

        var hardwareTested = strongest.HasCompleteHardwareTestEvidence;
        var status = hardwareTested
            ? strongest.Status
            : ControllerCompatibilityStatus.Unknown;
        var explanation = hardwareTested
            ? $"{strongest.EvidenceNote} Test: {strongest.TestedPlatform}; firmware: {strongest.TestedFirmware}; data: {strongest.TestedAt:yyyy-MM-dd}; źródło: {strongest.EvidenceReference}."
            : strongest.Evidence == ControllerEvidenceLevel.HardwareTest
                ? $"Wpis {strongest.Name} ma etykietę HardwareTest, ale brakuje pełnego kontekstu testu (źródło, platforma, firmware i data). Status pozostaje nieznany. {strongest.EvidenceNote}"
                : $"Rozpoznano {strongest.Name}, ale dowód ({strongest.Evidence}) nie potwierdza działania w UEFI. {strongest.EvidenceNote} Źródło: {strongest.EvidenceReference ?? "brak"}."; 

        return new ControllerCompatibilityMatch(status, strongest.Evidence, strongest.Name, explanation);
    }

    public static ControllerCompatibilityMatch ManualSelection(string controllerName)
    {
        if (string.IsNullOrWhiteSpace(controllerName))
            return Unknown("Nie wybrano kontrolera.");

        return new ControllerCompatibilityMatch(
            ControllerCompatibilityStatus.Unknown,
            ControllerEvidenceLevel.ManualSelection,
            controllerName.Trim(),
            $"Kontroler „{controllerName.Trim()}” wskazano ręcznie. Wybór nie jest dowodem działania w środowisku UEFI.");
    }

    private static int EvidencePriority(ControllerCatalogEntry entry)
    {
        // A HardwareTest label without its traceable test context is not
        // stronger than a real community/vendor source and must not mask it.
        if (entry.Evidence == ControllerEvidenceLevel.HardwareTest && !entry.HasCompleteHardwareTestEvidence)
            return 0;

        return entry.Evidence switch
        {
            ControllerEvidenceLevel.Unknown => 0,
            ControllerEvidenceLevel.WindowsDetection => 10,
            ControllerEvidenceLevel.UsbIdentity => 20,
            ControllerEvidenceLevel.VendorDocumentation => 30,
            ControllerEvidenceLevel.CommunityReport => 40,
            ControllerEvidenceLevel.HardwareTest => 50,
            _ => -1
        };
    }

    private static ControllerCompatibilityMatch Unknown(string explanation) =>
        new(ControllerCompatibilityStatus.Unknown, ControllerEvidenceLevel.Unknown, null, explanation);

    private static string? NormalizeId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[2..];
        return normalized.Length == 4 && normalized.All(Uri.IsHexDigit)
            ? normalized.ToUpperInvariant()
            : null;
    }
}

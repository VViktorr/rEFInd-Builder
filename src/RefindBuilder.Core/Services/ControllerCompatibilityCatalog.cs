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

        if (_entries.Any(entry => string.IsNullOrWhiteSpace(entry.Name)))
            throw new ArgumentException("Every catalog entry must have a name.", nameof(entries));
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

        var strongest = matches.OrderByDescending(entry => entry.Evidence).First();
        var hardwareTested = strongest.Evidence == ControllerEvidenceLevel.HardwareTest;
        var status = hardwareTested && strongest.Evidence is ControllerEvidenceLevel.HardwareTest ? strongest.Status : ControllerCompatibilityStatus.Unknown;
        var explanation = hardwareTested
            ? strongest.EvidenceNote
            : $"Rozpoznano {strongest.Name}, ale dowód ({strongest.Evidence}) nie potwierdza działania w UEFI. {strongest.EvidenceNote}";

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

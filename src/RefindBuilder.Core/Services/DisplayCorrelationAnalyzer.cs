using System.Globalization;
using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public sealed record DisplayCorrelationItem(
    string UefiIdentity,
    string WindowsMatch,
    string? WindowsConnectionType,
    int? EdidWidth,
    int? EdidHeight,
    int? UefiPathId,
    bool GopHandleMatched,
    bool GopAdvertisesUhd,
    string Evidence);

public sealed record DisplayCorrelationResult(
    int WindowsDisplayCount,
    int UefiEdidCount,
    int GopHandleCount,
    bool HasSeparateGopBuffer,
    bool MirrorBlitObserved,
    bool HasDisplayPort,
    bool HasHdmi,
    bool HasUhdMode,
    bool? TelevisionUhdRecommendation,
    bool CanRecommendAutoSwitch,
    int MatchedWindowsDisplayCount,
    IReadOnlyList<DisplayCorrelationItem> Matches,
    IReadOnlyList<string> Recommendations);

/// <summary>
/// Correlates Windows EDID inventory with Patriot's independent GOP/EDID observations.
/// A match is identity evidence only; it does not claim that a physical output is usable.
/// </summary>
public sealed class DisplayCorrelationAnalyzer
{
    public DisplayCorrelationResult Analyze(HardwareSnapshot? windows, UefiDiagnosticReport uefi)
    {
        ArgumentNullException.ThrowIfNull(uefi);

        var windowsDisplays = windows?.Displays.Where(item => item.IsActive != false).ToArray() ?? Array.Empty<DisplayInfo>();
        var observations = uefi.DisplayObservations;
        var edidEvents = observations
            .Where(item => item.Event.StartsWith("EDID vendor/product/bytes", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var gopEvents = observations
            .Where(item => item.Event.StartsWith("GOP handle/primary/separate", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var separate = gopEvents.Any(item => item.Value3 != 0);
        var mirrorBlit = observations.Any(item =>
            item.Event.StartsWith("GOP second BLT OK", StringComparison.OrdinalIgnoreCase));
        var mirrorFailed = observations.Any(item =>
            item.Event.StartsWith("GOP mirror failed", StringComparison.OrdinalIgnoreCase));

        var matches = new List<DisplayCorrelationItem>();
        for (var index = 0; index < observations.Count; index++)
        {
            var edid = observations[index];
            if (!edid.Event.StartsWith("EDID vendor/product/bytes", StringComparison.OrdinalIgnoreCase))
                continue;

            var nextEdidIndex = observations
                .Select((item, itemIndex) => (item, itemIndex))
                .Where(pair => pair.itemIndex > index &&
                    pair.item.Event.StartsWith("EDID vendor/product/bytes", StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.itemIndex)
                .DefaultIfEmpty(observations.Count)
                .First();
            var detailedTiming = observations
                .Skip(index + 1)
                .Take(nextEdidIndex - index - 1)
                .Where(item => item.Event.StartsWith("EDID DTD width/height", StringComparison.OrdinalIgnoreCase) &&
                    (edid.PathId is null || item.PathId is null || item.PathId == edid.PathId))
                .OrderByDescending(item => (long)item.Value1 * item.Value2)
                .FirstOrDefault();
            var gopHandleMatched = edid.PathId is int edidPath &&
                observations.Any(item =>
                    item.PathId == edidPath &&
                    item.Event.StartsWith("GOP handle/primary/separate", StringComparison.OrdinalIgnoreCase));
            var gopAdvertisesUhd = edid.PathId is int pathId &&
                observations.Any(item =>
                    item.PathId == pathId &&
                    item.Event.StartsWith("GOP index/mask FHD UW UHD/format", StringComparison.OrdinalIgnoreCase) &&
                    (item.Value2 & 4) != 0);

            var manufacturer = DecodeManufacturer(edid.Value1);
            var productCode = edid.Value2.ToString("X4", CultureInfo.InvariantCulture);
            var identity = $"{manufacturer}:{productCode}";
            var match = windowsDisplays.FirstOrDefault(display =>
                string.Equals(display.Manufacturer, manufacturer, StringComparison.OrdinalIgnoreCase) &&
                TryParseProductCode(display.ProductCode, out var windowsProduct) &&
                windowsProduct == edid.Value2);

            matches.Add(new DisplayCorrelationItem(
                identity,
                match is null
                    ? "Brak dokładnego odpowiednika w Windows"
                    : $"{match.Name} ({match.ConnectionType ?? "połączenie nieznane"})",
                match?.ConnectionType,
                detailedTiming is null ? null : detailedTiming.Value1,
                detailedTiming is null ? null : detailedTiming.Value2,
                edid.PathId,
                gopHandleMatched,
                gopAdvertisesUhd,
                match is null
                    ? "EDID z UEFI może pochodzić z TV, amplitunera, przejściówki, KVM lub urządzenia niedostępnego w bieżącej sesji Windows."
                    : $"Dopasowano po identyfikatorze producenta i produktu; Windows DeviceId: {match.DeviceId ?? "brak"}."));
        }

        var hasDisplayPort = windowsDisplays.Any(item =>
            string.Equals(item.ConnectionType, "DisplayPort", StringComparison.OrdinalIgnoreCase));
        var hasHdmi = windowsDisplays.Any(item =>
            string.Equals(item.ConnectionType, "HDMI", StringComparison.OrdinalIgnoreCase));
        var hasUhdMode = observations.Any(item =>
            item.Event.StartsWith("GOP index/mask FHD UW UHD/format", StringComparison.OrdinalIgnoreCase) &&
            (item.Value2 & 4) != 0) ||
            observations.Any(item =>
                item.Event.StartsWith("EDID DTD width/height", StringComparison.OrdinalIgnoreCase) &&
                item.Value1 >= 3840 && item.Value2 >= 2160);
        var matchedCount = matches.Count(item =>
            !item.WindowsMatch.StartsWith("Brak dokładnego", StringComparison.OrdinalIgnoreCase));
        var matchedDisplayPort = matches.Where(item => string.Equals(item.WindowsConnectionType, "DisplayPort", StringComparison.OrdinalIgnoreCase)).ToArray();
        var matchedHdmi = matches.Where(item => string.Equals(item.WindowsConnectionType, "HDMI", StringComparison.OrdinalIgnoreCase)).ToArray();
        var patriotMonitorMatched = matchedDisplayPort.Any(item => item.UefiIdentity == "GSM:7715" && item.GopHandleMatched);
        var patriotTelevisionMatched = matchedHdmi.Any(item => item.UefiIdentity == "GSM:C0A0" && item.GopHandleMatched);
        var canRecommendAutoSwitch = patriotMonitorMatched && patriotTelevisionMatched;
        var patriotTelevisionEdid = matchedHdmi.FirstOrDefault(item =>
                item.UefiIdentity == "GSM:C0A0" && item.GopHandleMatched &&
                item.EdidWidth.HasValue && item.EdidHeight.HasValue)
            ?? matchedHdmi.FirstOrDefault(item =>
                item.UefiIdentity == "GSM:C0A0" && item.EdidWidth.HasValue && item.EdidHeight.HasValue)
            ?? matchedHdmi.FirstOrDefault(item => item.UefiIdentity == "GSM:C0A0");
        var televisionHasUhdTiming =
            patriotTelevisionEdid?.EdidWidth is int televisionWidth && televisionWidth >= 3840 &&
            patriotTelevisionEdid.EdidHeight is int televisionHeight && televisionHeight >= 2160;
        var televisionHasDetailedTiming =
            patriotTelevisionEdid?.EdidWidth is not null && patriotTelevisionEdid.EdidHeight is not null;
        bool? televisionUhdRecommendation = patriotTelevisionEdid?.UefiPathId is not null && televisionHasDetailedTiming
            ? televisionHasUhdTiming && patriotTelevisionEdid.GopAdvertisesUhd
            : null;

        var recommendations = new List<string>();
        if (windowsDisplays.Length > 1 && edidEvents.Length == 0)
            recommendations.Add("Windows widzi kilka ekranów, ale log UEFI nie zawiera EDID. Uruchom test Patriot F10, a następnie osobne testy DP/HDMI.");
        else if (windowsDisplays.Length > edidEvents.Length)
            recommendations.Add("Windows wykrył więcej ekranów niż UEFI odczytało przez EDID. Sprawdź każdy ekran osobno; połączenie przez amplituner lub KVM może zmieniać widoczność EDID.");
        else if (edidEvents.Length > windowsDisplays.Length)
            recommendations.Add("UEFI widzi więcej identyfikatorów EDID niż Windows. Sprawdź, czy to TV/amplituner, monitor w trybie standby lub dodatkowy tor obrazu.");

        if (gopEvents.Length > 1 && separate)
            recommendations.Add("UEFI udostępnia co najmniej dwa odrębne bufory GOP. Można bezpiecznie zaplanować osobny test klonowania; sukces wymaga potwierdzenia obrazu na obu ekranach.");
        else if (gopEvents.Length > 1)
            recommendations.Add("UEFI zgłasza wiele uchwytów GOP, ale nie potwierdza odrębnych buforów. Nie ustawiaj automatycznie klonowania.");
        else if (windowsDisplays.Length > 1)
            recommendations.Add("Sama obecność kilku ekranów w Windows nie potwierdza wielu wyjść GOP. Nie włączaj klonowania bez testu UEFI.");

        if (canRecommendAutoSwitch)
            recommendations.Add("Windows i UEFI potwierdzają co najmniej dwa dopasowane ekrany na DP i HDMI. Można wstępnie ustawić start na DP i automatyczne przełączanie TV po aktywności odbiornika; sprawdź oba wyjścia testem pasów.");
        else if (matchedDisplayPort.Length > 0 && matchedHdmi.Length > 0)
            recommendations.Add("Windows i UEFI widzą monitory DP oraz HDMI, ale identyfikatory nie odpowiadają parze GSM:7715 (DP) + GSM:C0A0 (HDMI), dla której Patriot 6.3 ma routing. Nie włączaj automatycznego przełączania Patriot dla innej pary bez portu i testu.");
        if (hasUhdMode)
            recommendations.Add("GOP/EDID zgłasza tryb 3840×2160. Można włączyć preferencję TV 4K, ale należy potwierdzić obraz testem HDMI 4K.");
        if (mirrorFailed)
            recommendations.Add("Log zawiera błąd kopiowania obrazu GOP. Wyłącz automatyczne klonowanie dla tego zestawu i używaj testowanego wyjścia pojedynczego.");
        else if (mirrorBlit)
            recommendations.Add("UEFI wykonało co najmniej jedną operację kopiowania obrazu do drugiego GOP. Potwierdź wizualnie, czy obraz był widoczny jednocześnie na monitorze i TV.");

        if (edidEvents.Length == 0 && gopEvents.Length == 0)
            recommendations.Add("Brak danych GOP/EDID w logu. Włącz raport F10 w Patriot 6.3 i ponownie wyeksportuj archiwum.");

        return new DisplayCorrelationResult(
            windowsDisplays.Length,
            edidEvents.Length,
            gopEvents.Length,
            separate,
            mirrorBlit && !mirrorFailed,
            hasDisplayPort,
            hasHdmi,
            hasUhdMode,
            televisionUhdRecommendation,
            canRecommendAutoSwitch,
            matchedCount,
            matches,
            recommendations);
    }

    private static string DecodeManufacturer(int raw)
    {
        var first = (char)(((raw >> 10) & 0x1F) + 64);
        var second = (char)(((raw >> 5) & 0x1F) + 64);
        var third = (char)((raw & 0x1F) + 64);
        return new string([first, second, third]);
    }

    private static bool TryParseProductCode(string? value, out int productCode)
    {
        productCode = 0;
        return !string.IsNullOrWhiteSpace(value) &&
               int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out productCode);
    }
}

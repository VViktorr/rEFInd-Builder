using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace RefindBuilder.Core.Services;

public sealed record UefiDiagnosticFinding(string Severity, string Title, string Detail, string Recommendation);

public sealed record UefiControllerModeResult(int Mode, int Reads, int ValidPackets, int Timeouts, int Errors, int UnknownPackets, int IdleReads, int DroppedSamples, bool Async, bool? AsyncStarted);

public sealed record UefiDisplayObservation(string Event, int Value1, int Value2, int Value3, int? PathId = null);

public sealed record UefiDiagnosticReport(
    string SourceFile,
    string FirmwareLog,
    string GraphicsLog,
    int TraceEvents,
    int? InitializationStatus,
    int? InitializationUsbStatus,
    int? ReadCount,
    int? ValidPacketCount,
    int? TimeoutCount,
    int? ErrorCount,
    int? UnknownPacketCount,
    int? DroppedPacketCount,
    bool? AsyncStarted,
    string? ActiveMode,
    string? RecommendedControllerMode,
    IReadOnlyList<UefiControllerModeResult> ModeResults,
    IReadOnlyList<UefiDisplayObservation> DisplayObservations,
    IReadOnlyList<UefiDiagnosticFinding> Findings,
    IReadOnlyList<string> Evidence)
{
    public bool HasControllerEvidence => TraceEvents > 0;
    public string Summary => Findings.Count == 0
        ? "Logi odczytane. Brak automatycznie wykrytych anomalii; sprawdź ręcznie próbę wejścia."
        : $"{Findings.Count} obserwacji diagnostycznych; {Findings.Count(f => f.Severity == "BŁĄD")} błędów i {Findings.Count(f => f.Severity == "OSTRZEŻENIE")} ostrzeżeń.";
}

/// <summary>
/// Reads Patriot 6.3 diagnostic archives without extracting files to disk.
/// It interprets recorded firmware observations; it never installs or changes drivers.
/// </summary>
public sealed class UefiDiagnosticReportParser
{
    private static readonly Regex TracePattern = new(
        @"^\d{4}-\d{2}-\d{2}\s+\d{2}:\d{2}:\d{2}\s+#\d+\s+(?<event>.+?)\s+(?<a>[0-9a-fA-F]+)\s+(?<b>[0-9a-fA-F]+)\s+(?<c>[0-9a-fA-F]+)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex GopPathPattern = new(
        @"^GOP path=(?<path>\d+) primary=(?<primary>\d+) separate=(?<separate>\d+) current=(?<width>\d+)x(?<height>\d+) modes=(?<modes>\d+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex GopModePattern = new(
        @"^mode (?<mode>\d+) (?<width>\d+)x(?<height>\d+) stride=(?<stride>\d+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EdidPattern = new(
        @"^EDID path=(?<path>\d+) kind=(?<kind>\d+) vendor=(?<vendor>[0-9a-fA-F]+) product=(?<product>[0-9a-fA-F]+) blocks=(?<blocks>\d+) digital=(?<digital>\d+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex DtdPattern = new(
        @"^DTD (?<width>\d+)x(?<height>\d+) clock10kHz=(?<clock>\d+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public UefiDiagnosticReport ParseArchive(string archivePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        using var archive = ZipFile.OpenRead(archivePath);
        var entries = archive.Entries
            .Where(entry => !string.IsNullOrEmpty(entry.Name))
            .ToArray();

        var firmware = ReadEntry(entries, "patriot63.log");
        var graphics = ReadEntry(entries, "gop63.log");
        if (firmware is null && graphics is null)
            throw new InvalidDataException("Archiwum nie zawiera patriot63.log ani gop63.log z diagnostyką Patriot 6.3.");

        return ParseText(Path.GetFileName(archivePath), firmware ?? string.Empty, graphics ?? string.Empty);
    }

    public UefiDiagnosticReport ParseText(string sourceFile, string firmwareLog, string graphicsLog = "")
    {
        ArgumentNullException.ThrowIfNull(firmwareLog);
        ArgumentNullException.ThrowIfNull(graphicsLog);

        var allFirmwareEvents = ParseTraceEvents(firmwareLog);
        var events = allFirmwareEvents.Where(item => IsControllerTrace(item.Name)).ToArray();

        var findings = new List<UefiDiagnosticFinding>();
        var evidence = new List<string>();
        var modeResults = ParseModeResults(events);
        var displayTraceEvents = allFirmwareEvents
            .Concat(ParseTraceEvents(graphicsLog))
            .Where(item => item.Name.StartsWith("GOP index/current/max", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("GOP width/height/stride", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("GOP index/mask FHD UW UHD/format", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("GOP handle/primary/separate", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("GOP profile/count/mirror", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("EDID vendor/product/bytes", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("EDID DTD width/height", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("GOP second BLT OK", StringComparison.OrdinalIgnoreCase) ||
                           item.Name.StartsWith("GOP mirror failed", StringComparison.OrdinalIgnoreCase))
            .Select(item => new UefiDisplayObservation(item.Name, ToInt(item.A), ToInt(item.B), ToInt(item.C)));
        var displayObservations = displayTraceEvents
            .Concat(ParseGraphicsInventory(graphicsLog))
            .ToArray();
        var recommendedMode = modeResults
            .Where(item => item.ValidPackets > 0 && item.Reads > 0)
            .OrderByDescending(item => (double)item.ValidPackets / item.Reads)
            .ThenByDescending(item => item.ValidPackets)
            .ThenBy(item => item.Errors + item.Timeouts + item.DroppedSamples + item.UnknownPackets)
            .ThenBy(item => item.Async)
            .Select(item => $"F{item.Mode}")
            .FirstOrDefault();
        var init = events.LastOrDefault(item => item.Name.StartsWith("xpad ", StringComparison.OrdinalIgnoreCase));
        var mode = events.LastOrDefault(item => item.Name == "mode/reads/valid");
        var counters = events.LastOrDefault(item => item.Name == "timeouts/errors/changes");
        var losses = events.LastOrDefault(item => item.Name == "unknown/idle/dropped");
        var asyncStart = events.LastOrDefault(item => item.Name.StartsWith("async start", StringComparison.OrdinalIgnoreCase));
        var autoNoInput = events.Any(item => item.Name.Contains("AUTO finished no key", StringComparison.OrdinalIgnoreCase));
        var validPacket = events.Any(item => item.Name.StartsWith("XInput length/endpoint/mode", StringComparison.OrdinalIgnoreCase));
        var malformed = events.Any(item => item.Name.StartsWith("unknown length/first4", StringComparison.OrdinalIgnoreCase));
        var readError = events.Any(item => item.Name.StartsWith("read error", StringComparison.OrdinalIgnoreCase));
        var disconnect = events.Any(item => item.Name.Equals("disconnect", StringComparison.OrdinalIgnoreCase));

        if (init is not null)
        {
            evidence.Add(init.Raw);
            if (init.Name.StartsWith("xpad FAIL", StringComparison.OrdinalIgnoreCase) || init.A != 0 || init.B != 0)
                findings.Add(new("BŁĄD", "Inicjalizacja odbiornika XInput nie powiodła się",
                    $"EFI status=0x{init.A:X}, USB result=0x{init.B:X}, żądany rozmiar={init.C} B.",
                    "Sprawdź, czy odbiornik jest w trybie XInput i czy firmware udostępnia wymagany interfejs USB. Nie dobieraj sterownika po samym VID/PID."));
        }
        else if (events.Length > 0)
        {
            findings.Add(new("OSTRZEŻENIE", "Brak śladu inicjalizacji xpad",
                "Log zawiera zdarzenia, ale nie zawiera wpisu inicjalizacji kontrolera.",
                "Powtórz test pada z odbiornikiem podłączonym bezpośrednio do portu USB komputera."));
        }

        if (asyncStart is not null)
        {
            evidence.Add(asyncStart.Raw);
            var success = asyncStart.A == 0;
            if (!success)
                findings.Add(new("OSTRZEŻENIE", "Tryb odczytu asynchronicznego niedostępny",
                    $"Start async zwrócił EFI status=0x{asyncStart.A:X}; endpoint=0x{asyncStart.B:X}, interwał={asyncStart.C} ms.",
                    "Przetestuj tryby synchroniczne F1–F4. Nie wymuszaj async, jeśli kontroler lub firmware go nie obsługuje."));
        }

        if (mode is not null)
        {
            evidence.Add(mode.Raw);
            if (mode.C > 0)
                findings.Add(new("INFO", "Odebrano poprawne pakiety XInput",
                    $"Tryb={mode.A}, odczyty={mode.B}, poprawne pakiety={mode.C}.",
                    "To pozytywny dowód komunikacji w tej konkretnej sesji UEFI."));
            else if (mode.B > 0)
                findings.Add(new("BŁĄD", "Brak poprawnych pakietów XInput",
                    $"Wykonano {mode.B} odczytów, ale nie rozpoznano poprawnego pakietu.",
                    "Sprawdź interfejs USB, endpoint interrupt-IN i format raportu. Porównaj tryby odczytu, zamiast instalować losowy sterownik DXE."));
        }

        if (counters is not null)
        {
            evidence.Add(counters.Raw);
            if (counters.B > 0)
                findings.Add(new("OSTRZEŻENIE", "Błędy odczytu USB",
                    $"Timeouty={counters.A}, błędy={counters.B}, zmiany wejścia={counters.C}.",
                    "Jeżeli błędy powtarzają się, spróbuj innego portu USB i porównaj tryby synchroniczne oraz asynchroniczne."));
        }

        if (losses is not null)
        {
            evidence.Add(losses.Raw);
            if (losses.C > 0)
                findings.Add(new("OSTRZEŻENIE", "Utracone próbki wejścia",
                    $"Nieznane pakiety={losses.A}, puste odczyty={losses.B}, utracone próbki kolejki={losses.C}.",
                    "Sprawdź stabilność asynchronicznego odczytu i obciążenie firmware. Jeśli utraty występują tylko w async, użyj trybu synchronicznego."));
        }

        if (malformed)
            findings.Add(new("BŁĄD", "Nieprawidłowy format raportu kontrolera",
                "Firmware odebrał dane, ale długość lub nagłówek raportu nie odpowiada oczekiwanemu formatowi XInput.",
                "Nie przypisuj urządzeniu sterownika XInput na podstawie samego VID/PID. Potrzebny jest właściwy parser raportu lub profil protokołu."));
        if (readError)
            findings.Add(new("BŁĄD", "Błąd odczytu endpointu USB",
                "W logu wystąpiło zdarzenie read error.",
                "Zachowaj log i sprawdź kod EFI oraz wynik USB; porównaj zachowanie na innym porcie i w trybach F1–F6."));
        if (disconnect)
            findings.Add(new("OSTRZEŻENIE", "Odbiornik rozłączył się podczas testu",
                "rEFInd wykrył utratę uchwytu lub zmianę interfejsu USB.",
                "Sprawdź połączenie, hub i zasilanie portu. Powtórz próbę po ponownym podłączeniu odbiornika."));
        if (autoNoInput)
            findings.Add(new("OSTRZEŻENIE", "Automatyczny test nie wykrył naciśnięcia",
                "Sekwencja AUTO zakończyła sześć trybów bez rozpoznanego przycisku.",
                "Wykonaj ręczny test pada: naciśnij A, krzyżak i porusz lewym analogiem. Pozostaw klawiaturę jako drogę powrotu."));
        if (validPacket)
            findings.Add(new("INFO", "Rozpoznano format raportu XInput",
                "Log potwierdza odebranie pakietu o oczekiwanym rozmiarze i endpointzie.",
                "Sprawdź jeszcze mapowanie przycisków i osi w ekranie testu pada. Sam poprawny pakiet nie potwierdza wszystkich funkcji."));
        if (recommendedMode is not null)
        {
            var selected = modeResults.First(item => $"F{item.Mode}" == recommendedMode);
            findings.Add(new("INFO", $"Najlepszy przetestowany tryb odczytu: {recommendedMode}",
                $"Poprawne pakiety={selected.ValidPackets}, błędy={selected.Errors}, utracone próbki={selected.DroppedSamples}, tryb={(selected.Async ? "asynchroniczny" : "synchroniczny")}.",
                "Ustaw ten tryb jako pierwszy profil testowy, a następnie potwierdź przyciski i analog ręcznie. To rekomendacja dla tej sesji UEFI, nie uniwersalny sterownik."));
        }
        if (graphicsLog.Contains("SUMMARY", StringComparison.OrdinalIgnoreCase))
        {
            var summary = graphicsLog.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(line => line.Contains("SUMMARY", StringComparison.OrdinalIgnoreCase));
            if (summary is not null) evidence.Add(summary.Trim());
        }
        var edidCount = displayObservations.Count(item => item.Event.StartsWith("EDID vendor/product/bytes", StringComparison.OrdinalIgnoreCase));
        if (edidCount > 0)
            findings.Add(new("INFO", "UEFI odczytał identyfikatory EDID",
                $"Zebrano {edidCount} rekordów EDID z firmware.",
                "Porównaj identyfikatory EDID z listą monitorów wykrytą w Windows. Różnice mogą wskazywać na amplituner, przejściówkę, KVM lub ograniczenie GOP."));
        if (displayObservations.Any(item => item.Event.StartsWith("GOP handle/primary/separate", StringComparison.OrdinalIgnoreCase)))
            findings.Add(new("INFO", "UEFI udostępnia wiele uchwytów GOP",
                "Raport zawiera uchwyty GOP i informację, czy są odrębnymi buforami obrazu. Nie oznacza to automatycznie, że firmware potrafi klonować obraz.",
                "Wykonaj osobne testy DP i HDMI oraz próbę klonowania. Zapisz odpowiedź, czy wzorzec był widoczny na każdym ekranie."));

        if (events.Length == 0 && !string.IsNullOrWhiteSpace(graphicsLog))
            findings.Add(new("INFO", "Dostępny jest raport grafiki UEFI",
                "Archiwum zawiera raport GOP/EDID/ACPI, ale nie zawiera zdarzeń testu kontrolera.",
                "Uruchom w rEFInd Patriot 6.3 test pada i eksportuj log ponownie, aby diagnozować kontroler."));
        else if (events.Length == 0)
            findings.Add(new("OSTRZEŻENIE", "Brak danych z testu kontrolera",
                "Archiwum nie zawiera rozpoznawalnych zdarzeń Patriot 6.3. Nie można ocenić sterownika ani protokołu.",
                "W rEFInd otwórz F9 → Testy i diagnostyka → Test pada i lewego analogu. Włącz log pada (L), zapisz ustawienia (S), wykonaj próbę, a w Windows wyeksportuj logi opcją 8."));

        return new UefiDiagnosticReport(
            sourceFile,
            firmwareLog,
            graphicsLog,
            events.Length,
            init is null ? null : ToInt(init.A),
            init is null ? null : ToInt(init.B),
            mode is null ? null : ToInt(mode.B),
            mode is null ? null : ToInt(mode.C),
            counters is null ? null : ToInt(counters.A),
            counters is null ? null : ToInt(counters.B),
            losses is null ? null : ToInt(losses.A),
            losses is null ? null : ToInt(losses.C),
            asyncStart is null ? null : asyncStart.A == 0,
            mode is null ? null : $"F{mode.A}",
            recommendedMode,
            modeResults,
            displayObservations,
            findings,
            evidence);
    }

    private static bool IsControllerTrace(string name) =>
        name.StartsWith("xpad ", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("mode/", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("timeouts/errors/changes", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("unknown/idle/dropped", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("async start", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("XInput length/endpoint/mode", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("unknown length/first4", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("read error", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("disconnect", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("AUTO finished no key", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<TraceEvent> ParseTraceEvents(string text)
    {
        return text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => (Line: line, Match: TracePattern.Match(line)))
            .Where(item => item.Match.Success)
            .Select(item => new TraceEvent(
                item.Match.Groups["event"].Value.Trim(),
                ParseHex(item.Match.Groups["a"].Value),
                ParseHex(item.Match.Groups["b"].Value),
                ParseHex(item.Match.Groups["c"].Value),
                item.Line))
            .ToArray();
    }

    /// <summary>
    /// Patriot 6.3 gop63.log is a human-readable inventory, not the timestamped
    /// trace54 format used by patriot63.log. Parse its native GOP/EDID records too.
    /// </summary>
    private static IReadOnlyList<UefiDisplayObservation> ParseGraphicsInventory(string graphicsLog)
    {
        var observations = new List<UefiDisplayObservation>();
        var currentGopPath = 0;
        int? currentEdidPath = null;

        foreach (var line in graphicsLog.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var gop = GopPathPattern.Match(line.Trim());
            if (gop.Success)
            {
                currentGopPath = ParseDecimal(gop.Groups["path"].Value);
                observations.Add(new("GOP handle/primary/separate",
                    currentGopPath,
                    ParseDecimal(gop.Groups["primary"].Value),
                    ParseDecimal(gop.Groups["separate"].Value),
                    currentGopPath));
                observations.Add(new("GOP width/height/stride",
                    ParseDecimal(gop.Groups["width"].Value),
                    ParseDecimal(gop.Groups["height"].Value),
                    ParseDecimal(gop.Groups["modes"].Value),
                    currentGopPath));
                continue;
            }

            var mode = GopModePattern.Match(line.Trim());
            if (mode.Success)
            {
                var width = ParseDecimal(mode.Groups["width"].Value);
                var height = ParseDecimal(mode.Groups["height"].Value);
                var flags = width == 1920 && height == 1080 ? 1 :
                    width == 2560 && height == 1080 ? 2 :
                    width == 3840 && height == 2160 ? 4 : 0;
                observations.Add(new("GOP index/mask FHD UW UHD/format",
                    currentGopPath,
                    flags,
                    ParseDecimal(mode.Groups["stride"].Value),
                    currentGopPath));
                continue;
            }

            var edid = EdidPattern.Match(line.Trim());
            if (edid.Success)
            {
                currentEdidPath = ParseDecimal(edid.Groups["path"].Value);
                observations.Add(new("EDID vendor/product/bytes",
                    ToInt(ParseHex(edid.Groups["vendor"].Value)),
                    ToInt(ParseHex(edid.Groups["product"].Value)),
                    ParseDecimal(edid.Groups["blocks"].Value),
                    currentEdidPath));
                continue;
            }

            var dtd = DtdPattern.Match(line.Trim());
            if (dtd.Success)
            {
                observations.Add(new("EDID DTD width/height",
                    ParseDecimal(dtd.Groups["width"].Value),
                    ParseDecimal(dtd.Groups["height"].Value),
                    ParseDecimal(dtd.Groups["clock"].Value),
                    currentEdidPath));
            }
        }

        return observations;
    }

    private static int ParseDecimal(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;

    private static IReadOnlyList<UefiControllerModeResult> ParseModeResults(IReadOnlyList<TraceEvent> events)
    {
        var results = new List<UefiControllerModeResult>();
        for (var start = 0; start < events.Count; start++)
        {
            if (events[start].Name != "mode/auto/wait-ms")
                continue;

            var end = start + 1;
            while (end < events.Count && events[end].Name != "mode/auto/wait-ms")
                end++;

            var session = events.Skip(start + 1).Take(end - start - 1).ToArray();
            var stats = session.LastOrDefault(item => item.Name == "mode/reads/valid");
            if (stats is null)
                continue;

            var counters = session.LastOrDefault(item => item.Name == "timeouts/errors/changes");
            var losses = session.LastOrDefault(item => item.Name == "unknown/idle/dropped");
            var asyncStart = session.LastOrDefault(item => item.Name.StartsWith("async start", StringComparison.OrdinalIgnoreCase));
            results.Add(new UefiControllerModeResult(
                ToInt(events[start].A),
                ToInt(stats.B),
                ToInt(stats.C),
                counters is null ? 0 : ToInt(counters.A),
                counters is null ? 0 : ToInt(counters.B),
                losses is null ? 0 : ToInt(losses.A),
                losses is null ? 0 : ToInt(losses.B),
                losses is null ? 0 : ToInt(losses.C),
                events[start].A >= 5,
                asyncStart is null ? null : asyncStart.A == 0));
        }

        return results;
    }

    private static string? ReadEntry(IEnumerable<ZipArchiveEntry> entries, string fileName)
    {
        var entry = entries.FirstOrDefault(item =>
            string.Equals(item.Name, fileName, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return null;
        if (entry.Length > 2 * 1024 * 1024)
            throw new InvalidDataException($"Plik {fileName} przekracza limit 2 MiB.");
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, true);
        return reader.ReadToEnd();
    }

    private static int ToInt(ulong value) => value > int.MaxValue ? int.MaxValue : (int)value;

    private static ulong ParseHex(string value) =>
        ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;

    private sealed record TraceEvent(string Name, ulong A, ulong B, ulong C, string Raw);
}

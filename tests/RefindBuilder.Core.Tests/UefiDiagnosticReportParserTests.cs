using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class UefiDiagnosticReportParserTests
{
    private readonly UefiDiagnosticReportParser _parser = new();

    [Fact]
    public void ParsesSuccessfulPatriotSessionAndReportsValidXInputEvidence()
    {
        const string log = """
            2026-12-28 12:00:00 #1 xpad OK EFI/USB/requested 0 0 14
            2026-12-28 12:00:01 #2 mode/auto/wait-ms 6 1 0
            2026-12-28 12:00:02 #3 XInput length/endpoint/mode 14 84 6
            2026-12-28 12:00:03 #4 mode/reads/valid 6 50 20
            2026-12-28 12:00:04 #5 timeouts/errors/changes 2 0 8
            2026-12-28 12:00:05 #6 unknown/idle/dropped 0 10 0
            """;

        var report = _parser.ParseText("patriot63.log", log);

        Assert.Equal(6, report.TraceEvents);
        Assert.Equal(0, report.InitializationStatus);
        Assert.Equal(80, report.ReadCount);
        Assert.Equal(32, report.ValidPacketCount);
        Assert.Equal("F6", report.RecommendedControllerMode);
        Assert.Single(report.ModeResults);
        Assert.True(report.ModeResults[0].Async);
        Assert.Contains(report.Findings, finding => finding.Title == "Odebrano poprawne pakiety XInput");
        Assert.Contains(report.Findings, finding => finding.Title == "Rozpoznano format raportu XInput");
        Assert.DoesNotContain(report.Findings, finding => finding.Severity == "BŁĄD");
    }

    [Fact]
    public void DiagnosesFailedInitializationAndAsyncFallback()
    {
        const string log = """
            2026-12-28 12:00:00 #1 xpad FAIL EFI/USB/requested 8000000000000003 1 14
            2026-12-28 12:00:01 #2 async start EFI/ep/interval 8000000000000003 84 4
            2026-12-28 12:00:02 #3 mode/reads/valid 5 10 0
            """;

        var report = _parser.ParseText("patriot63.log", log);

        Assert.Contains(report.Findings, finding => finding.Title == "Inicjalizacja odbiornika XInput nie powiodła się");
        Assert.Contains(report.Findings, finding => finding.Title == "Tryb odczytu asynchronicznego niedostępny");
        Assert.Contains(report.Findings, finding => finding.Title == "Brak poprawnych pakietów XInput");
        Assert.Equal(false, report.AsyncStarted);
    }

    [Fact]
    public void DetectsMalformedPacketsDroppedSamplesAndAutomaticNoInput()
    {
        const string log = """
            2026-12-28 12:00:00 #1 unknown length/first4 3 14000000 0
            2026-12-28 12:00:01 #2 unknown/idle/dropped 1 50 7
            2026-12-28 12:00:02 #3 AUTO finished no key 0 0 0
            """;

        var report = _parser.ParseText("patriot63.log", log);

        Assert.Contains(report.Findings, finding => finding.Title == "Nieprawidłowy format raportu kontrolera");
        Assert.Contains(report.Findings, finding => finding.Title == "Utracone próbki wejścia");
        Assert.Contains(report.Findings, finding => finding.Title == "Automatyczny test nie wykrył naciśnięcia");
    }

    [Fact]
    public void ParsesPatriotGopAndEdidObservationsFromGraphicsLog()
    {
        const string graphics = """
            2026-12-28 12:00:00 #1 GOP index/current/max 0 3 8
            2026-12-28 12:00:01 #2 GOP width/height/stride 2560 1080 2560
            2026-12-28 12:00:02 #3 GOP handle/primary/separate 1 1 0
            2026-12-28 12:00:03 #4 GOP handle/primary/separate 2 0 1
            2026-12-28 12:00:04 #5 EDID vendor/product/bytes 30e4 c0a0 80
            2026-12-28 12:00:05 #6 GOP second BLT OK width/height 3840 2160 0
            """;

        var report = _parser.ParseText("patriot63.log", string.Empty, graphics);

        Assert.Equal(6, report.DisplayObservations.Count);
        Assert.Contains(report.Findings, finding => finding.Title == "UEFI odczytał identyfikatory EDID");
        Assert.Contains(report.Findings, finding => finding.Title == "UEFI udostępnia wiele uchwytów GOP");
    }

    [Fact]
    public void PrefersStableSynchronousModeWhenAsyncHasDroppedSamples()
    {
        const string log = """
            2026-12-28 12:00:00 #1 mode/auto/wait-ms 5 1 0
            2026-12-28 12:00:01 #2 mode/reads/valid 5 100 90
            2026-12-28 12:00:02 #3 timeouts/errors/changes 1 0 20
            2026-12-28 12:00:03 #4 unknown/idle/dropped 0 2 8
            2026-12-28 12:00:04 #5 mode/auto/wait-ms 3 1 19
            2026-12-28 12:00:05 #6 mode/reads/valid 3 80 75
            2026-12-28 12:00:06 #7 timeouts/errors/changes 2 0 12
            2026-12-28 12:00:07 #8 unknown/idle/dropped 0 3 0
            """;

        var report = _parser.ParseText("patriot63.log", log);

        Assert.Equal("F3", report.RecommendedControllerMode);
        Assert.Equal(2, report.ModeResults.Count);
    }

    [Fact]
    public void RejectsArchiveWithoutPatriotLogs()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip");
        try
        {
            using (var archive = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("readme.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("not a diagnostic archive");
            }

            Assert.Throws<InvalidDataException>(() => _parser.ParseArchive(path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

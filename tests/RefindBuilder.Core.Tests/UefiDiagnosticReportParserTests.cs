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
            2026-12-28 12:00:01 #2 XInput length/endpoint/mode 14 84 6
            2026-12-28 12:00:02 #3 mode/reads/valid 6 50 20
            2026-12-28 12:00:03 #4 timeouts/errors/changes 2 0 8
            2026-12-28 12:00:04 #5 unknown/idle/dropped 0 10 0
            """;

        var report = _parser.ParseText("patriot63.log", log);

        Assert.Equal(5, report.TraceEvents);
        Assert.Equal(0, report.InitializationStatus);
        Assert.Equal(50, report.ReadCount);
        Assert.Equal(20, report.ValidPacketCount);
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

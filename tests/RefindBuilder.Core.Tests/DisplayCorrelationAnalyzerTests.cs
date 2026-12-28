using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class DisplayCorrelationAnalyzerTests
{
    private readonly DisplayCorrelationAnalyzer _analyzer = new();

    [Fact]
    public void MatchesUefiEdidToWindowsMonitorByManufacturerAndProductCode()
    {
        var windows = Snapshot(
            new DisplayInfo("LG TV", "DISPLAY\\GSMC0A0", true, "GSM", "C0A0", "123", "HDMI", true));
        var uefi = Report(
            new UefiDisplayObservation("EDID vendor/product/bytes", 7789, 0xC0A0, 128));

        var result = _analyzer.Analyze(windows, uefi);

        Assert.Single(result.Matches);
        Assert.Contains("LG TV", result.Matches[0].WindowsMatch);
        Assert.Contains("HDMI", result.Matches[0].WindowsMatch);
    }

    [Fact]
    public void DoesNotClaimWindowsDisplayIsUefiCompatibleWhenEdidIsMissing()
    {
        var windows = Snapshot(
            new DisplayInfo("Monitor DP", "DISPLAY\\ABC0001", true, "ABC", "0001", null, "DisplayPort", true),
            new DisplayInfo("TV HDMI", "DISPLAY\\DEF0002", true, "DEF", "0002", null, "HDMI", true));

        var result = _analyzer.Analyze(windows, Report());

        Assert.Equal(2, result.WindowsDisplayCount);
        Assert.Equal(0, result.UefiEdidCount);
        Assert.Contains(result.Recommendations, item => item.Contains("osobne testy DP/HDMI"));
        Assert.DoesNotContain(result.Recommendations, item => item.Contains("klonowania") && item.Contains("można"));
    }

    [Fact]
    public void RequiresSeparateGopEvidenceBeforeSuggestingMirrorTest()
    {
        var uefi = Report(
            new UefiDisplayObservation("GOP handle/primary/separate", 1, 1, 0),
            new UefiDisplayObservation("GOP handle/primary/separate", 2, 0, 1));

        var result = _analyzer.Analyze(Snapshot(), uefi);

        Assert.True(result.HasSeparateGopBuffer);
        Assert.Contains(result.Recommendations, item => item.Contains("osobny test klonowania"));
        Assert.False(result.MirrorBlitObserved);
    }

    [Fact]
    public void RecommendsPatriotAutoSwitchAndUhdOnlyWhenWindowsAndUefiAgree()
    {
        var windows = Snapshot(
            new DisplayInfo("LG TV", "DISPLAY\\GSMC0A0", true, "GSM", "C0A0", null, "HDMI", true),
            new DisplayInfo("LG Monitor", "DISPLAY\\GSM7715", true, "GSM", "7715", null, "DisplayPort", true));
        var uefi = Report(
            new UefiDisplayObservation("EDID vendor/product/bytes", 7789, 0xC0A0, 1, 7),
            new UefiDisplayObservation("EDID DTD width/height", 3840, 2160, 29700, 7),
            new UefiDisplayObservation("EDID vendor/product/bytes", 7789, 0x7715, 1, 8),
            new UefiDisplayObservation("GOP handle/primary/separate", 7, 1, 0, 7),
            new UefiDisplayObservation("GOP index/mask FHD UW UHD/format", 7, 5, 3840, 7),
            new UefiDisplayObservation("GOP handle/primary/separate", 8, 0, 1, 8),
            new UefiDisplayObservation("GOP index/mask FHD UW UHD/format", 8, 1, 1920, 8));

        var result = _analyzer.Analyze(windows, uefi);

        Assert.True(result.CanRecommendAutoSwitch);
        Assert.True(result.HasDisplayPort);
        Assert.True(result.HasHdmi);
        Assert.True(result.HasUhdMode);
        Assert.Equal(true, result.TelevisionUhdRecommendation);
        Assert.Equal(2, result.MatchedWindowsDisplayCount);
    }

    [Fact]
    public void DoesNotEnablePatriotRoutingForAnUnrecognizedButMatchedDpHdmiPair()
    {
        var windows = Snapshot(
            new DisplayInfo("Other TV", "DISPLAY\\XYZ1234", true, "XYZ", "1234", null, "HDMI", true),
            new DisplayInfo("Other monitor", "DISPLAY\\ABC5678", true, "ABC", "5678", null, "DisplayPort", true));
        var uefi = Report(
            new UefiDisplayObservation("EDID vendor/product/bytes", 25402, 0x1234, 128),
            new UefiDisplayObservation("EDID vendor/product/bytes", 1091, 0x5678, 128));

        var result = _analyzer.Analyze(windows, uefi);

        Assert.False(result.CanRecommendAutoSwitch);
        Assert.Contains(result.Recommendations, item => item.Contains("GSM:7715") && item.Contains("GSM:C0A0"));
    }

    [Fact]
    public void ReportsMirrorFailureAndDoesNotRecommendAutomaticCloning()
    {
        var uefi = Report(
            new UefiDisplayObservation("GOP handle/primary/separate", 2, 0, 1),
            new UefiDisplayObservation("GOP mirror failed", 0, 0, 0));

        var result = _analyzer.Analyze(Snapshot(), uefi);

        Assert.Contains(result.Recommendations, item => item.Contains("Wyłącz automatyczne klonowanie"));
        Assert.False(result.MirrorBlitObserved);
    }

    private static UefiDiagnosticReport Report(params UefiDisplayObservation[] displays) =>
        new(
            "test.zip", string.Empty, string.Empty, 0,
            null, null, null, null, null, null, null, null, null,
            null, null, Array.Empty<UefiControllerModeResult>(), displays,
            Array.Empty<UefiDiagnosticFinding>(), Array.Empty<string>());

    private static HardwareSnapshot Snapshot(params DisplayInfo[] displays) =>
        new(
            DateTimeOffset.UtcNow,
            new HostInfo("test", "Windows", "x64"),
            new CpuInfo("CPU", 8, 16),
            new FirmwareInfo(FirmwareBootMode.Uefi, SecureBootState.Disabled, "test"),
            Array.Empty<GraphicsAdapterInfo>(),
            displays,
            Array.Empty<ControllerInfo>(),
            Array.Empty<UsbDeviceInfo>(),
            Array.Empty<string>());
}

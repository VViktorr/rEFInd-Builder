using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class ControllerCompatibilityCatalogTests
{
    [Fact]
    public void UsbIdentityMatch_DoesNotClaimUefiSupport()
    {
        var catalog = new ControllerCompatibilityCatalog(new[]
        {
            new ControllerCatalogEntry("Example gamepad", "045E", "028E", "USB",
                ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.UsbIdentity,
                "VID/PID identifies a Windows device.")
        });

        var result = catalog.Match("0x045e", "028e");

        Assert.Equal(ControllerCompatibilityStatus.Unknown, result.Status);
        Assert.Equal(ControllerEvidenceLevel.UsbIdentity, result.Evidence);
        Assert.False(result.IsConfirmed);
        Assert.Contains("nie potwierdza działania w UEFI", result.Explanation);
    }

    [Fact]
    public void HardwareTest_IsRequiredForConfirmedSupport()
    {
        var catalog = new ControllerCompatibilityCatalog(new[]
        {
            new ControllerCatalogEntry("Tested gamepad", "045E", "028E", "USB",
                ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.HardwareTest,
                "Tested successfully in target UEFI.",
                "https://example.org/test-report", "Example motherboard / controller", "UEFI 2.8.1",
                new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero))
        });

        var result = catalog.Match("045e", "028E");

        Assert.Equal(ControllerCompatibilityStatus.ConfirmedSupported, result.Status);
        Assert.True(result.IsConfirmed);
    }

    [Fact]
    public void HardwareTest_TakesPrecedenceOverCommunityReportRegardlessOfEntryOrder()
    {
        var catalog = new ControllerCompatibilityCatalog(new[]
        {
            new ControllerCatalogEntry("Community gamepad", "045E", "028E", "USB",
                ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.CommunityReport,
                "Community report."),
            new ControllerCatalogEntry("Lab-tested gamepad", "045E", "028E", "USB",
                ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.HardwareTest,
                "Verified on target firmware.", "https://example.org/lab-report",
                "Test bench A", "UEFI 2.8.1", new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero))
        });

        var result = catalog.Match("045E", "028E");

        Assert.Equal(ControllerEvidenceLevel.HardwareTest, result.Evidence);
        Assert.Equal("Lab-tested gamepad", result.CatalogName);
        Assert.True(result.IsConfirmed);
        Assert.Contains("Verified on target firmware.", result.Explanation);
        Assert.Contains("Test bench A", result.Explanation);
    }

    [Fact]
    public void HardwareTestLabelWithoutTraceableTestContext_RemainsUnknown()
    {
        var catalog = new ControllerCompatibilityCatalog(new[]
        {
            new ControllerCatalogEntry("Unsubstantiated gamepad", "045E", "028E", "USB",
                ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.HardwareTest,
                "No test report attached.")
        });

        var result = catalog.Match("045E", "028E");

        Assert.Equal(ControllerCompatibilityStatus.Unknown, result.Status);
        Assert.False(result.IsConfirmed);
        Assert.Contains("brakuje pełnego kontekstu testu", result.Explanation);
    }

    [Fact]
    public void IncompleteHardwareTest_DoesNotMaskSourcedCommunityEvidence()
    {
        var catalog = new ControllerCompatibilityCatalog(new[]
        {
            new ControllerCatalogEntry("Unsubstantiated gamepad", "045E", "028E", "USB",
                ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.HardwareTest,
                "No test report attached."),
            new ControllerCatalogEntry("Community-reported gamepad", "045E", "028E", "USB",
                ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.CommunityReport,
                "Community report with a source.")
        });

        var result = catalog.Match("045E", "028E");

        Assert.Equal(ControllerEvidenceLevel.CommunityReport, result.Evidence);
        Assert.Equal(ControllerCompatibilityStatus.Unknown, result.Status);
        Assert.Equal("Community-reported gamepad", result.CatalogName);
    }

    [Fact]
    public void ManualSelection_CannotBeInsertedAsCatalogEvidence()
    {
        var entry = new ControllerCatalogEntry("Manually selected", "045E", "028E", "USB",
            ControllerCompatibilityStatus.ConfirmedSupported, ControllerEvidenceLevel.ManualSelection,
            "Selected by user.");

        Assert.Throws<ArgumentException>(() => new ControllerCompatibilityCatalog(new[] { entry }));
    }

    [Fact]
    public void MissingOrMalformedIds_ReturnUnknown()
    {
        var catalog = new ControllerCompatibilityCatalog(Array.Empty<ControllerCatalogEntry>());
        Assert.Equal(ControllerCompatibilityStatus.Unknown, catalog.Match(null, "028E").Status);
        Assert.Equal(ControllerCompatibilityStatus.Unknown, catalog.Match("not-a-vid", "028E").Status);
    }

    [Fact]
    public void ConflictingEntries_ReturnUnknown()
    {
        var catalog = new ControllerCompatibilityCatalog(new[]
        {
            Entry(ControllerCompatibilityStatus.ConfirmedSupported),
            Entry(ControllerCompatibilityStatus.ConfirmedUnsupported)
        });

        var result = catalog.Match("045E", "028E");

        Assert.Equal(ControllerCompatibilityStatus.Unknown, result.Status);
        Assert.Contains("sprzeczne", result.Explanation);
    }

    [Fact]
    public void ManualSelection_IsNeverTreatedAsUefiEvidence()
    {
        var result = ControllerCompatibilityCatalog.ManualSelection("8BitDo Controller");

        Assert.Equal(ControllerCompatibilityStatus.Unknown, result.Status);
        Assert.Equal(ControllerEvidenceLevel.ManualSelection, result.Evidence);
        Assert.False(result.IsConfirmed);
        Assert.Contains("nie jest dowodem", result.Explanation);
    }

    private static ControllerCatalogEntry Entry(ControllerCompatibilityStatus status) =>
        new("Example gamepad", "045E", "028E", "USB", status,
            ControllerEvidenceLevel.HardwareTest, "Hardware test record.",
            "https://example.org/test-report", "Example test platform", "UEFI 2.8.1",
            new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero));
}

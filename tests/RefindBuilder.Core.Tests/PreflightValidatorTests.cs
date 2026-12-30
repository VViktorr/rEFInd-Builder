using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class PreflightValidatorTests
{
    private readonly PreflightValidator _validator = new();

    [Fact]
    public void LegacyBootMode_CreatesBlocker()
    {
        var result = _validator.Assess(CreateSnapshot(FirmwareBootMode.LegacyBios, SecureBootState.Disabled));

        Assert.True(result.HasBlockers);
        Assert.Contains(result.Issues, issue => issue.Code == "FIRMWARE_LEGACY_BIOS");
        Assert.False(result.CanExportBootablePackage);
    }

    [Fact]
    public void UefiModeAndEnabledSecureBoot_RequireTrustChainReview()
    {
        var result = _validator.Assess(CreateSnapshot(FirmwareBootMode.Uefi, SecureBootState.Enabled));

        Assert.False(result.HasBlockers);
        Assert.Contains(result.Issues, issue => issue.Code == "SECURE_BOOT_CHAIN_UNVERIFIED");
        Assert.False(result.CanExportBootablePackage);
    }

    private static HardwareSnapshot CreateSnapshot(
        FirmwareBootMode bootMode,
        SecureBootState secureBoot) =>
        new(
            DateTimeOffset.UtcNow,
            new HostInfo("test-host", "Windows test", "x64"),
            new CpuInfo("Test CPU", 8, 16),
            new FirmwareInfo(bootMode, secureBoot, "test"),
            Array.Empty<GraphicsAdapterInfo>(),
            Array.Empty<DisplayInfo>(),
            Array.Empty<ControllerInfo>(),
            Array.Empty<UsbDeviceInfo>(),
            Array.Empty<string>());
}

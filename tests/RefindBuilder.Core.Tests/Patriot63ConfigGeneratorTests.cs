using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class Patriot63ConfigGeneratorTests
{
    private readonly Patriot63ConfigGenerator _generator = new();

    [Fact]
    public void WritesExactPatriot63EightByteFormat()
    {
        var settings = new Patriot63Settings(
            PatriotControllerMode.AsyncWithLed,
            PatriotTimeoutPreset.UseRefindConfig,
            ControllerLogging: true,
            TelevisionUhd: true,
            BootDisplay: PatriotBootDisplayMode.MonitorDisplayPort,
            AutoSwitchDisplayOnControllerActivity: true);

        var bytes = _generator.Generate(settings);

        Assert.Equal(8, bytes.Length);
        Assert.Equal(new byte[] { 0x50, 60, 6, 0, 1, 1, 1, 1 }, bytes);
    }

    [Fact]
    public void WritesTelevisionBootModeAndSynchronousControllerMode()
    {
        var settings = new Patriot63Settings(
            PatriotControllerMode.Sync25MsWithLed,
            PatriotTimeoutPreset.TenSeconds,
            ControllerLogging: false,
            TelevisionUhd: false,
            BootDisplay: PatriotBootDisplayMode.TelevisionFullHd,
            AutoSwitchDisplayOnControllerActivity: false);

        var bytes = _generator.Generate(settings);

        Assert.Equal(new byte[] { 0x50, 60, 3, 2, 0, 0, 2, 0 }, bytes);
    }

    [Fact]
    public void RejectsUndefinedSettingsEnums()
    {
        var settings = new Patriot63Settings(ControllerMode: (PatriotControllerMode)7);

        Assert.Throws<InvalidDataException>(() => _generator.Generate(settings));
    }

    [Fact]
    public void UsesPatriotDefaultsWhenNoSettingsWereSavedInOlderProfile()
    {
        var bytes = _generator.Generate(null);

        Assert.Equal(new byte[] { 0x50, 60, 6, 0, 1, 1, 1, 1 }, bytes);
    }
}

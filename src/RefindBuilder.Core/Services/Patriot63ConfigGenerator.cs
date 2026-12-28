using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

/// <summary>
/// Writes the exact eight-byte Patriot 6.3 preference file consumed by panel54.h.
/// This file is meaningful only to the Patriot 6.3 runtime (or a Builder EFI port that implements it).
/// </summary>
public sealed class Patriot63ConfigGenerator
{
    public const int FileLength = 8;
    public const byte FormatVersion = 60;

    public byte[] Generate(Patriot63Settings? settings)
    {
        settings ??= Patriot63Settings.CreateDefault();
        Validate(settings);

        return
        [
            (byte)'P',
            FormatVersion,
            (byte)settings.ControllerMode,
            (byte)settings.TimeoutPreset,
            settings.ControllerLogging ? (byte)1 : (byte)0,
            settings.TelevisionUhd ? (byte)1 : (byte)0,
            (byte)settings.BootDisplay,
            settings.AutoSwitchDisplayOnControllerActivity ? (byte)1 : (byte)0
        ];
    }

    public void Validate(Patriot63Settings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!Enum.IsDefined(settings.ControllerMode))
            throw new InvalidDataException("Patriot 6.3 controller mode must be between OFF and F6.");
        if (!Enum.IsDefined(settings.TimeoutPreset))
            throw new InvalidDataException("Patriot 6.3 timeout preset must be between profile default and 60 seconds.");
        if (!Enum.IsDefined(settings.BootDisplay))
            throw new InvalidDataException("Patriot 6.3 boot display must be firmware, DP, HDMI Full HD or HDMI UHD.");
    }
}

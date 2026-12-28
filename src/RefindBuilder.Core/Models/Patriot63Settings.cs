namespace RefindBuilder.Core.Models;

public enum PatriotControllerMode : byte
{
    Disabled = 0,
    Sync3Ms = 1,
    Sync3MsWithLed = 2,
    Sync25MsWithLed = 3,
    Sync100MsWithLed = 4,
    Async = 5,
    AsyncWithLed = 6
}

public enum PatriotBootDisplayMode : byte
{
    FirmwareDefault = 0,
    MonitorDisplayPort = 1,
    TelevisionFullHd = 2,
    TelevisionUhd = 3
}

public enum PatriotTimeoutPreset : byte
{
    UseRefindConfig = 0,
    FiveSeconds = 1,
    TenSeconds = 2,
    TwentySeconds = 3,
    ThirtySeconds = 4,
    SixtySeconds = 5
}

/// <summary>
/// Exact persisted settings understood by Patriot 6.3 panel54.h.
/// The eight-byte on-disk format is P, 60, mode, timeout, logging, UHD, boot display, auto-switch.
/// </summary>
public sealed record Patriot63Settings(
    PatriotControllerMode ControllerMode = PatriotControllerMode.AsyncWithLed,
    PatriotTimeoutPreset TimeoutPreset = PatriotTimeoutPreset.UseRefindConfig,
    bool ControllerLogging = true,
    bool TelevisionUhd = true,
    PatriotBootDisplayMode BootDisplay = PatriotBootDisplayMode.MonitorDisplayPort,
    bool AutoSwitchDisplayOnControllerActivity = true)
{
    public static Patriot63Settings CreateDefault() => new();
}

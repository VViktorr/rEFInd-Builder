namespace RefindBuilder.Core.Models;

public enum FirmwareBootMode
{
    Unknown,
    Uefi,
    LegacyBios
}

public enum SecureBootState
{
    Unknown,
    Enabled,
    Disabled,
    Unsupported
}

public enum PreBootSupport
{
    Unverified,
    Confirmed,
    Unsupported
}

public sealed record HostInfo(
    string ComputerName,
    string OperatingSystem,
    string Architecture);

public sealed record CpuInfo(
    string Name,
    int? PhysicalCores,
    int? LogicalProcessors);

public sealed record FirmwareInfo(
    FirmwareBootMode BootMode,
    SecureBootState SecureBoot,
    string DetectionNotes);

public sealed record GraphicsAdapterInfo(
    string Name,
    string? Manufacturer,
    string? DriverVersion);

public sealed record DisplayInfo(
    string Name,
    string? DeviceId,
    bool IsConnected,
    string? Manufacturer = null,
    string? ProductCode = null,
    string? SerialNumber = null,
    string? ConnectionType = null,
    bool? IsActive = null);

public sealed record UsbDeviceInfo(
    string Name,
    string DeviceInstanceId,
    string? VendorId,
    string? ProductId,
    bool IsControllerCandidate);

public sealed record ControllerInfo(
    string Name,
    string? DeviceId,
    string ConnectionType,
    PreBootSupport PreBootSupport,
    string SupportNote,
    string? VendorId = null,
    string? ProductId = null);

public sealed record HardwareSnapshot(
    DateTimeOffset CapturedAt,
    HostInfo Host,
    CpuInfo Cpu,
    FirmwareInfo Firmware,
    IReadOnlyList<GraphicsAdapterInfo> GraphicsAdapters,
    IReadOnlyList<DisplayInfo> Displays,
    IReadOnlyList<ControllerInfo> Controllers,
    IReadOnlyList<UsbDeviceInfo> UsbDevices,
    IReadOnlyList<string> DetectionWarnings);

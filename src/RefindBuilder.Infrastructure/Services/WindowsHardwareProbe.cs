using Microsoft.Win32;
using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using System.Management;
using System.Text.RegularExpressions;

namespace RefindBuilder.Infrastructure.Services;

public sealed class WindowsHardwareProbe : IHardwareProbe
{
    public Task<HardwareSnapshot> CaptureAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() => Capture(cancellationToken), cancellationToken);
    }

    private static HardwareSnapshot Capture(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var warnings = new List<string>();
        var cpuResults = ReadWmi(
            "SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor",
            item => new CpuInfo(
                ReadString(item, "Name") ?? "Nieznany procesor",
                ReadInt(item, "NumberOfCores"),
                ReadInt(item, "NumberOfLogicalProcessors")),
            warnings);
        var cpu = cpuResults.FirstOrDefault() ?? new CpuInfo("Nie wykryto procesora", null, null);

        var graphics = ReadWmi(
            "SELECT Name, AdapterCompatibility, DriverVersion FROM Win32_VideoController",
            item => new GraphicsAdapterInfo(
                ReadString(item, "Name") ?? "Nieznana karta graficzna",
                ReadString(item, "AdapterCompatibility"),
                ReadString(item, "DriverVersion")),
            warnings);

        cancellationToken.ThrowIfCancellationRequested();

        var displays = ReadWmi(
            "SELECT Name, PNPDeviceID FROM Win32_DesktopMonitor",
            item => new DisplayInfo(
                ReadString(item, "Name") ?? "Nieznany monitor",
                ReadString(item, "PNPDeviceID"),
                !string.IsNullOrWhiteSpace(ReadString(item, "Name"))),
            warnings);

        var controllers = ReadWmi(
            "SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE " +
            "Name LIKE '%Xbox%' OR Name LIKE '%8BitDo%' OR " +
            "Name LIKE '%GameSir%' OR Name LIKE '%Controller%'",
            item =>
            {
                var name = ReadString(item, "Name") ?? "Nieznany kontroler";
                var deviceId = ReadString(item, "PNPDeviceID");
                return new ControllerInfo(
                    name,
                    deviceId,
                    GetConnectionType(deviceId),
                    PreBootSupport.Unverified,
                    "Wykryto w Windows; obsługa UEFI niezweryfikowana.",
                    ExtractUsbId(deviceId ?? string.Empty, "VID"),
                    ExtractUsbId(deviceId ?? string.Empty, "PID"));
            },
            warnings);

        var usbDevices = ReadWmi(
            "SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'",
            item =>
            {
                var name = ReadString(item, "Name") ?? "Nieznane urządzenie USB";
                var deviceId = ReadString(item, "PNPDeviceID") ?? string.Empty;
                return new UsbDeviceInfo(
                    name,
                    deviceId,
                    ExtractUsbId(deviceId, "VID"),
                    ExtractUsbId(deviceId, "PID"),
                    LooksLikeController(name));
            },
            warnings);

        var firmware = ReadFirmwareInfo(warnings);
        var host = new HostInfo(
            Environment.MachineName,
            Environment.OSVersion.VersionString,
            Environment.Is64BitOperatingSystem ? "x64" : "x86");

        return new HardwareSnapshot(
            DateTimeOffset.UtcNow,
            host,
            cpu,
            firmware,
            graphics,
            displays,
            controllers,
            usbDevices,
            warnings);
    }

    private static IReadOnlyList<T> ReadWmi<T>(
        string query,
        Func<ManagementBaseObject, T> map,
        ICollection<string> warnings)
    {
        var results = new List<T>();

        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            using var collection = searcher.Get();

            foreach (ManagementBaseObject item in collection)
            {
                using (item)
                {
                    results.Add(map(item));
                }
            }
        }
        catch (Exception exception) when (
            exception is ManagementException or UnauthorizedAccessException or
            System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            warnings.Add($"Zapytanie WMI nie powiodło się: {exception.Message}");
        }

        return results;
    }

    private static FirmwareInfo ReadFirmwareInfo(ICollection<string> warnings)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new FirmwareInfo(
                FirmwareBootMode.Unknown,
                SecureBootState.Unknown,
                "Skanowanie firmware jest dostępne wyłącznie w Windows.");
        }

        var bootMode = FirmwareBootMode.Unknown;
        var secureBoot = SecureBootState.Unknown;
        var notes = new List<string>();

        try
        {
            using var controlKey = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control",
                writable: false);

            var firmwareType = controlKey?.GetValue("PEFirmwareType");
            bootMode = firmwareType switch
            {
                int value when value == 2 => FirmwareBootMode.Uefi,
                int value when value == 1 => FirmwareBootMode.LegacyBios,
                _ => FirmwareBootMode.Unknown
            };

            if (bootMode == FirmwareBootMode.Unknown)
            {
                notes.Add("Wartość PEFirmwareType jest niedostępna.");
            }
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or System.Security.SecurityException)
        {
            warnings.Add($"Nie można odczytać trybu firmware z rejestru: {exception.Message}");
        }

        try
        {
            using var secureBootKey = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\SecureBoot\State",
                writable: false);

            var secureBootValue = secureBootKey?.GetValue("UEFISecureBootEnabled");
            secureBoot = secureBootValue switch
            {
                int value when value == 1 => SecureBootState.Enabled,
                int value when value == 0 => SecureBootState.Disabled,
                _ => SecureBootState.Unknown
            };

            if (secureBoot == SecureBootState.Unknown)
            {
                notes.Add("Wartość Secure Boot jest niedostępna; może to oznaczać brak wsparcia lub brak danych.");
            }
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException or System.Security.SecurityException)
        {
            warnings.Add($"Nie można odczytać stanu Secure Boot z rejestru: {exception.Message}");
        }

        return new FirmwareInfo(
            bootMode,
            secureBoot,
            notes.Count == 0 ? "Odczytano dostępne wartości systemowe." : string.Join(" ", notes));
    }

    private static string? ReadString(ManagementBaseObject item, string propertyName)
    {
        try
        {
            return Convert.ToString(item[propertyName]);
        }
        catch (ManagementException)
        {
            return null;
        }
    }

    private static int? ReadInt(ManagementBaseObject item, string propertyName)
    {
        try
        {
            var value = item[propertyName];
            return value is null ? null : Convert.ToInt32(value);
        }
        catch (Exception exception) when (
            exception is ManagementException or FormatException or InvalidCastException)
        {
            return null;
        }
    }

    private static string? ExtractUsbId(string deviceId, string prefix)
    {
        var match = Regex.Match(
            deviceId,
            $@"{prefix}_([0-9A-Fa-f]{{4}})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    private static bool LooksLikeController(string name) =>
        name.Contains("controller", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("gamepad", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("xbox", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("8bitdo", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("gamesir", StringComparison.OrdinalIgnoreCase);

    private static string GetConnectionType(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return "Nieznane";
        }

        if (deviceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase))
        {
            return "Bluetooth";
        }

        if (deviceId.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
        {
            return "USB";
        }

        if (deviceId.StartsWith("HID", StringComparison.OrdinalIgnoreCase))
        {
            return "HID";
        }

        return "Nieznane";
    }
}

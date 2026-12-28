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

        var displays = ReadDisplays(warnings);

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

    private static IReadOnlyList<DisplayInfo> ReadDisplays(ICollection<string> warnings)
    {
        var monitorIds = ReadWmiInNamespace(
            @"root\\wmi",
            "SELECT InstanceName, Active, ManufacturerName, ProductCodeID, SerialNumberID, UserFriendlyName FROM WmiMonitorID",
            item => new MonitorEdid(
                ReadString(item, "InstanceName") ?? string.Empty,
                ReadBool(item, "Active"),
                ReadUInt16String(item, "ManufacturerName"),
                ReadUInt16String(item, "ProductCodeID"),
                ReadUInt16String(item, "SerialNumberID"),
                ReadUInt16String(item, "UserFriendlyName")),
            warnings);

        var connections = ReadWmiInNamespace(
            @"root\\wmi",
            "SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams",
            item => new MonitorConnection(
                ReadString(item, "InstanceName") ?? string.Empty,
                ReadInt(item, "VideoOutputTechnology")),
            warnings);

        var pnpDisplays = ReadWmi(
            "SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'DISPLAY%'",
            item => new PnpDisplay(
                ReadString(item, "Name") ?? "Nieznany wyświetlacz",
                ReadString(item, "PNPDeviceID") ?? string.Empty),
            warnings);

        var connectionMap = connections
            .GroupBy(item => NormalizeMonitorInstance(item.InstanceName), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().VideoOutputTechnology, StringComparer.OrdinalIgnoreCase);

        var result = new List<DisplayInfo>();
        foreach (var monitor in monitorIds)
        {
            var key = NormalizeMonitorInstance(monitor.InstanceName);
            connectionMap.TryGetValue(key, out var outputTechnology);
            var active = monitor.Active;
            result.Add(new DisplayInfo(
                string.IsNullOrWhiteSpace(monitor.FriendlyName) ? "Monitor EDID" : monitor.FriendlyName,
                monitor.InstanceName,
                active ?? true,
                monitor.Manufacturer,
                monitor.ProductCode,
                monitor.SerialNumber,
                DescribeVideoOutput(outputTechnology),
                active));
        }

        foreach (var pnp in pnpDisplays)
        {
            if (result.Any(item => string.Equals(
                NormalizeMonitorInstance(item.DeviceId ?? string.Empty),
                NormalizeMonitorInstance(pnp.DeviceInstanceId),
                StringComparison.OrdinalIgnoreCase)))
                continue;

            result.Add(new DisplayInfo(
                pnp.Name,
                pnp.DeviceInstanceId,
                true,
                ConnectionType: "Nieustalone",
                IsActive: null));
        }

        return result
            .OrderByDescending(item => item.IsActive == true)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IReadOnlyList<T> ReadWmiInNamespace<T>(
        string nameSpace,
        string query,
        Func<ManagementBaseObject, T> map,
        ICollection<string> warnings)
    {
        var results = new List<T>();
        try
        {
            using var searcher = new ManagementObjectSearcher(nameSpace, query);
            using var collection = searcher.Get();
            foreach (ManagementBaseObject item in collection)
            {
                using (item)
                    results.Add(map(item));
            }
        }
        catch (Exception exception) when (
            exception is ManagementException or UnauthorizedAccessException or
            System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            warnings.Add($"Odczyt monitorów z {nameSpace} nie powiódł się: {exception.Message}");
        }

        return results;
    }

    private static string? ReadUInt16String(ManagementBaseObject item, string propertyName)
    {
        try
        {
            if (item[propertyName] is not Array values)
                return null;

            var characters = values.Cast<object>()
                .Select(value => Convert.ToUInt16(value))
                .TakeWhile(value => value != 0)
                .Select(value => (char)value)
                .ToArray();
            var text = new string(characters).Trim();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (Exception exception) when (
            exception is ManagementException or InvalidCastException or FormatException or OverflowException)
        {
            return null;
        }
    }

    private static bool? ReadBool(ManagementBaseObject item, string propertyName)
    {
        try
        {
            var value = item[propertyName];
            return value is null ? null : Convert.ToBoolean(value);
        }
        catch (Exception exception) when (
            exception is ManagementException or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private static string NormalizeMonitorInstance(string value)
    {
        var normalized = value.Trim().Replace('/', '\\\\').ToUpperInvariant();
        return Regex.Replace(normalized, @"_[0-9]+$", string.Empty, RegexOptions.CultureInvariant);
    }

    private static string DescribeVideoOutput(int? technology) => technology switch
    {
        1 => "VGA",
        2 => "S-Video",
        3 => "Composite",
        4 => "DVI",
        5 => "HDMI",
        6 => "LVDS",
        8 => "UDI",
        9 => "SDI",
        10 => "DisplayPort",
        11 => "eDP",
        15 => "Miracast",
        _ => "Nieustalone"
    };

    private sealed record MonitorEdid(
        string InstanceName,
        bool? Active,
        string? Manufacturer,
        string? ProductCode,
        string? SerialNumber,
        string? FriendlyName);

    private sealed record MonitorConnection(string InstanceName, int? VideoOutputTechnology);
    private sealed record PnpDisplay(string Name, string DeviceInstanceId);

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

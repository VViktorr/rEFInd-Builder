using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using RefindBuilder.App.Commands;
using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;

namespace RefindBuilder.App.ViewModels;

public sealed class DashboardViewModel : INotifyPropertyChanged
{
    private readonly IHardwareProbe _hardwareProbe;
    private readonly PreflightValidator _validator;

    private bool _isScanning;
    private string _statusText = "Gotowy do skanowania";
    private string _hostSummary = "Nie wykryto";
    private string _cpuSummary = "Nie wykryto";
    private string _firmwareSummary = "Nie sprawdzono";
    private string _secureBootSummary = "Nie sprawdzono";
    private string _gpuSummary = "Brak danych";
    private string _displaySummary = "Brak danych";
    private string _controllerSummary = "Brak danych";
    private string _usbSummary = "Brak danych";
    private string _lastScanSummary = "Skanowanie nie było jeszcze uruchomione";
    private string _compatibilitySummary = "Wymagane skanowanie";

    public DashboardViewModel(IHardwareProbe hardwareProbe, PreflightValidator validator)
    {
        _hardwareProbe = hardwareProbe;
        _validator = validator;
        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsScanning);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AsyncRelayCommand ScanCommand { get; }

    public ObservableCollection<CompatibilityIssueItem> Issues { get; } = [];

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                ScanCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public string HostSummary { get => _hostSummary; private set => SetProperty(ref _hostSummary, value); }
    public string CpuSummary { get => _cpuSummary; private set => SetProperty(ref _cpuSummary, value); }
    public string FirmwareSummary { get => _firmwareSummary; private set => SetProperty(ref _firmwareSummary, value); }
    public string SecureBootSummary { get => _secureBootSummary; private set => SetProperty(ref _secureBootSummary, value); }
    public string GpuSummary { get => _gpuSummary; private set => SetProperty(ref _gpuSummary, value); }
    public string DisplaySummary { get => _displaySummary; private set => SetProperty(ref _displaySummary, value); }
    public string ControllerSummary { get => _controllerSummary; private set => SetProperty(ref _controllerSummary, value); }
    public string UsbSummary { get => _usbSummary; private set => SetProperty(ref _usbSummary, value); }
    public string LastScanSummary { get => _lastScanSummary; private set => SetProperty(ref _lastScanSummary, value); }
    public string CompatibilitySummary { get => _compatibilitySummary; private set => SetProperty(ref _compatibilitySummary, value); }

    private async Task ScanAsync()
    {
        IsScanning = true;
        StatusText = "Skanowanie sprzętu…";

        try
        {
            var snapshot = await _hardwareProbe.CaptureAsync();
            var assessment = _validator.Assess(snapshot);

            HostSummary = $"{snapshot.Host.ComputerName} • {snapshot.Host.OperatingSystem} • {snapshot.Host.Architecture}";
            CpuSummary = snapshot.Cpu.PhysicalCores is int cores && snapshot.Cpu.LogicalProcessors is int threads
                ? $"{snapshot.Cpu.Name}{Environment.NewLine}{cores} rdzeni / {threads} wątków"
                : snapshot.Cpu.Name;
            FirmwareSummary = snapshot.Firmware.BootMode switch
            {
                FirmwareBootMode.Uefi => "UEFI",
                FirmwareBootMode.LegacyBios => "Legacy BIOS",
                _ => "Nieznany"
            };
            SecureBootSummary = snapshot.Firmware.SecureBoot switch
            {
                SecureBootState.Enabled => "Włączony",
                SecureBootState.Disabled => "Wyłączony",
                SecureBootState.Unsupported => "Nieobsługiwany",
                _ => "Nieznany"
            };

            GpuSummary = snapshot.GraphicsAdapters.Count == 0
                ? "Nie wykryto karty graficznej"
                : string.Join(Environment.NewLine, snapshot.GraphicsAdapters.Select(item => item.Name));

            DisplaySummary = snapshot.Displays.Count == 0
                ? "Nie wykryto monitora"
                : string.Join(Environment.NewLine, snapshot.Displays.Select(item => item.Name));

            ControllerSummary = snapshot.Controllers.Count == 0
                ? "Nie wykryto znanego kontrolera"
                : string.Join(Environment.NewLine, snapshot.Controllers.Select(item => $"{item.Name} ({item.ConnectionType}) — UEFI: niezweryfikowane"));

            UsbSummary = snapshot.UsbDevices.Count == 0
                ? "Nie wykryto urządzeń USB"
                : string.Join(Environment.NewLine, snapshot.UsbDevices.Take(8).Select(item =>
                    $"{item.Name}  [{item.VendorId ?? "????"}:{item.ProductId ?? "????"}]"));

            Issues.Clear();
            foreach (var issue in assessment.Issues)
            {
                Issues.Add(new CompatibilityIssueItem(
                    issue.Severity switch
                    {
                        IssueSeverity.Blocker => "BLOKADA",
                        IssueSeverity.Warning => "OSTRZEŻENIE",
                        _ => "INFO"
                    },
                    issue.Title,
                    issue.Description,
                    issue.Severity));
            }

            LastScanSummary = $"Ostatnie skanowanie: {snapshot.CapturedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
            CompatibilitySummary = assessment.HasBlockers
                ? "Wykryto blokadę konfiguracji"
                : "Nie wykryto blokady trybu uruchomienia";

            StatusText = assessment.HasBlockers
                ? "Skan zakończony — sprawdź blokady"
                : "Skan zakończony — sprawdź ostrzeżenia";
        }
        catch (Exception exception)
        {
            StatusText = "Skanowanie zakończone błędem";
            Issues.Clear();
            Issues.Add(new CompatibilityIssueItem(
                "BŁĄD",
                "Nie udało się przeskanować sprzętu",
                exception.Message,
                IssueSeverity.Blocker));
        }
        finally
        {
            IsScanning = false;
        }
    }

    private bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(storage, value))
        {
            return false;
        }

        storage = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

public sealed record CompatibilityIssueItem(
    string SeverityLabel,
    string Title,
    string Description,
    IssueSeverity Severity);

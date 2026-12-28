using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.Win32;
using System.Windows;
using RefindBuilder.App.Commands;
using RefindBuilder.App.Services;
using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;

namespace RefindBuilder.App.ViewModels;

public sealed record PatriotSettingOption<T>(string Label, T Value);

public sealed class DashboardViewModel : INotifyPropertyChanged
{
    private readonly IHardwareProbe _hardwareProbe;
    private readonly PreflightValidator _preflightValidator;
    private readonly IProfileRepository _profileRepository;
    private readonly IProfileFileDialogService _profileFileDialogService;
    private readonly BootProfileValidator _profileValidator;
    private readonly RefindConfigGenerator _configGenerator;
    private readonly ITextFileExportDialog _fileExportDialog;
    private readonly IEfiPackageBuilder _efiPackageBuilder;
    private readonly IEfiPackageDialogService _efiPackageDialogService;
    private readonly ControllerCompatibilityCatalog _controllerCatalog;
    private readonly UefiDiagnosticReportParser _diagnosticParser = new();
    private readonly DisplayCorrelationAnalyzer _displayAnalyzer = new();
    private HardwareSnapshot? _latestWindowsSnapshot;
    private readonly string _refindAssetsDirectory;
    private readonly string _upstreamCommit;

    private bool _isScanning;
    private bool _isProfileBusy;
    private bool _isPackageBusy;
    private string _statusText = "Gotowy do skanowania";
    private string _hostSummary = "Nie wykryto";
    private string _cpuSummary = "Nie wykryto";
    private string _firmwareSummary = "Nie sprawdzono";
    private string _secureBootSummary = "Nie sprawdzono";
    private string _gpuSummary = "Brak danych";
    private string _displaySummary = "Brak danych";
    private string _controllerSummary = "Brak danych";
    private string _selectedControllerChoice = string.Empty;
    private string _controllerAssessment = "Wybierz kontroler ręcznie lub uruchom skanowanie.";
    private string _usbSummary = "Brak danych";
    private string _lastScanSummary = "Skanowanie nie było jeszcze uruchomione";
    private string _compatibilitySummary = "Wymagane skanowanie";

    private string _profileName = "Default profile";
    private string _timeoutSecondsText = "0";
    private string _themeId = "default";
    private string _defaultSelection = string.Empty;
    private string _profileNotes = string.Empty;
    private bool _showToolsMenu = true;
    private bool _scanInternal = true;
    private bool _scanExternal = true;
    private bool _scanOptical = true;
    private BootProfile? _selectedProfile;
    private string _generatedConfigText = string.Empty;
    private string _profileStatusText = "Profil domyślny — timeout 0 oznacza oczekiwanie na wybór użytkownika.";
    private string _efiBinaryPath = string.Empty;
    private string _packageStatusText = "Wybierz zbudowany plik rEFInd EFI x86-64, aby przygotować archiwum ZIP.";
    private string _packageSha256Text = string.Empty;
    private string _diagnosticSummary = "Zaimportuj archiwum Patriot-log-*.zip z testu uruchomionego w rEFInd.";
    private string _diagnosticSource = string.Empty;
    private string _diagnosticRecommendedMode = "Nie przeanalizowano trybów odczytu.";
    private string _diagnosticModeSummary = string.Empty;
    private string _diagnosticDisplaySummary = "Najpierw wykonaj skanowanie Windows, a potem zaimportuj raport GOP/EDID z Patriot 6.3.";
    private string _diagnosticEvidenceText = string.Empty;
    private PatriotControllerMode _selectedPatriotControllerMode = PatriotControllerMode.AsyncWithLed;
    private PatriotBootDisplayMode _selectedPatriotBootDisplay = PatriotBootDisplayMode.MonitorDisplayPort;
    private PatriotTimeoutPreset _selectedPatriotTimeoutPreset = PatriotTimeoutPreset.UseRefindConfig;
    private bool _patriotControllerLogging = true;
    private bool _patriotTelevisionUhd = true;
    private bool _patriotAutoSwitchDisplay = true;

    public DashboardViewModel(
        IHardwareProbe hardwareProbe,
        PreflightValidator preflightValidator,
        IProfileRepository profileRepository,
        IProfileFileDialogService profileFileDialogService,
        BootProfileValidator profileValidator,
        RefindConfigGenerator configGenerator,
        ITextFileExportDialog fileExportDialog,
        IEfiPackageBuilder efiPackageBuilder,
        IEfiPackageDialogService efiPackageDialogService,
        string refindAssetsDirectory,
        string upstreamCommit)
    {
        _hardwareProbe = hardwareProbe ?? throw new ArgumentNullException(nameof(hardwareProbe));
        _preflightValidator = preflightValidator ?? throw new ArgumentNullException(nameof(preflightValidator));
        _profileRepository = profileRepository ?? throw new ArgumentNullException(nameof(profileRepository));
        _profileFileDialogService = profileFileDialogService ?? throw new ArgumentNullException(nameof(profileFileDialogService));
        _profileValidator = profileValidator ?? throw new ArgumentNullException(nameof(profileValidator));
        _configGenerator = configGenerator ?? throw new ArgumentNullException(nameof(configGenerator));
        _fileExportDialog = fileExportDialog ?? throw new ArgumentNullException(nameof(fileExportDialog));
        _efiPackageBuilder = efiPackageBuilder ?? throw new ArgumentNullException(nameof(efiPackageBuilder));
        _efiPackageDialogService = efiPackageDialogService ?? throw new ArgumentNullException(nameof(efiPackageDialogService));
        _controllerCatalog = Patriot63ControllerCatalog.Create();
        _refindAssetsDirectory = string.IsNullOrWhiteSpace(refindAssetsDirectory)
            ? throw new ArgumentException("A rEFInd asset directory is required.", nameof(refindAssetsDirectory))
            : refindAssetsDirectory;
        _upstreamCommit = string.IsNullOrWhiteSpace(upstreamCommit)
            ? throw new ArgumentException("A pinned upstream commit is required.", nameof(upstreamCommit))
            : upstreamCommit;

        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsScanning);
        LoadProfilesCommand = new AsyncRelayCommand(LoadProfilesAsync, () => !IsProfileBusy);
        SaveProfileCommand = new AsyncRelayCommand(SaveProfileAsync, () => !IsProfileBusy);
        ApplySelectedProfileCommand = new RelayCommand(ApplySelectedProfile, () => SelectedProfile is not null);
        NewProfileCommand = new RelayCommand(CreateNewProfile, () => !IsProfileBusy);
        DuplicateProfileCommand = new AsyncRelayCommand(DuplicateProfileAsync, () => !IsProfileBusy && SelectedProfile is not null);
        DeleteProfileCommand = new AsyncRelayCommand(DeleteProfileAsync, () => !IsProfileBusy && SelectedProfile is not null);
        ImportProfileCommand = new AsyncRelayCommand(ImportProfileAsync, () => !IsProfileBusy);
        ExportProfileCommand = new AsyncRelayCommand(ExportProfileAsync, () => !IsProfileBusy && SelectedProfile is not null);
        GenerateConfigCommand = new RelayCommand(GenerateConfig, () => !IsProfileBusy);
        ExportConfigCommand = new RelayCommand(ExportGeneratedConfig, () =>
            !IsProfileBusy && !string.IsNullOrWhiteSpace(GeneratedConfigText));
        SelectEfiBinaryCommand = new RelayCommand(SelectEfiBinary, () => !IsPackageBusy);
        BuildPackageCommand = new AsyncRelayCommand(BuildPackageAsync, () =>
            !IsPackageBusy && !IsProfileBusy && !string.IsNullOrWhiteSpace(EfiBinaryPath));
        ImportUefiDiagnosticsCommand = new RelayCommand(ImportUefiDiagnostics);

        ApplyProfileToEditor(BootProfile.CreateDefault());
        GenerateConfig();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AsyncRelayCommand ScanCommand { get; }
    public AsyncRelayCommand LoadProfilesCommand { get; }
    public AsyncRelayCommand SaveProfileCommand { get; }
    public RelayCommand ApplySelectedProfileCommand { get; }
    public RelayCommand NewProfileCommand { get; }
    public AsyncRelayCommand DuplicateProfileCommand { get; }
    public AsyncRelayCommand DeleteProfileCommand { get; }
    public AsyncRelayCommand ImportProfileCommand { get; }
    public AsyncRelayCommand ExportProfileCommand { get; }
    public RelayCommand GenerateConfigCommand { get; }
    public RelayCommand ExportConfigCommand { get; }
    public RelayCommand SelectEfiBinaryCommand { get; }
    public AsyncRelayCommand BuildPackageCommand { get; }
    public RelayCommand ImportUefiDiagnosticsCommand { get; }

    public ObservableCollection<CompatibilityIssueItem> Issues { get; } = [];
    public ObservableCollection<UefiDiagnosticFinding> DiagnosticFindings { get; } = [];
    public ObservableCollection<string> ControllerChoices { get; } = ["Xbox Controller", "8BitDo Ultimate 2 (Patriot 6.3 reference)", "GameSir Controller", "Sony PlayStation Controller", "Inny kontroler"];
    public ObservableCollection<BootProfile> Profiles { get; } = [];
    public IReadOnlyList<string> ThemeOptions { get; } = ["default", "snowy"];
    public IReadOnlyList<PatriotSettingOption<PatriotControllerMode>> PatriotControllerModeOptions { get; } =
    [
        new("OFF — wyłączony", PatriotControllerMode.Disabled),
        new("F1 — synchroniczny 3 ms", PatriotControllerMode.Sync3Ms),
        new("F2 — synchroniczny 3 ms + LED", PatriotControllerMode.Sync3MsWithLed),
        new("F3 — synchroniczny 25 ms + LED", PatriotControllerMode.Sync25MsWithLed),
        new("F4 — synchroniczny 100 ms + LED", PatriotControllerMode.Sync100MsWithLed),
        new("F5 — asynchroniczny", PatriotControllerMode.Async),
        new("F6 — asynchroniczny + LED", PatriotControllerMode.AsyncWithLed)
    ];
    public IReadOnlyList<PatriotSettingOption<PatriotBootDisplayMode>> PatriotBootDisplayOptions { get; } =
    [
        new("Automatyka firmware", PatriotBootDisplayMode.FirmwareDefault),
        new("Monitor DisplayPort", PatriotBootDisplayMode.MonitorDisplayPort),
        new("Telewizor HDMI Full HD", PatriotBootDisplayMode.TelevisionFullHd),
        new("Telewizor HDMI 4K", PatriotBootDisplayMode.TelevisionUhd)
    ];
    public IReadOnlyList<PatriotSettingOption<PatriotTimeoutPreset>> PatriotTimeoutOptions { get; } =
    [
        new("Timeout z refind.conf", PatriotTimeoutPreset.UseRefindConfig),
        new("5 sekund", PatriotTimeoutPreset.FiveSeconds),
        new("10 sekund", PatriotTimeoutPreset.TenSeconds),
        new("20 sekund", PatriotTimeoutPreset.TwentySeconds),
        new("30 sekund", PatriotTimeoutPreset.ThirtySeconds),
        new("60 sekund", PatriotTimeoutPreset.SixtySeconds)
    ];
    public PatriotControllerMode SelectedPatriotControllerMode { get => _selectedPatriotControllerMode; set => SetProperty(ref _selectedPatriotControllerMode, value); }
    public PatriotBootDisplayMode SelectedPatriotBootDisplay { get => _selectedPatriotBootDisplay; set => SetProperty(ref _selectedPatriotBootDisplay, value); }
    public PatriotTimeoutPreset SelectedPatriotTimeoutPreset { get => _selectedPatriotTimeoutPreset; set => SetProperty(ref _selectedPatriotTimeoutPreset, value); }
    public bool PatriotControllerLogging { get => _patriotControllerLogging; set => SetProperty(ref _patriotControllerLogging, value); }
    public bool PatriotTelevisionUhd { get => _patriotTelevisionUhd; set => SetProperty(ref _patriotTelevisionUhd, value); }
    public bool PatriotAutoSwitchDisplay { get => _patriotAutoSwitchDisplay; set => SetProperty(ref _patriotAutoSwitchDisplay, value); }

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

    public bool IsProfileBusy
    {
        get => _isProfileBusy;
        private set
        {
            if (SetProperty(ref _isProfileBusy, value))
            {
                LoadProfilesCommand.NotifyCanExecuteChanged();
                SaveProfileCommand.NotifyCanExecuteChanged();
                GenerateConfigCommand.NotifyCanExecuteChanged();
                ExportConfigCommand.NotifyCanExecuteChanged();
                NewProfileCommand.NotifyCanExecuteChanged();
                DuplicateProfileCommand.NotifyCanExecuteChanged();
                DeleteProfileCommand.NotifyCanExecuteChanged();
                ImportProfileCommand.NotifyCanExecuteChanged();
                ExportProfileCommand.NotifyCanExecuteChanged();
                BuildPackageCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public bool IsPackageBusy
    {
        get => _isPackageBusy;
        private set
        {
            if (SetProperty(ref _isPackageBusy, value))
            {
                SelectEfiBinaryCommand.NotifyCanExecuteChanged();
                BuildPackageCommand.NotifyCanExecuteChanged();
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
    public string ControllerAssessment { get => _controllerAssessment; private set => SetProperty(ref _controllerAssessment, value); }
    public string SelectedControllerChoice
    {
        get => _selectedControllerChoice;
        set
        {
            if (SetProperty(ref _selectedControllerChoice, value))
            {
                ControllerAssessment = value.StartsWith("8BitDo Ultimate 2", StringComparison.OrdinalIgnoreCase)
                    ? _controllerCatalog.Match("2DC8", "310B").Explanation
                    : ControllerCompatibilityCatalog.ManualSelection(value).Explanation;
            }
        }
    }
    public string UsbSummary { get => _usbSummary; private set => SetProperty(ref _usbSummary, value); }
    public string LastScanSummary { get => _lastScanSummary; private set => SetProperty(ref _lastScanSummary, value); }
    public string CompatibilitySummary { get => _compatibilitySummary; private set => SetProperty(ref _compatibilitySummary, value); }

    public string ProfileName { get => _profileName; set => SetProperty(ref _profileName, value); }
    public string TimeoutSecondsText { get => _timeoutSecondsText; set => SetProperty(ref _timeoutSecondsText, value); }
    public string ThemeId { get => _themeId; set => SetProperty(ref _themeId, value); }
    public string DefaultSelection { get => _defaultSelection; set => SetProperty(ref _defaultSelection, value); }
    public string ProfileNotes { get => _profileNotes; set => SetProperty(ref _profileNotes, value); }
    public bool ShowToolsMenu { get => _showToolsMenu; set => SetProperty(ref _showToolsMenu, value); }
    public bool ScanInternal { get => _scanInternal; set => SetProperty(ref _scanInternal, value); }
    public bool ScanExternal { get => _scanExternal; set => SetProperty(ref _scanExternal, value); }
    public bool ScanOptical { get => _scanOptical; set => SetProperty(ref _scanOptical, value); }

    public BootProfile? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (SetProperty(ref _selectedProfile, value))
            {
                ApplySelectedProfileCommand.NotifyCanExecuteChanged();
                DuplicateProfileCommand.NotifyCanExecuteChanged();
                DeleteProfileCommand.NotifyCanExecuteChanged();
                ExportProfileCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string GeneratedConfigText
    {
        get => _generatedConfigText;
        private set
        {
            if (SetProperty(ref _generatedConfigText, value))
            {
                ExportConfigCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string ProfileStatusText
    {
        get => _profileStatusText;
        private set => SetProperty(ref _profileStatusText, value);
    }

    public string EfiBinaryPath
    {
        get => _efiBinaryPath;
        private set
        {
            if (SetProperty(ref _efiBinaryPath, value))
            {
                BuildPackageCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string PackageStatusText
    {
        get => _packageStatusText;
        private set => SetProperty(ref _packageStatusText, value);
    }

    public string PackageSha256Text
    {
        get => _packageSha256Text;
        private set => SetProperty(ref _packageSha256Text, value);
    }

    public string DiagnosticSummary { get => _diagnosticSummary; private set => SetProperty(ref _diagnosticSummary, value); }
    public string DiagnosticSource { get => _diagnosticSource; private set => SetProperty(ref _diagnosticSource, value); }
    public string DiagnosticRecommendedMode { get => _diagnosticRecommendedMode; private set => SetProperty(ref _diagnosticRecommendedMode, value); }
    public string DiagnosticModeSummary { get => _diagnosticModeSummary; private set => SetProperty(ref _diagnosticModeSummary, value); }
    public string DiagnosticDisplaySummary { get => _diagnosticDisplaySummary; private set => SetProperty(ref _diagnosticDisplaySummary, value); }
    public string DiagnosticEvidenceText { get => _diagnosticEvidenceText; private set => SetProperty(ref _diagnosticEvidenceText, value); }

    private async Task ScanAsync()
    {
        IsScanning = true;
        StatusText = "Skanowanie sprzętu…";

        try
        {
            var snapshot = await _hardwareProbe.CaptureAsync();
            _latestWindowsSnapshot = snapshot;
            var assessment = _preflightValidator.Assess(snapshot);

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
                : string.Join(Environment.NewLine, snapshot.Displays.Select(item =>
                    $"{item.Name} • {item.ConnectionType ?? "połączenie nieznane"} • {(item.IsActive == true ? "aktywny" : item.IsActive == false ? "nieaktywny" : "stan nieznany")}" +
                    (item.Manufacturer is not null || item.ProductCode is not null ? $" • EDID {item.Manufacturer ?? "?"}:{item.ProductCode ?? "?"}" : string.Empty)));

            ControllerChoices.Clear();
            foreach (var choice in new[] { "Xbox Controller", "8BitDo Controller", "GameSir Controller", "Sony PlayStation Controller", "Inny kontroler" })
                ControllerChoices.Add(choice);
            var detectedControllerChoices = snapshot.Controllers
                .Select((item, index) => new
                {
                    Item = item,
                    Label = $"{item.Name} ({item.ConnectionType})" +
                        (item.VendorId is not null && item.ProductId is not null
                            ? $" [VID_{item.VendorId}&PID_{item.ProductId}]"
                            : string.Empty) +
                        $" — urządzenie {index + 1}"
                })
                .ToArray();
            foreach (var detected in detectedControllerChoices)
                ControllerChoices.Add(detected.Label);
            if (string.IsNullOrWhiteSpace(SelectedControllerChoice) && detectedControllerChoices.Length > 0)
                SelectedControllerChoice = detectedControllerChoices[0].Label;

            ControllerSummary = snapshot.Controllers.Count == 0
                ? "Nie wykryto znanego kontrolera"
                : string.Join(Environment.NewLine, detectedControllerChoices.Select(detected =>
                {
                    var item = detected.Item;
                    var identity = item.VendorId is not null && item.ProductId is not null
                        ? $" VID:{item.VendorId} PID:{item.ProductId}"
                        : " VID/PID: brak danych";
                    var match = _controllerCatalog.Match(item.VendorId, item.ProductId);
                    return $"{detected.Label}{identity}{Environment.NewLine}PnP: {item.DeviceId ?? "brak identyfikatora"}{Environment.NewLine}UEFI: {match.Status} ({match.Evidence}){Environment.NewLine}{match.Explanation}";
                }));
            if (detectedControllerChoices.Length > 0)
            {
                var firstController = detectedControllerChoices[0].Item;
                ControllerAssessment = _controllerCatalog.Match(firstController.VendorId, firstController.ProductId).Explanation;
            }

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

    private async Task LoadProfilesAsync()
    {
        IsProfileBusy = true;
        try
        {
            await RefreshProfilesAsync();
            ProfileStatusText = Profiles.Count == 0
                ? "Brak zapisanych profili. Bieżące ustawienia możesz zapisać jako nowy profil."
                : $"Wczytano {Profiles.Count} zapisanych profili.";
        }
        catch (Exception exception)
        {
            ProfileStatusText = $"Nie udało się wczytać profili: {exception.Message}";
        }
        finally
        {
            IsProfileBusy = false;
        }
    }

    private async Task SaveProfileAsync()
    {
        IsProfileBusy = true;
        try
        {
            if (!TryBuildProfile(out var profile, out var error))
            {
                ProfileStatusText = error;
                return;
            }

            await _profileRepository.SaveAsync(profile);
            await RefreshProfilesAsync(profile.Id);
            ProfileStatusText = $"Zapisano profil „{profile.Name}” lokalnie.";
        }
        catch (Exception exception)
        {
            ProfileStatusText = $"Nie udało się zapisać profilu: {exception.Message}";
        }
        finally
        {
            IsProfileBusy = false;
        }
    }

    private async Task RefreshProfilesAsync(Guid? selectedId = null)
    {
        var profiles = await _profileRepository.GetAllAsync();
        Profiles.Clear();
        foreach (var profile in profiles)
        {
            Profiles.Add(profile);
        }

        SelectedProfile = selectedId is Guid id
            ? Profiles.FirstOrDefault(profile => profile.Id == id)
            : Profiles.FirstOrDefault();
    }

    private void ApplySelectedProfile()
    {
        if (SelectedProfile is null)
        {
            return;
        }

        ApplyProfileToEditor(SelectedProfile);
        GenerateConfig();
        ProfileStatusText = $"Załadowano ustawienia profilu „{SelectedProfile.Name}” do edytora.";
    }

    private void CreateNewProfile()
    {
        SelectedProfile = null;
        ApplyProfileToEditor(BootProfile.CreateDefault("New profile"));
        GenerateConfig();
        ProfileStatusText = "Nowy profil. Zapis utworzy osobny plik i nie nadpisze istniejącego profilu.";
    }

    private async Task DuplicateProfileAsync()
    {
        var sourceProfile = SelectedProfile;
        if (sourceProfile is null)
        {
            return;
        }

        IsProfileBusy = true;
        try
        {
            var suffix = " (kopia)";
            var baseName = sourceProfile.Name;
            if (baseName.Length + suffix.Length > 80)
            {
                baseName = baseName[..(80 - suffix.Length)].TrimEnd();
            }

            var duplicate = sourceProfile with
            {
                Id = Guid.NewGuid(),
                Name = baseName + suffix,
                CreatedAtUtc = DateTimeOffset.UtcNow
            };

            await _profileRepository.SaveAsync(duplicate);
            await RefreshProfilesAsync(duplicate.Id);
            ApplyProfileToEditor(duplicate);
            ProfileStatusText = $"Utworzono kopię zapisanego profilu „{duplicate.Name}”. Oryginał pozostał bez zmian.";
        }
        catch (Exception exception)
        {
            ProfileStatusText = $"Nie udało się skopiować profilu: {exception.Message}";
        }
        finally
        {
            IsProfileBusy = false;
        }
    }

    private async Task DeleteProfileAsync()
    {
        var profile = SelectedProfile;
        if (profile is null || !_profileFileDialogService.ConfirmProfileDeletion(profile.Name))
        {
            return;
        }

        IsProfileBusy = true;
        try
        {
            await _profileRepository.DeleteAsync(profile.Id);
            await RefreshProfilesAsync();
            if (SelectedProfile is not null)
            {
                ApplyProfileToEditor(SelectedProfile);
                GenerateConfig();
            }
            else
            {
                ApplyProfileToEditor(BootProfile.CreateDefault("Default profile"));
                GenerateConfig();
            }

            ProfileStatusText = $"Usunięto lokalny profil „{profile.Name}”.";
        }
        catch (Exception exception)
        {
            ProfileStatusText = $"Nie udało się usunąć profilu: {exception.Message}";
        }
        finally
        {
            IsProfileBusy = false;
        }
    }

    private async Task ImportProfileAsync()
    {
        var sourcePath = _profileFileDialogService.SelectProfileToImport();
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return;
        }

        IsProfileBusy = true;
        try
        {
            var imported = await _profileRepository.ImportAsync(sourcePath);
            await RefreshProfilesAsync(imported.Id);
            ApplyProfileToEditor(imported);
            GenerateConfig();
            ProfileStatusText = $"Zaimportowano profil „{imported.Name}” jako nową lokalną kopię.";
        }
        catch (Exception exception)
        {
            ProfileStatusText = $"Nie udało się zaimportować profilu: {exception.Message}";
        }
        finally
        {
            IsProfileBusy = false;
        }
    }

    private async Task ExportProfileAsync()
    {
        var profile = SelectedProfile;
        if (profile is null)
        {
            return;
        }

        var safeName = string.Concat(profile.Name.Select(character =>
            char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-')).Trim('-');
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "refind-profile";
        }

        var destinationPath = _profileFileDialogService.SelectProfileExportDestination($"{safeName}.json");
        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            return;
        }

        IsProfileBusy = true;
        try
        {
            await _profileRepository.ExportAsync(profile, destinationPath);
            ProfileStatusText = $"Wyeksportowano zapisany profil „{profile.Name}” do pliku JSON: {destinationPath}";
        }
        catch (Exception exception)
        {
            ProfileStatusText = $"Nie udało się wyeksportować profilu: {exception.Message}";
        }
        finally
        {
            IsProfileBusy = false;
        }
    }

    private void ApplyProfileToEditor(BootProfile profile)
    {
        ProfileName = profile.Name;
        TimeoutSecondsText = profile.TimeoutSeconds.ToString(CultureInfo.InvariantCulture);
        ThemeId = profile.ThemeId;
        DefaultSelection = profile.DefaultSelection;
        ProfileNotes = profile.Notes;
        ShowToolsMenu = profile.ShowToolsMenu;
        ScanInternal = profile.ScanInternal;
        ScanExternal = profile.ScanExternal;
        ScanOptical = profile.ScanOptical;
        SelectedControllerChoice = profile.SelectedControllerName;
        var patriot = profile.Patriot63 ?? Patriot63Settings.CreateDefault();
        SelectedPatriotControllerMode = patriot.ControllerMode;
        SelectedPatriotBootDisplay = patriot.BootDisplay;
        SelectedPatriotTimeoutPreset = patriot.TimeoutPreset;
        PatriotControllerLogging = patriot.ControllerLogging;
        PatriotTelevisionUhd = patriot.TelevisionUhd;
        PatriotAutoSwitchDisplay = patriot.AutoSwitchDisplayOnControllerActivity;
    }

    private bool TryBuildProfile(out BootProfile profile, out string error)
    {
        profile = BootProfile.CreateDefault();
        error = string.Empty;

        if (!int.TryParse(TimeoutSecondsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var timeout))
        {
            error = "Timeout musi być liczbą całkowitą od 0 do 60.";
            return false;
        }

        profile = new BootProfile(
            SelectedProfile?.Id ?? Guid.NewGuid(),
            ProfileName.Trim(),
            SelectedProfile?.CreatedAtUtc ?? DateTimeOffset.UtcNow,
            timeout,
            ShowToolsMenu,
            ThemeId.Trim(),
            ProfileNotes,
            DefaultSelection.Trim(),
            ScanInternal,
            ScanExternal,
            ScanOptical,
            SelectedControllerChoice.Trim(),
            new Patriot63Settings(
                SelectedPatriotControllerMode,
                SelectedPatriotTimeoutPreset,
                PatriotControllerLogging,
                PatriotTelevisionUhd,
                SelectedPatriotBootDisplay,
                PatriotAutoSwitchDisplay));

        var validation = _profileValidator.Validate(profile);
        if (!validation.IsValid)
        {
            error = string.Join(" ", validation.Issues.Select(issue => issue.Message));
            return false;
        }

        return true;
    }

    private void GenerateConfig()
    {
        if (!TryBuildProfile(out var profile, out var error))
        {
            GeneratedConfigText = string.Empty;
            ProfileStatusText = error;
            return;
        }

        try
        {
            GeneratedConfigText = _configGenerator.Generate(profile);
            ProfileStatusText = "Podgląd refind.conf wygenerowany. Plik nie został jeszcze nigdzie zapisany.";
        }
        catch (Exception exception)
        {
            GeneratedConfigText = string.Empty;
            ProfileStatusText = $"Nie udało się wygenerować konfiguracji: {exception.Message}";
        }
    }

    private void ExportGeneratedConfig()
    {
        if (string.IsNullOrWhiteSpace(GeneratedConfigText))
        {
            return;
        }

        try
        {
            var saved = _fileExportDialog.SaveTextFile("refind.conf", GeneratedConfigText);
            ProfileStatusText = saved
                ? "Wyeksportowano refind.conf. To sam plik konfiguracyjny — nie jest to gotowy pakiet EFI."
                : "Eksport anulowano.";
        }
        catch (Exception exception)
        {
            ProfileStatusText = $"Nie udało się zapisać refind.conf: {exception.Message}";
        }
    }

    private void SelectEfiBinary()
    {
        var selectedPath = _efiPackageDialogService.SelectEfiBinary();
        if (string.IsNullOrWhiteSpace(selectedPath))
        {
            return;
        }

        EfiBinaryPath = selectedPath;
        PackageStatusText = "Plik wybrany. Przed spakowaniem zostanie sprawdzony nagłówek PE32+, architektura x86-64 i sekcja SBAT.";
        PackageSha256Text = string.Empty;
    }

    private void ImportUefiDiagnostics()
    {
        var archivePath = FindLatestPatriotArchive();
        if (archivePath is not null)
        {
            var modified = File.GetLastWriteTime(archivePath).ToString("g", CultureInfo.CurrentCulture);
            var choice = MessageBox.Show(
                $"Znaleziono najnowszy raport Patriot 6.3:{Environment.NewLine}{Path.GetFileName(archivePath)}{Environment.NewLine}Zmodyfikowano: {modified}{Environment.NewLine}{Environment.NewLine}Zaimportować i porównać z ostatnim skanem Windows?",
                "Automatyczne wykrywanie raportu UEFI",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (choice == MessageBoxResult.Yes)
            {
                // Use the newest export found in the standard Windows folders.
            }
            else if (choice == MessageBoxResult.No)
            {
                archivePath = SelectPatriotArchive();
            }
            else
            {
                return;
            }
        }
        else
        {
            archivePath = SelectPatriotArchive();
        }

        if (string.IsNullOrWhiteSpace(archivePath))
            return;

        try
        {
            var report = _diagnosticParser.ParseArchive(archivePath);
            DiagnosticFindings.Clear();
            foreach (var finding in report.Findings)
                DiagnosticFindings.Add(finding);

            DiagnosticSource = $"Źródło: {report.SourceFile} • zdarzenia kontrolera: {report.TraceEvents}";
            DiagnosticRecommendedMode = report.RecommendedControllerMode is null
                ? "Brak trybu z poprawnymi pakietami — potrzebny kolejny test."
                : $"Rekomendowany tryb z tej sesji: {report.RecommendedControllerMode}";
            DiagnosticModeSummary = report.ModeResults.Count == 0
                ? "Brak zakończonych prób F1–F6 w logu."
                : string.Join(Environment.NewLine, report.ModeResults.Select(item => $"F{item.Mode}: {item.ValidPackets}/{item.Reads} poprawnych, błędy {item.Errors}, utracone {item.DroppedSamples} — {(item.Async ? "async" : "sync")}"));
            var windowsHasPatriotReceiver = _latestWindowsSnapshot is not null &&
                (_latestWindowsSnapshot.Controllers.Any(item =>
                     string.Equals(item.VendorId, "2DC8", StringComparison.OrdinalIgnoreCase) &&
                     item.ProductId is "310B" or "6013") ||
                 _latestWindowsSnapshot.UsbDevices.Any(item =>
                     string.Equals(item.VendorId, "2DC8", StringComparison.OrdinalIgnoreCase) &&
                     item.ProductId is "310B" or "6013"));
            if (windowsHasPatriotReceiver &&
                report.RecommendedControllerMode is { Length: 2 } recommended &&
                recommended[0] == 'F' &&
                int.TryParse(recommended[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var modeNumber) &&
                modeNumber is >= 1 and <= 6)
            {
                SelectedPatriotControllerMode = (PatriotControllerMode)modeNumber;
            }

            var displayCorrelation = _displayAnalyzer.Analyze(_latestWindowsSnapshot, report);
            if (displayCorrelation.CanRecommendAutoSwitch)
            {
                SelectedPatriotBootDisplay = PatriotBootDisplayMode.MonitorDisplayPort;
                PatriotAutoSwitchDisplay = true;
            }
            if (displayCorrelation.TelevisionUhdRecommendation is bool televisionUhd)
                PatriotTelevisionUhd = televisionUhd;

            var displayLines = new List<string>
            {
                $"Windows: {displayCorrelation.WindowsDisplayCount} ekranów • UEFI EDID: {displayCorrelation.UefiEdidCount} • GOP: {displayCorrelation.GopHandleCount}",
                $"Odrębny bufor GOP: {(displayCorrelation.HasSeparateGopBuffer ? "tak" : "niepotwierdzony")} • kopiowanie obrazu: {(displayCorrelation.MirrorBlitObserved ? "zaobserwowano" : "niepotwierdzone")}",
                $"Wynik doboru: odbiornik 8BitDo w Windows={(windowsHasPatriotReceiver ? "wykryty" : "niepotwierdzony")}; dopasowane ekrany {displayCorrelation.MatchedWindowsDisplayCount}; DP={displayCorrelation.HasDisplayPort}; HDMI={displayCorrelation.HasHdmi}; UHD={displayCorrelation.HasUhdMode}."
            };
            displayLines.AddRange(displayCorrelation.Matches.Select(item => $"{item.UefiIdentity} → {item.WindowsMatch}. {item.Evidence}"));
            displayLines.AddRange(displayCorrelation.Recommendations);
            DiagnosticDisplaySummary = string.Join(Environment.NewLine, displayLines);
            DiagnosticSummary = report.Summary;
            DiagnosticEvidenceText = report.Evidence.Count == 0
                ? "Brak rozpoznanych wpisów licznikowych. Dostępny log może zawierać tylko raport GOP/EDID."
                : string.Join(Environment.NewLine, report.Evidence);
            StatusText = "Zaimportowano diagnostykę UEFI. Sugestie nie instalują ani nie zmieniają sterowników.";
        }
        catch (Exception exception)
        {
            DiagnosticFindings.Clear();
            DiagnosticSummary = $"Nie udało się odczytać archiwum: {exception.Message}";
            DiagnosticSource = string.Empty;
            DiagnosticRecommendedMode = "Nie udało się wyznaczyć trybu.";
            DiagnosticModeSummary = string.Empty;
            DiagnosticDisplaySummary = "Nie udało się przeanalizować raportu ekranów.";
            DiagnosticEvidenceText = string.Empty;
        }
    }

    private static string? SelectPatriotArchive()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Wybierz archiwum diagnostyczne Patriot 6.3",
            Filter = "Archiwum logów Patriot (*.zip)|*.zip|Wszystkie pliki (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private static string? FindLatestPatriotArchive()
    {
        var directories = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);

        try
        {
            return directories
                .SelectMany(directory => Directory.EnumerateFiles(directory, "Patriot-log-*.zip", SearchOption.TopDirectoryOnly))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task BuildPackageAsync()
    {
        if (!TryBuildProfile(out var profile, out var error))
        {
            PackageStatusText = error;
            return;
        }

        if (string.IsNullOrWhiteSpace(EfiBinaryPath))
        {
            SelectEfiBinary();
            if (string.IsNullOrWhiteSpace(EfiBinaryPath))
            {
                PackageStatusText = "Nie wybrano pliku EFI.";
                return;
            }
        }

        var safeProfileName = string.Concat(profile.Name.Select(character =>
            char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '-')).Trim('-');
        if (string.IsNullOrWhiteSpace(safeProfileName))
        {
            safeProfileName = "profile";
        }

        var outputPath = _efiPackageDialogService.SelectZipDestination($"rEFInd-{safeProfileName}.zip");
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            PackageStatusText = "Eksport pakietu anulowano.";
            return;
        }

        IsPackageBusy = true;
        PackageStatusText = "Walidacja obrazu EFI i budowanie pakietu ZIP…";
        PackageSha256Text = string.Empty;

        try
        {
            var result = await _efiPackageBuilder.BuildAsync(new EfiPackageRequest(
                EfiBinaryPath,
                outputPath,
                _refindAssetsDirectory,
                _upstreamCommit,
                profile));

            PackageSha256Text = result.PackageSha256;
            var sbatStatus = result.HasSbatSection ? "SBAT obecny" : "brak sekcji SBAT";
            PackageStatusText =
                $"Pakiet zapisany: {result.OutputZipPath}{Environment.NewLine}" +
                $"Pliki: {result.IncludedFileCount} • EFI SHA-256: {result.EfiSha256}{Environment.NewLine}" +
                $"{sbatStatus} • podpis EFI: niezweryfikowany • instalacja: niewykonana.";
        }
        catch (Exception exception)
        {
            PackageStatusText = $"Nie udało się utworzyć pakietu: {exception.Message}";
        }
        finally
        {
            IsPackageBusy = false;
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

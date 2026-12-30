using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using RefindBuilder.App.Services;
using RefindBuilder.App.ViewModels;
using RefindBuilder.Core.Services;
using RefindBuilder.Infrastructure.Services;

namespace RefindBuilder.App;

public partial class App : Application
{
    private bool _startupCompleted;

    private static bool IsSmokeTest => string.Equals(
        Environment.GetEnvironmentVariable("REFINDBUILDER_SMOKE_TEST"),
        "1",
        StringComparison.Ordinal);

    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "rEFIndBuilder",
        "Logs",
        "startup.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        try
        {
            base.OnStartup(e);

            if (IsSmokeTest)
            {
                VerifyThemeResources();
            }

            var profileValidator = new BootProfileValidator();
            IHardwareProbe hardwareProbe = new WindowsHardwareProbe();
            IProfileRepository profileRepository = new JsonProfileRepository(profileValidator);
            IProfileFileDialogService profileFileDialogService = new WpfProfileFileDialogService();
            var preflightValidator = new PreflightValidator();
            var configGenerator = new RefindConfigGenerator(profileValidator);
            ITextFileExportDialog fileExportDialog = new WpfTextFileExportDialog();

            var refindAssetsDirectory = Path.Combine(AppContext.BaseDirectory, "refind-assets");
            var upstreamCommit = RefindAssetMetadata.ReadUpstreamCommit(refindAssetsDirectory);
            IEfiPackageBuilder efiPackageBuilder = new EfiPackageBuilder(configGenerator);
            IEfiPackageDialogService efiPackageDialogService = new WpfEfiPackageDialogService();

            var viewModel = new DashboardViewModel(
                hardwareProbe,
                preflightValidator,
                profileRepository,
                profileFileDialogService,
                profileValidator,
                configGenerator,
                fileExportDialog,
                efiPackageBuilder,
                efiPackageDialogService,
                refindAssetsDirectory,
                upstreamCommit);

            var window = new MainWindow
            {
                DataContext = viewModel
            };

            MainWindow = window;
            // A successful process start is not enough: WPF can report binding failures
            // while controls attach to the view model and the first layout is built.
            using var bindingErrorCapture = IsSmokeTest ? new WpfBindingErrorCapture() : null;

            window.Show();
            viewModel.LoadProfilesCommand.Execute(null);
            bindingErrorCapture?.Verify(window);
            _startupCompleted = true;
        }
        catch (Exception exception)
        {
            if (IsSmokeTest)
            {
                WriteStartupLog(exception);
            }
            else
            {
                ShowStartupError(exception);
            }

            Shutdown(-1);
        }
    }

    private void VerifyThemeResources()
    {
        AssertThemeBrush(SystemColors.WindowBrushKey, Color.FromRgb(0x22, 0x28, 0x34));
        AssertThemeBrush(SystemColors.WindowTextBrushKey, Color.FromRgb(0xF1, 0xF3, 0xF8));
        AssertThemeBrush(SystemColors.ControlBrushKey, Color.FromRgb(0x1A, 0x1E, 0x26));
        AssertThemeBrush(SystemColors.ControlTextBrushKey, Color.FromRgb(0xF1, 0xF3, 0xF8));
        AssertThemeBrush(SystemColors.HighlightBrushKey, Color.FromRgb(0x34, 0x3D, 0x55));
        AssertThemeBrush(SystemColors.HighlightTextBrushKey, Color.FromRgb(0xFF, 0xFF, 0xFF));

        foreach (var targetType in new[]
        {
            typeof(TextBlock), typeof(Label), typeof(Button), typeof(TextBox),
            typeof(ComboBox), typeof(ComboBoxItem), typeof(CheckBox),
            typeof(RadioButton), typeof(ToolTip)
        })
        {
            if (Resources[targetType] is not Style)
            {
                throw new InvalidOperationException(
                    $"The dark-theme style for {targetType.Name} was not loaded.");
            }
        }
    }

    private void AssertThemeBrush(object resourceKey, Color expectedColor)
    {
        if (Resources[resourceKey] is not SolidColorBrush brush || brush.Color != expectedColor)
        {
            throw new InvalidOperationException(
                $"The dark-theme resource {resourceKey} is missing or has an unexpected color.");
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteStartupLog(e.Exception);

        // Startup failures must terminate the process. In smoke-test mode this also
        // prevents a modal dialog from making a broken build look like a live app.
        if (IsSmokeTest || !_startupCompleted)
        {
            e.Handled = true;
            Shutdown(-1);
            return;
        }

        MessageBox.Show(
            $"Aplikacja napotkała nieobsłużony błąd. Szczegóły zapisano w pliku:\n{LogPath}\n\n{e.Exception.Message}",
            "rEFInd Builder — błąd",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void ShowStartupError(Exception exception)
    {
        WriteStartupLog(exception);
        MessageBox.Show(
            $"Nie udało się uruchomić rEFInd Builder. Szczegóły zapisano w pliku:\n{LogPath}\n\n{exception}",
            "rEFInd Builder — błąd uruchamiania",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private sealed class WpfBindingErrorCapture : IDisposable
    {
        private readonly TraceSource _source = PresentationTraceSources.DataBindingSource;
        private readonly SourceLevels _previousLevel;
        private readonly StringWriter _trace = new();
        private readonly TextWriterTraceListener _listener;

        public WpfBindingErrorCapture()
        {
            _previousLevel = _source.Switch.Level;
            _listener = new TextWriterTraceListener(_trace);
            _source.Listeners.Add(_listener);
            _source.Switch.Level = SourceLevels.Error;
        }

        public void Verify(Window window)
        {
            // Force the initial visual tree to measure and arrange so bindings are evaluated.
            window.UpdateLayout();
            _listener.Flush();

            var errors = _trace.ToString();
            if (!string.IsNullOrWhiteSpace(errors))
            {
                throw new InvalidOperationException(
                    $"WPF binding errors were detected during startup:{Environment.NewLine}{errors}");
            }
        }

        public void Dispose()
        {
            _source.Listeners.Remove(_listener);
            _source.Switch.Level = _previousLevel;
            _listener.Dispose();
            _trace.Dispose();
        }
    }

    private static void WriteStartupLog(Exception exception)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(
                LogPath,
                $"[{DateTimeOffset.Now:O}] {exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never prevent the application from reporting the original error.
        }
    }
}

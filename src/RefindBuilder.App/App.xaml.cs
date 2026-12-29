using System.IO;
using System.Windows;
using System.Windows.Threading;
using RefindBuilder.App.Services;
using RefindBuilder.App.ViewModels;
using RefindBuilder.Core.Services;
using RefindBuilder.Infrastructure.Services;

namespace RefindBuilder.App;

public partial class App : Application
{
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
            window.Show();
            viewModel.LoadProfilesCommand.Execute(null);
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

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteStartupLog(e.Exception);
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

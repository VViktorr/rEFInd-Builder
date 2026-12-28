using System.IO;
using System.Windows;
using RefindBuilder.App.Services;
using RefindBuilder.App.ViewModels;
using RefindBuilder.Core.Services;
using RefindBuilder.Infrastructure.Services;

namespace RefindBuilder.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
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
}

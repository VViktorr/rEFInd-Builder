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
        var preflightValidator = new PreflightValidator();
        var configGenerator = new RefindConfigGenerator(profileValidator);
        ITextFileExportDialog fileExportDialog = new WpfTextFileExportDialog();

        var viewModel = new DashboardViewModel(
            hardwareProbe,
            preflightValidator,
            profileRepository,
            profileValidator,
            configGenerator,
            fileExportDialog);

        var window = new MainWindow
        {
            DataContext = viewModel
        };

        MainWindow = window;
        window.Show();
        viewModel.LoadProfilesCommand.Execute(null);
    }
}

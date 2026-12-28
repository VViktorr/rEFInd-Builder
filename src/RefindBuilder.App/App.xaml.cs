using System.Windows;
using RefindBuilder.App.ViewModels;
using RefindBuilder.App.Views;
using RefindBuilder.Core.Services;
using RefindBuilder.Infrastructure.Services;

namespace RefindBuilder.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        IHardwareProbe hardwareProbe = new WindowsHardwareProbe();
        var validator = new PreflightValidator();
        var viewModel = new DashboardViewModel(hardwareProbe, validator);

        var window = new MainWindow
        {
            DataContext = viewModel
        };

        MainWindow = window;
        window.Show();
    }
}

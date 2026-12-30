using System.Windows;

namespace RefindBuilder.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void NavigateOverview_Click(object sender, RoutedEventArgs e) => NavigateTo(OverviewSection);
    private void NavigateHardware_Click(object sender, RoutedEventArgs e) => NavigateTo(HardwareSection);
    private void NavigateProfiles_Click(object sender, RoutedEventArgs e) => NavigateTo(ProfilesSection);
    private void NavigatePackage_Click(object sender, RoutedEventArgs e) => NavigateTo(PackageSection);
    private void NavigateDiagnostics_Click(object sender, RoutedEventArgs e) => NavigateTo(DiagnosticsSection);

    private void NavigateTo(FrameworkElement section)
    {
        if (!IsLoaded)
        {
            return;
        }

        var position = section.TransformToAncestor(WorkspaceScrollViewer)
            .Transform(new Point(0, 0));
        WorkspaceScrollViewer.ScrollToVerticalOffset(
            WorkspaceScrollViewer.VerticalOffset + position.Y);
    }
}

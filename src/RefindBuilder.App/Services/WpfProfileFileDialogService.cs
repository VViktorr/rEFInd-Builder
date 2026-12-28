using System.Windows;
using Microsoft.Win32;

namespace RefindBuilder.App.Services;

public sealed class WpfProfileFileDialogService : IProfileFileDialogService
{
    public string? SelectProfileToImport()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importuj profil rEFInd",
            Filter = "Profile rEFInd (*.json)|*.json|Pliki JSON (*.json)|*.json",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SelectProfileExportDestination(string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Eksportuj profil rEFInd",
            FileName = suggestedFileName,
            DefaultExt = ".json",
            AddExtension = true,
            Filter = "Profil rEFInd (*.json)|*.json",
            OverwritePrompt = true,
            CheckPathExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public bool ConfirmProfileDeletion(string profileName)
    {
        var result = MessageBox.Show(
            $"Czy na pewno usunąć lokalny profil „{profileName}”? Tej operacji nie można cofnąć.",
            "Usuń profil rEFInd",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        return result == MessageBoxResult.Yes;
    }
}

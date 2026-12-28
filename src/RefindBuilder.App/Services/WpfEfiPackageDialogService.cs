using Microsoft.Win32;

namespace RefindBuilder.App.Services;

public sealed class WpfEfiPackageDialogService : IEfiPackageDialogService
{
    public string? SelectEfiBinary()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Wybierz plik rEFInd EFI x86-64",
            Filter = "Aplikacja EFI (*.efi)|*.efi|Wszystkie pliki (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SelectZipDestination(string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Zapisz pakiet rEFInd jako ZIP",
            FileName = suggestedFileName,
            DefaultExt = ".zip",
            AddExtension = true,
            Filter = "Archiwum ZIP (*.zip)|*.zip",
            OverwritePrompt = true,
            CheckPathExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}

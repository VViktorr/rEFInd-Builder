using System.IO;
using System.Text;
using Microsoft.Win32;

namespace RefindBuilder.App.Services;

public sealed class WpfTextFileExportDialog : ITextFileExportDialog
{
    public bool SaveTextFile(string suggestedFileName, string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var dialog = new SaveFileDialog
        {
            Title = "Zapisz konfigurację rEFInd",
            FileName = suggestedFileName,
            DefaultExt = ".conf",
            AddExtension = true,
            Filter = "Konfiguracja rEFInd (*.conf)|*.conf|Pliki tekstowe (*.txt)|*.txt",
            OverwritePrompt = true,
            CheckPathExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        File.WriteAllText(dialog.FileName, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return true;
    }
}

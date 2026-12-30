namespace RefindBuilder.App.Services;

public interface ITextFileExportDialog
{
    bool SaveTextFile(string suggestedFileName, string content);
}

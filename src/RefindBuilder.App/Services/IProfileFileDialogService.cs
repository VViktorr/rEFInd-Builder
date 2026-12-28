namespace RefindBuilder.App.Services;

public interface IProfileFileDialogService
{
    string? SelectProfileToImport();
    string? SelectProfileExportDestination(string suggestedFileName);
    bool ConfirmProfileDeletion(string profileName);
}

namespace RefindBuilder.App.Services;

public interface IEfiPackageDialogService
{
    string? SelectEfiBinary();
    string? SelectZipDestination(string suggestedFileName);
}

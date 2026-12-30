using System.IO;
using System.Text.Json;

namespace RefindBuilder.App.Services;

public static class RefindAssetMetadata
{
    public static string ReadUpstreamCommit(string assetsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsDirectory);

        var lockPath = Path.Combine(assetsDirectory, "refind.lock.json");
        if (!File.Exists(lockPath))
        {
            throw new FileNotFoundException(
                "Nie znaleziono refind.lock.json. Zbuduj aplikację z zainicjalizowanym submodułem rEFInd.",
                lockPath);
        }

        using var document = JsonDocument.Parse(File.ReadAllText(lockPath));
        var commit = document.RootElement
            .GetProperty("components")
            .GetProperty("refind")
            .GetProperty("commit")
            .GetString();

        if (string.IsNullOrWhiteSpace(commit) || commit.Length != 40 ||
            !commit.All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("refind.lock.json zawiera nieprawidłowy commit upstream.");
        }

        return commit.ToLowerInvariant();
    }
}

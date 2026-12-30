using System.Text.Json;
using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using RefindBuilder.Infrastructure.Services;
using Xunit;

namespace RefindBuilder.Infrastructure.Tests;

public sealed class JsonProfileRepositoryTests
{
    [Fact]
    public async Task SaveGetUpdateAndDelete_RoundTripsProfile()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var repository = new JsonProfileRepository(new BootProfileValidator(), directory);
            var profile = BootProfile.CreateDefault("Test profile");

            await repository.SaveAsync(profile);

            var loaded = await repository.GetAllAsync();
            var saved = Assert.Single(loaded);
            Assert.Equal(profile.Id, saved.Id);
            Assert.Equal("Test profile", saved.Name);

            var updated = saved with { TimeoutSeconds = 12 };
            await repository.SaveAsync(updated);

            var reloaded = Assert.Single(await repository.GetAllAsync());
            Assert.Equal(12, reloaded.TimeoutSeconds);

            await repository.DeleteAsync(profile.Id);

            Assert.Empty(await repository.GetAllAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportThenImport_PreservesSettingsAndCreatesNewIdentity()
    {
        var root = CreateTemporaryDirectory();
        var sourceDirectory = Path.Combine(root, "source");
        var importedDirectory = Path.Combine(root, "imported");
        Directory.CreateDirectory(sourceDirectory);
        Directory.CreateDirectory(importedDirectory);

        try
        {
            var validator = new BootProfileValidator();
            var sourceRepository = new JsonProfileRepository(validator, sourceDirectory);
            var targetRepository = new JsonProfileRepository(validator, importedDirectory);
            var sourceProfile = BootProfile.CreateDefault("Portable gaming profile") with
            {
                TimeoutSeconds = 9,
                ShowToolsMenu = false,
                ThemeId = "snowy",
                DefaultSelection = "Windows Boot Manager",
                ScanInternal = true,
                ScanExternal = false,
                ScanOptical = true,
                Notes = "Export and import test.",
                SelectedControllerName = "8BitDo Ultimate 2C"
            };

            var exportPath = Path.Combine(root, "portable-profile.json");
            await sourceRepository.ExportAsync(sourceProfile, exportPath);

            var imported = await targetRepository.ImportAsync(exportPath);

            Assert.NotEqual(sourceProfile.Id, imported.Id);
            Assert.NotEqual(sourceProfile.CreatedAtUtc, imported.CreatedAtUtc);
            Assert.Equal(sourceProfile.Name, imported.Name);
            Assert.Equal(sourceProfile.TimeoutSeconds, imported.TimeoutSeconds);
            Assert.Equal(sourceProfile.ShowToolsMenu, imported.ShowToolsMenu);
            Assert.Equal(sourceProfile.ThemeId, imported.ThemeId);
            Assert.Equal(sourceProfile.DefaultSelection, imported.DefaultSelection);
            Assert.Equal(sourceProfile.ScanInternal, imported.ScanInternal);
            Assert.Equal(sourceProfile.ScanExternal, imported.ScanExternal);
            Assert.Equal(sourceProfile.ScanOptical, imported.ScanOptical);
            Assert.Equal(sourceProfile.Notes, imported.Notes);
            Assert.Equal(sourceProfile.SelectedControllerName, imported.SelectedControllerName);
            Assert.Equal(imported.Id, Assert.Single(await targetRepository.GetAllAsync()).Id);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void LegacyProfileJsonWithoutControllerSelection_UsesEmptyDefault()
    {
        var profile = BootProfile.CreateDefault("Legacy profile");
        var json = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(profile))!.AsObject();
        json.Remove(nameof(BootProfile.SelectedControllerName));

        var loaded = JsonSerializer.Deserialize<BootProfile>(json.ToJsonString());

        Assert.NotNull(loaded);
        Assert.Equal(string.Empty, loaded.SelectedControllerName);
    }

    [Fact]
    public async Task ImportAsync_RejectsInvalidProfileAndDoesNotSaveIt()
    {
        var root = CreateTemporaryDirectory();
        var profileDirectory = Path.Combine(root, "profiles");
        Directory.CreateDirectory(profileDirectory);
        try
        {
            var repository = new JsonProfileRepository(new BootProfileValidator(), profileDirectory);
            var invalid = BootProfile.CreateDefault("Invalid imported profile") with { TimeoutSeconds = 500 };
            var filePath = Path.Combine(root, "invalid.json");
            await File.WriteAllTextAsync(filePath, JsonSerializer.Serialize(invalid));

            await Assert.ThrowsAsync<InvalidDataException>(() => repository.ImportAsync(filePath));

            Assert.Empty(await repository.GetAllAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ExportAsync_RejectsNonJsonFileName()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var repository = new JsonProfileRepository(new BootProfileValidator(), root);
            var profile = BootProfile.CreateDefault();

            await Assert.ThrowsAsync<InvalidDataException>(() =>
                repository.ExportAsync(profile, Path.Combine(root, "profile.txt")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GetAllAsync_RejectsCorruptProfileFile()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var profileId = Guid.NewGuid();
            var filePath = Path.Combine(directory, $"{profileId:D}.json");
            await File.WriteAllTextAsync(filePath, "{ this is not valid json");

            var repository = new JsonProfileRepository(new BootProfileValidator(), directory);

            await Assert.ThrowsAsync<InvalidDataException>(() => repository.GetAllAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"RefindBuilderTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}

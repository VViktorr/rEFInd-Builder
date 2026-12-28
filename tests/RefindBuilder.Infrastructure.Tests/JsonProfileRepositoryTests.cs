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

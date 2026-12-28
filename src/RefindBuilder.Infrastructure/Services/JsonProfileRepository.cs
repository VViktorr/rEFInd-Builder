using System.Text.Json;
using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;

namespace RefindBuilder.Infrastructure.Services;

public sealed class JsonProfileRepository : IProfileRepository
{
    private readonly string _profilesDirectory;
    private readonly BootProfileValidator _validator;
    private readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public JsonProfileRepository(BootProfileValidator validator, string? profilesDirectory = null)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _profilesDirectory = profilesDirectory ??
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "rEFIndBuilder",
                "Profiles");
    }

    public async Task<IReadOnlyList<BootProfile>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_profilesDirectory);

        var profiles = new List<BootProfile>();
        foreach (var filePath in Directory.EnumerateFiles(_profilesDirectory, "*.json", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await using var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 16 * 1024,
                    useAsync: true);

                var profile = await JsonSerializer.DeserializeAsync<BootProfile>(
                    stream,
                    _serializerOptions,
                    cancellationToken);

                if (profile is null || profile.Id == Guid.Empty ||
                    !string.Equals(Path.GetFileNameWithoutExtension(filePath), profile.Id.ToString("D"), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Profile document is empty or its ID does not match the file name.");
                }

                var validation = _validator.Validate(profile);
                if (!validation.IsValid)
                {
                    var issues = string.Join("; ", validation.Issues.Select(issue => issue.Message));
                    throw new InvalidDataException($"Profile '{profile.Name}' is invalid: {issues}");
                }

                profiles.Add(profile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Profile file '{Path.GetFileName(filePath)}' contains invalid JSON.", exception);
            }
        }

        return profiles
            .OrderBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public async Task SaveAsync(
        BootProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var validation = _validator.Validate(profile);
        if (!validation.IsValid)
        {
            var issues = string.Join("; ", validation.Issues.Select(issue => issue.Message));
            throw new ArgumentException($"Cannot save an invalid profile: {issues}", nameof(profile));
        }

        Directory.CreateDirectory(_profilesDirectory);

        var destinationPath = GetProfilePath(profile.Id);
        var temporaryPath = Path.Combine(_profilesDirectory, $".{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 16 * 1024,
                useAsync: true))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    profile,
                    _serializerOptions,
                    cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public Task DeleteAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (profileId == Guid.Empty)
        {
            throw new ArgumentException("Profile ID cannot be empty.", nameof(profileId));
        }

        var path = GetProfilePath(profileId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetProfilePath(Guid profileId) =>
        Path.Combine(_profilesDirectory, $"{profileId:D}.json");
}

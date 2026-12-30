using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public interface IProfileRepository
{
    Task<IReadOnlyList<BootProfile>> GetAllAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(BootProfile profile, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid profileId, CancellationToken cancellationToken = default);
    Task<BootProfile> ImportAsync(string sourceFilePath, CancellationToken cancellationToken = default);
    Task ExportAsync(BootProfile profile, string destinationFilePath, CancellationToken cancellationToken = default);
}

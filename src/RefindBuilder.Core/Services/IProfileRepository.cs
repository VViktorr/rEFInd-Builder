using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public interface IProfileRepository
{
    Task<IReadOnlyList<BootProfile>> GetAllAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(BootProfile profile, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid profileId, CancellationToken cancellationToken = default);
}

using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public interface IEfiPackageBuilder
{
    Task<EfiPackageBuildResult> BuildAsync(
        EfiPackageRequest request,
        CancellationToken cancellationToken = default);
}

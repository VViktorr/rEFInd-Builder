using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public interface IHardwareProbe
{
    Task<HardwareSnapshot> CaptureAsync(CancellationToken cancellationToken = default);
}

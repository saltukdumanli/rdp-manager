using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface IFreeRdpBinaryResolver
{
    Task<BinaryResolutionResult> ResolveAsync(CancellationToken cancellationToken);
}

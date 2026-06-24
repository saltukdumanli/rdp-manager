using RdpManager.Core.Enums;
using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface IConnectionLauncher
{
    Task<LaunchResult> LaunchAsync(Guid connectionId, DisplayMode? displayModeOverride, CancellationToken cancellationToken);
}

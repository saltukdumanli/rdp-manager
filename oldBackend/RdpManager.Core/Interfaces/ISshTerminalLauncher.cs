using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface ISshTerminalLauncher
{
    Task<SshLaunchResult> LaunchAsync(Guid connectionId, int port, CancellationToken cancellationToken);
}

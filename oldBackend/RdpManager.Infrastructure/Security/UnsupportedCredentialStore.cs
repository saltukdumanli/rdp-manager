using RdpManager.Core.Interfaces;

namespace RdpManager.Infrastructure.Security;

public sealed class UnsupportedCredentialStore : ICredentialStore
{
    public Task SavePasswordAsync(string key, string username, string password, CancellationToken cancellationToken)
        => throw new PlatformNotSupportedException("Secure password storage is only supported on macOS and Windows.");

    public Task<string?> GetPasswordAsync(string key, string username, CancellationToken cancellationToken)
        => Task.FromResult<string?>(null);

    public Task DeletePasswordAsync(string key, string username, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

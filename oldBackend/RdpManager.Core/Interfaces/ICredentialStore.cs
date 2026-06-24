namespace RdpManager.Core.Interfaces;

public interface ICredentialStore
{
    Task SavePasswordAsync(string key, string username, string password, CancellationToken cancellationToken);
    Task<string?> GetPasswordAsync(string key, string username, CancellationToken cancellationToken);
    Task DeletePasswordAsync(string key, string username, CancellationToken cancellationToken);
}

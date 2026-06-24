namespace RdpManager.Core.Interfaces;

public interface IConnectionValidator
{
    void ValidateHost(string host);
    void ValidateUsername(string username);
    void ValidateDomain(string? domain);
    void ValidatePort(int port);
}

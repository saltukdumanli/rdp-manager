namespace RdpManager.Core.Interfaces;

public interface IPortConnector
{
    Task<bool> CanConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken);
}

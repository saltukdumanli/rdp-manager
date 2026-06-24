using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface IPortTester
{
    Task<PortTestResult> TestAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken);
}

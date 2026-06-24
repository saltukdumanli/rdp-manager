using System.Diagnostics;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;

namespace RdpManager.Core.Services;

public sealed class PortTester(IPortConnector connector, IConnectionValidator validator) : IPortTester
{
    public async Task<PortTestResult> TestAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            validator.ValidateHost(host);
            validator.ValidatePort(port);
            var isOpen = await connector.CanConnectAsync(host.Trim(), port, timeout, cancellationToken);
            stopwatch.Stop();
            return new PortTestResult(host.Trim(), port, isOpen, stopwatch.Elapsed, isOpen ? null : "Connection timed out or was refused.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            stopwatch.Stop();
            return new PortTestResult(host.Trim(), port, false, stopwatch.Elapsed, ex.Message);
        }
    }
}

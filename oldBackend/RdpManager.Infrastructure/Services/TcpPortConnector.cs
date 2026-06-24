using System.Net.Sockets;
using RdpManager.Core.Interfaces;

namespace RdpManager.Infrastructure.Services;

public sealed class TcpPortConnector : IPortConnector
{
    public async Task<bool> CanConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var connectTask = client.ConnectAsync(host, port, timeoutCts.Token).AsTask();
        var completed = await Task.WhenAny(connectTask, Task.Delay(timeout, cancellationToken));
        if (completed != connectTask)
        {
            timeoutCts.Cancel();
            return false;
        }

        try
        {
            await connectTask;
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }
}

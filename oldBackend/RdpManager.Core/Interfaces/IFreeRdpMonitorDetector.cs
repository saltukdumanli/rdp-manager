using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface IFreeRdpMonitorDetector
{
    Task<MonitorDetectionResult> DetectAsync(CancellationToken cancellationToken);
}

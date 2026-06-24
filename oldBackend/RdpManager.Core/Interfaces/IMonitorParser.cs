using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface IMonitorParser
{
    MonitorDetectionResult Parse(string rawOutput);
}

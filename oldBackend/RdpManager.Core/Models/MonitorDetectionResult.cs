namespace RdpManager.Core.Models;

public sealed record MonitorDetectionResult(
    IReadOnlyList<MonitorInfo> Monitors,
    string RawOutput,
    bool Parsed,
    string? ErrorMessage = null);

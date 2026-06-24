namespace RdpManager.Core.Models;

public sealed record MonitorInfo(
    int Id,
    string Name,
    int? Width,
    int? Height,
    int? X,
    int? Y,
    bool? IsPrimary);

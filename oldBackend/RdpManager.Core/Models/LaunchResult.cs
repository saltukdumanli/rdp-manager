namespace RdpManager.Core.Models;

public sealed record LaunchResult(
    Guid HistoryId,
    int? ProcessId,
    DateTimeOffset StartedAt,
    string Status,
    string CommandPreview,
    string? ErrorMessage);

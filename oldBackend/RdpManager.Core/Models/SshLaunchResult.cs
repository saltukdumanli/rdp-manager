namespace RdpManager.Core.Models;

public sealed record SshLaunchResult(
    DateTimeOffset StartedAt,
    string Status,
    string CommandPreview,
    string? ErrorMessage);

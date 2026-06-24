namespace RdpManager.Core.Models;

public sealed record BinaryResolutionResult(
    string RequestedBinary,
    string? ExecutablePath,
    bool IsFound,
    string InstallHint,
    IReadOnlyList<string> CheckedPaths);

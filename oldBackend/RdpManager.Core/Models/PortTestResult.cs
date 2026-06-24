namespace RdpManager.Core.Models;

public sealed record PortTestResult(string Host, int Port, bool IsOpen, TimeSpan Elapsed, string? ErrorMessage);

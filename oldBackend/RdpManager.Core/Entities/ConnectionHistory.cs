namespace RdpManager.Core.Entities;

public sealed class ConnectionHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConnectionId { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }
    public int? ProcessId { get; set; }
    public string Status { get; set; } = "Started";
    public int? ExitCode { get; set; }
    public string? ErrorMessage { get; set; }
    public string CommandPreview { get; set; } = string.Empty;

    public Connection? Connection { get; set; }
}

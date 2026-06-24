using RdpManager.Core.Enums;

namespace RdpManager.Core.Entities;

public sealed class Connection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ConnectionType Type { get; set; } = ConnectionType.Rdp;
    public string Name { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 3389;
    public string? Domain { get; set; }
    public string Username { get; set; } = string.Empty;
    public string? CredentialKey { get; set; }
    public SshAuthenticationType SshAuthenticationType { get; set; } = SshAuthenticationType.Password;
    public string? SshPrivateKeyPath { get; set; }
    public string? SshCertificatePath { get; set; }
    public Guid? GroupId { get; set; }
    public List<string> Tags { get; set; } = [];
    public string? Notes { get; set; }
    public bool IsFavorite { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ConnectionGroup? Group { get; set; }
    public ConnectionDisplaySetting DisplaySettings { get; set; } = new();
    public List<ConnectionHistory> History { get; set; } = [];
}

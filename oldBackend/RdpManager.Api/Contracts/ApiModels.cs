using RdpManager.Core.Enums;
using RdpManager.Core.Models;

namespace RdpManager.Api.Contracts;

public sealed class UpsertConnectionRequest
{
    public ConnectionType Type { get; set; } = ConnectionType.Rdp;
    public string Name { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 3389;
    public string? Domain { get; set; }
    public string Username { get; set; } = string.Empty;
    public SshAuthenticationType SshAuthenticationType { get; set; } = SshAuthenticationType.Password;
    public string? SshPrivateKeyPath { get; set; }
    public string? SshCertificatePath { get; set; }
    public Guid? GroupId { get; set; }
    public List<string> Tags { get; set; } = [];
    public string? Notes { get; set; }
    public bool IsFavorite { get; set; }
    public string? Password { get; set; }
    public bool SavePassword { get; set; }
    public ConnectionDisplaySettingsDto DisplaySettings { get; set; } = new();
}

public sealed class ConnectionDto
{
    public Guid Id { get; set; }
    public ConnectionType Type { get; set; } = ConnectionType.Rdp;
    public string Name { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public string? Domain { get; set; }
    public string Username { get; set; } = string.Empty;
    public string? CredentialKey { get; set; }
    public SshAuthenticationType SshAuthenticationType { get; set; } = SshAuthenticationType.Password;
    public string? SshPrivateKeyPath { get; set; }
    public string? SshCertificatePath { get; set; }
    public Guid? GroupId { get; set; }
    public string? GroupName { get; set; }
    public List<string> Tags { get; set; } = [];
    public string? Notes { get; set; }
    public bool IsFavorite { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public ConnectionDisplaySettingsDto DisplaySettings { get; set; } = new();
}

public sealed class ConnectionDisplaySettingsDto
{
    public DisplayMode DisplayMode { get; set; } = DisplayMode.Windowed;
    public List<int> SelectedMonitorIds { get; set; } = [];
    public ResolutionMode ResolutionMode { get; set; } = ResolutionMode.Dynamic;
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public bool EnableClipboard { get; set; } = true;
    public bool EnableAudio { get; set; }
    public bool EnableDriveRedirection { get; set; }
    public bool EnableSmartSizing { get; set; }
    public bool EnableFullscreenFloatbar { get; set; } = true;
    public bool IgnoreCertificateWarning { get; set; }
    public string? CustomArguments { get; set; }
}

public sealed class UpsertGroupRequest
{
    public string Name { get; set; } = string.Empty;
    public Guid? ParentGroupId { get; set; }
}

public sealed class GroupDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? ParentGroupId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AppSettingsRequest
{
    public string FreeRdpBinaryName { get; set; } = "auto";
    public string? CustomBinaryPath { get; set; }
    public bool OpenBrowserOnStart { get; set; }
    public string FrontendUrl { get; set; } = "http://localhost:5173";
}

public sealed class AppSettingsResponse
{
    public string FreeRdpBinaryName { get; set; } = string.Empty;
    public string? CustomBinaryPath { get; set; }
    public bool OpenBrowserOnStart { get; set; }
    public string FrontendUrl { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public BinaryResolutionResult BinaryStatus { get; set; } = new(string.Empty, null, false, string.Empty, []);
}

public sealed class ConnectRequest
{
    public DisplayMode? DisplayModeOverride { get; set; }
}

public sealed class SshTerminalRequest
{
    public int? Port { get; set; }
}

public sealed class HistoryDto
{
    public Guid Id { get; set; }
    public Guid ConnectionId { get; set; }
    public string? ConnectionName { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public int? ProcessId { get; set; }
    public string Status { get; set; } = string.Empty;
    public int? ExitCode { get; set; }
    public string? ErrorMessage { get; set; }
    public string CommandPreview { get; set; } = string.Empty;
}

public sealed class ApiError
{
    public string Error { get; set; } = string.Empty;
}

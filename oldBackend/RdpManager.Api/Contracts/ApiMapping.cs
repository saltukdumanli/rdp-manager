using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Models;

namespace RdpManager.Api.Contracts;

public static class ApiMapping
{
    public static ConnectionDto ToDto(this Connection connection)
        => new()
        {
            Id = connection.Id,
            Type = connection.Type,
            Name = connection.Name,
            Host = connection.Host,
            Port = connection.Port,
            Domain = connection.Domain,
            Username = connection.Username,
            CredentialKey = connection.CredentialKey,
            SshAuthenticationType = connection.SshAuthenticationType,
            SshPrivateKeyPath = connection.SshPrivateKeyPath,
            SshCertificatePath = connection.SshCertificatePath,
            GroupId = connection.GroupId,
            GroupName = connection.Group?.Name,
            Tags = connection.Tags,
            Notes = connection.Notes,
            IsFavorite = connection.IsFavorite,
            CreatedAt = connection.CreatedAt,
            UpdatedAt = connection.UpdatedAt,
            DisplaySettings = connection.DisplaySettings.ToDto()
        };

    public static ConnectionDisplaySettingsDto ToDto(this ConnectionDisplaySetting display)
        => new()
        {
            DisplayMode = display.DisplayMode,
            SelectedMonitorIds = display.SelectedMonitorIds,
            ResolutionMode = display.ResolutionMode,
            Width = display.Width,
            Height = display.Height,
            EnableClipboard = display.EnableClipboard,
            EnableAudio = display.EnableAudio,
            EnableDriveRedirection = display.EnableDriveRedirection,
            EnableSmartSizing = display.EnableSmartSizing,
            EnableFullscreenFloatbar = display.EnableFullscreenFloatbar,
            IgnoreCertificateWarning = display.IgnoreCertificateWarning,
            CustomArguments = display.CustomArguments
        };

    public static void ApplyTo(this UpsertConnectionRequest request, Connection connection)
    {
        connection.Type = request.Type;
        connection.Name = request.Name.Trim();
        connection.Host = request.Host.Trim();
        connection.Port = request.Port == 0 ? DefaultPort(request.Type) : request.Port;
        connection.Domain = request.Type == ConnectionType.Rdp && !string.IsNullOrWhiteSpace(request.Domain)
            ? request.Domain.Trim()
            : null;
        connection.Username = request.Username.Trim();
        connection.SshAuthenticationType = request.Type == ConnectionType.Ssh
            ? request.SshAuthenticationType
            : SshAuthenticationType.Password;
        connection.SshPrivateKeyPath = request.Type == ConnectionType.Ssh && request.SshAuthenticationType != SshAuthenticationType.Password
            ? TrimToNull(request.SshPrivateKeyPath)
            : null;
        connection.SshCertificatePath = request.Type == ConnectionType.Ssh && request.SshAuthenticationType == SshAuthenticationType.Certificate
            ? TrimToNull(request.SshCertificatePath)
            : null;
        connection.GroupId = request.GroupId;
        connection.Tags = request.Tags.Select(tag => tag.Trim()).Where(tag => tag.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        connection.Notes = request.Notes;
        connection.IsFavorite = request.IsFavorite;
        connection.UpdatedAt = DateTimeOffset.UtcNow;

        connection.DisplaySettings ??= new ConnectionDisplaySetting { ConnectionId = connection.Id };
        request.DisplaySettings.ApplyTo(connection.DisplaySettings);
    }

    public static void ApplyTo(this ConnectionDisplaySettingsDto request, ConnectionDisplaySetting display)
    {
        display.DisplayMode = request.DisplayMode;
        display.SelectedMonitorIds = request.SelectedMonitorIds.Distinct().ToList();
        display.ResolutionMode = request.ResolutionMode;
        display.Width = request.Width;
        display.Height = request.Height;
        display.EnableClipboard = request.EnableClipboard;
        display.EnableAudio = request.EnableAudio;
        display.EnableDriveRedirection = request.EnableDriveRedirection;
        display.EnableSmartSizing = request.EnableSmartSizing;
        display.EnableFullscreenFloatbar = request.EnableFullscreenFloatbar;
        display.IgnoreCertificateWarning = request.IgnoreCertificateWarning;
        display.CustomArguments = string.IsNullOrWhiteSpace(request.CustomArguments) ? null : request.CustomArguments.Trim();
    }

    public static GroupDto ToDto(this ConnectionGroup group)
        => new()
        {
            Id = group.Id,
            Name = group.Name,
            ParentGroupId = group.ParentGroupId,
            CreatedAt = group.CreatedAt,
            UpdatedAt = group.UpdatedAt
        };

    public static HistoryDto ToDto(this ConnectionHistory history)
        => new()
        {
            Id = history.Id,
            ConnectionId = history.ConnectionId,
            ConnectionName = history.Connection?.Name,
            StartedAt = history.StartedAt,
            EndedAt = history.EndedAt,
            ProcessId = history.ProcessId,
            Status = history.Status,
            ExitCode = history.ExitCode,
            ErrorMessage = history.ErrorMessage,
            CommandPreview = history.CommandPreview
        };

    public static AppSettingsState ToState(this AppSettingsRequest request)
        => new(
            string.IsNullOrWhiteSpace(request.FreeRdpBinaryName) ? "auto" : request.FreeRdpBinaryName.Trim(),
            string.IsNullOrWhiteSpace(request.CustomBinaryPath) ? null : request.CustomBinaryPath.Trim(),
            request.OpenBrowserOnStart,
            string.IsNullOrWhiteSpace(request.FrontendUrl) ? "http://localhost:5173" : request.FrontendUrl.Trim());

    public static AppSettingsResponse ToResponse(this AppSettingsState state, BinaryResolutionResult binaryStatus, string platform)
        => new()
        {
            FreeRdpBinaryName = state.FreeRdpBinaryName,
            CustomBinaryPath = state.CustomBinaryPath,
            OpenBrowserOnStart = state.OpenBrowserOnStart,
            FrontendUrl = state.FrontendUrl,
            Platform = platform,
            BinaryStatus = binaryStatus
        };

    private static int DefaultPort(ConnectionType type)
        => type == ConnectionType.Ssh ? 22 : 3389;

    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

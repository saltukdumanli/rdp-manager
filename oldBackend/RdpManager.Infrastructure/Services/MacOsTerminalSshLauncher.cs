using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using RdpManager.Core.Enums;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;
using RdpManager.Infrastructure.Data;

namespace RdpManager.Infrastructure.Services;

public sealed class MacOsTerminalSshLauncher(
    RdpManagerDbContext dbContext,
    IConnectionValidator validator) : ISshTerminalLauncher
{
    public async Task<SshLaunchResult> LaunchAsync(Guid connectionId, int port, CancellationToken cancellationToken)
    {
        var connection = await dbContext.Connections
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == connectionId, cancellationToken);

        if (connection is null)
        {
            throw new KeyNotFoundException($"Connection {connectionId} was not found.");
        }

        if (connection.Type != ConnectionType.Ssh)
        {
            throw new InvalidOperationException("Connection type is not SSH.");
        }

        var effectivePort = port == 0 ? connection.Port == 0 ? 22 : connection.Port : port;
        validator.ValidatePort(effectivePort);
        validator.ValidateHost(connection.Host);
        validator.ValidateUsername(connection.Username);

        var host = connection.Host.Trim();
        var username = connection.Username.Trim();
        var commandPreview = $"ssh -p {effectivePort} -l {username} {host}";
        var shellCommand = $"ssh -p {effectivePort} -l {ShellQuote(username)} -- {ShellQuote(host)}";
        var startedAt = DateTimeOffset.UtcNow;

        try
        {
            var script = $"""
                tell application "Terminal"
                    activate
                    do script {AppleScriptString(shellCommand)}
                end tell
                """;

            var startInfo = new ProcessStartInfo("/usr/bin/osascript")
            {
                UseShellExecute = false,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add("-e");
            startInfo.ArgumentList.Add(script);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start macOS Terminal.");

            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var error = (await errorTask).Trim();

            if (process.ExitCode != 0)
            {
                return new SshLaunchResult(
                    startedAt,
                    "Failed",
                    commandPreview,
                    string.IsNullOrWhiteSpace(error) ? "Terminal could not open SSH session." : error);
            }

            return new SshLaunchResult(startedAt, "Started", commandPreview, null);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new SshLaunchResult(startedAt, "Failed", commandPreview, ex.Message);
        }
    }

    private static string AppleScriptString(string value)
        => $"\"{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    private static string ShellQuote(string value)
        => $"'{value.Replace("'", "'\"'\"'", StringComparison.Ordinal)}'";
}

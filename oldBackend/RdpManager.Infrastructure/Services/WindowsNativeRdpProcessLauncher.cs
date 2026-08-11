using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;
using RdpManager.Infrastructure.Data;

namespace RdpManager.Infrastructure.Services;

public sealed class WindowsNativeRdpProcessLauncher(
    RdpManagerDbContext dbContext,
    IConnectionValidator validator,
    ICredentialStore credentialStore,
    IServiceScopeFactory serviceScopeFactory) : IConnectionLauncher
{
    public async Task<LaunchResult> LaunchAsync(Guid connectionId, DisplayMode? displayModeOverride, CancellationToken cancellationToken)
    {
        var connection = await dbContext.Connections
            .AsNoTracking()
            .Include(item => item.DisplaySettings)
            .FirstOrDefaultAsync(item => item.Id == connectionId, cancellationToken);

        if (connection is null)
        {
            throw new KeyNotFoundException("Connection was not found.");
        }

        if (connection.Type != ConnectionType.Rdp)
        {
            return await SaveFailedHistoryAsync(connection.Id, string.Empty, "Connection type is not RDP.", cancellationToken);
        }

        if (displayModeOverride.HasValue)
        {
            connection.DisplaySettings.DisplayMode = displayModeOverride.Value;
        }

        try
        {
            validator.ValidateHost(connection.Host);
            validator.ValidatePort(connection.Port);
            validator.ValidateUsername(connection.Username);
            validator.ValidateDomain(connection.Domain);
            ValidateDisplaySettings(connection.DisplaySettings);
        }
        catch (Exception ex)
        {
            return await SaveFailedHistoryAsync(connection.Id, string.Empty, ex.Message, cancellationToken);
        }

        string rdpFilePath;
        string commandPreview;
        try
        {
            rdpFilePath = await WriteRdpFileAsync(connection, cancellationToken);
            commandPreview = WindowsRdpFileBuilder.BuildPreview(rdpFilePath);
            var password = await TryGetPasswordAsync(connection, cancellationToken);
            if (!string.IsNullOrEmpty(password))
            {
                await SaveMstscCredentialAsync(connection, password, cancellationToken);
                commandPreview += " [password supplied via Windows Credential Manager]";
            }
        }
        catch (Exception ex)
        {
            return await SaveFailedHistoryAsync(connection.Id, string.Empty, ex.Message, cancellationToken);
        }

        var history = new ConnectionHistory
        {
            ConnectionId = connection.Id,
            CommandPreview = commandPreview,
            StartedAt = DateTimeOffset.UtcNow,
            Status = "Starting"
        };

        try
        {
            var process = StartMstsc(rdpFilePath);
            history.ProcessId = process.Id;
            history.Status = "Started";
            dbContext.ConnectionHistory.Add(history);
            await dbContext.SaveChangesAsync(cancellationToken);
            _ = Task.Run(() => TrackExitAsync(history.Id, process), CancellationToken.None);
        }
        catch (Exception ex)
        {
            history.Status = "Failed";
            history.ErrorMessage = ex.Message;
            dbContext.ConnectionHistory.Add(history);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new LaunchResult(history.Id, history.ProcessId, history.StartedAt, history.Status, history.CommandPreview, history.ErrorMessage);
    }

    private async Task<LaunchResult> SaveFailedHistoryAsync(Guid connectionId, string commandPreview, string errorMessage, CancellationToken cancellationToken)
    {
        var history = new ConnectionHistory
        {
            ConnectionId = connectionId,
            CommandPreview = commandPreview,
            StartedAt = DateTimeOffset.UtcNow,
            EndedAt = DateTimeOffset.UtcNow,
            Status = "Failed",
            ErrorMessage = errorMessage
        };

        dbContext.ConnectionHistory.Add(history);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new LaunchResult(history.Id, null, history.StartedAt, history.Status, history.CommandPreview, history.ErrorMessage);
    }

    private static async Task<string> WriteRdpFileAsync(Connection connection, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "RdpManager");
        Directory.CreateDirectory(directory);
        var fileName = $"{WindowsRdpFileBuilder.BuildSafeFileName(connection)}-{connection.Id:N}.rdp";
        var filePath = Path.Combine(directory, fileName);
        await File.WriteAllTextAsync(filePath, WindowsRdpFileBuilder.Build(connection), Encoding.Unicode, cancellationToken);
        return filePath;
    }

    private async Task<string?> TryGetPasswordAsync(Connection connection, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connection.CredentialKey))
        {
            return null;
        }

        return await credentialStore.GetPasswordAsync(connection.CredentialKey, connection.Username, cancellationToken);
    }

    private static async Task SaveMstscCredentialAsync(Connection connection, string password, CancellationToken cancellationToken)
    {
        ValidateControlCharacters(password, "Stored password");

        var startInfo = new ProcessStartInfo("cmdkey.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add($"/generic:{WindowsRdpFileBuilder.BuildCredentialTarget(connection)}");
        startInfo.ArgumentList.Add($"/user:{WindowsRdpFileBuilder.BuildUsername(connection)}");
        startInfo.ArgumentList.Add($"/pass:{password}");

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
        {
            var error = (await errorTask).Trim();
            var output = (await outputTask).Trim();
            throw new InvalidOperationException($"cmdkey failed: {error}{output}");
        }
    }

    private static Process StartMstsc(string rdpFilePath)
    {
        var startInfo = new ProcessStartInfo("mstsc.exe")
        {
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(rdpFilePath);
        return Process.Start(startInfo) ?? throw new InvalidOperationException("mstsc.exe could not be started.");
    }

    private static void ValidateDisplaySettings(ConnectionDisplaySetting display)
    {
        if (display.DisplayMode == DisplayMode.SelectedMonitors && display.SelectedMonitorIds.Count == 0)
        {
            throw new ArgumentException("SelectedMonitors requires at least one monitor.");
        }

        if (display.SelectedMonitorIds.Any(id => id < 0))
        {
            throw new ArgumentException("Monitor ids must be zero or positive.");
        }

        if (display.ResolutionMode == ResolutionMode.Fixed && (display.Width <= 0 || display.Height <= 0))
        {
            throw new ArgumentException("Fixed resolution requires positive width and height.");
        }
    }

    private static void ValidateControlCharacters(string value, string label)
    {
        if (value.IndexOfAny(['\r', '\n', '\0']) >= 0)
        {
            throw new ArgumentException($"{label} contains unsupported control characters.");
        }
    }

    private async Task TrackExitAsync(Guid historyId, Process process)
    {
        try
        {
            await process.WaitForExitAsync();
            using var scope = serviceScopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RdpManagerDbContext>();
            var history = await db.ConnectionHistory.FirstOrDefaultAsync(item => item.Id == historyId);
            if (history is null)
            {
                return;
            }

            history.EndedAt = DateTimeOffset.UtcNow;
            history.ExitCode = process.ExitCode;
            history.Status = process.ExitCode == 0 ? "Exited" : "Failed";
            await db.SaveChangesAsync();
        }
        finally
        {
            process.Dispose();
        }
    }
}

using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;
using RdpManager.Infrastructure.Data;

namespace RdpManager.Infrastructure.Services;

public sealed class FreeRdpProcessLauncher(
    RdpManagerDbContext dbContext,
    IFreeRdpBinaryResolver binaryResolver,
    IFreeRdpCommandBuilder commandBuilder,
    IFreeRdpMonitorDetector monitorDetector,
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

        var binary = await binaryResolver.ResolveAsync(cancellationToken);
        if (!binary.IsFound || binary.ExecutablePath is null)
        {
            return await SaveFailedHistoryAsync(connection.Id, string.Empty, binary.InstallHint, cancellationToken);
        }

        await ApplyRuntimeMonitorSelectionAsync(connection.DisplaySettings, cancellationToken);

        FreeRdpCommand command;
        try
        {
            command = commandBuilder.Build(connection, binary.ExecutablePath);
        }
        catch (Exception ex)
        {
            return await SaveFailedHistoryAsync(connection.Id, string.Empty, ex.Message, cancellationToken);
        }

        var password = await TryGetPasswordAsync(connection, cancellationToken);

        var history = new ConnectionHistory
        {
            ConnectionId = connection.Id,
            CommandPreview = string.IsNullOrEmpty(password)
                ? command.Preview
                : $"{command.Preview} [password supplied via stdin]",
            StartedAt = DateTimeOffset.UtcNow,
            Status = "Starting"
        };

        try
        {
            var process = await StartProcessAsync(command, password, cancellationToken);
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

    private async Task ApplyRuntimeMonitorSelectionAsync(ConnectionDisplaySetting display, CancellationToken cancellationToken)
    {
        if (!FreeRdpMonitorSelection.RequiresRuntimeDetection(display))
        {
            return;
        }

        var detection = await monitorDetector.DetectAsync(cancellationToken);
        FreeRdpMonitorSelection.ApplyRuntimeDetection(display, detection);
    }

    private async Task<string?> TryGetPasswordAsync(Connection connection, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connection.CredentialKey))
        {
            return null;
        }

        return await credentialStore.GetPasswordAsync(connection.CredentialKey, connection.Username, cancellationToken);
    }

    private static async Task<Process> StartProcessAsync(FreeRdpCommand command, string? password, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(command.ExecutablePath)
        {
            UseShellExecute = false,
            RedirectStandardInput = !string.IsNullOrEmpty(password)
        };

        if (string.IsNullOrEmpty(password))
        {
            foreach (var argument in command.Arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
        }
        else
        {
            ValidateStdinArgument(password, "Stored password");
            startInfo.ArgumentList.Add("/args-from:stdin");
        }

        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("FreeRDP process could not be started.");
        if (!string.IsNullOrEmpty(password))
        {
            foreach (var argument in command.Arguments)
            {
                await WriteStdinArgumentAsync(process, argument, cancellationToken);
            }

            await WriteStdinArgumentAsync(process, $"/p:{password}", cancellationToken);
            await process.StandardInput.FlushAsync(cancellationToken);
            process.StandardInput.Close();
        }

        return process;
    }

    private static async Task WriteStdinArgumentAsync(Process process, string argument, CancellationToken cancellationToken)
    {
        ValidateStdinArgument(argument, "FreeRDP argument");
        await process.StandardInput.WriteLineAsync(argument.AsMemory(), cancellationToken);
    }

    private static void ValidateStdinArgument(string value, string label)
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

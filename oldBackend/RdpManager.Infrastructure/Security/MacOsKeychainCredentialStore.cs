using System.Diagnostics;
using RdpManager.Core.Interfaces;

namespace RdpManager.Infrastructure.Security;

public sealed class MacOsKeychainCredentialStore : ICredentialStore
{
    public async Task SavePasswordAsync(string key, string username, string password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);

        var result = await RunSecurityAsync(
            ["add-generic-password", "-a", username, "-s", ServiceName(key), "-w", password, "-U"],
            cancellationToken);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"macOS Keychain save failed: {result.Error.Trim()}");
        }
    }

    public async Task<string?> GetPasswordAsync(string key, string username, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);

        var result = await RunSecurityAsync(
            ["find-generic-password", "-a", username, "-s", ServiceName(key), "-w"],
            cancellationToken);

        return result.ExitCode == 0 ? result.Output.TrimEnd('\r', '\n') : null;
    }

    public async Task DeletePasswordAsync(string key, string username, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);

        await RunSecurityAsync(
            ["delete-generic-password", "-a", username, "-s", ServiceName(key)],
            cancellationToken);
    }

    private static string ServiceName(string key) => $"RdpManager:{key}";

    private static async Task<SecurityResult> RunSecurityAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo("security")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new SecurityResult(process.ExitCode, await outputTask, await errorTask);
    }

    private sealed record SecurityResult(int ExitCode, string Output, string Error);
}

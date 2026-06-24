using System.Diagnostics;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;

namespace RdpManager.Infrastructure.Services;

public sealed class FreeRdpMonitorDetector(IFreeRdpBinaryResolver binaryResolver, IMonitorParser parser) : IFreeRdpMonitorDetector
{
    public async Task<MonitorDetectionResult> DetectAsync(CancellationToken cancellationToken)
    {
        var binary = await binaryResolver.ResolveAsync(cancellationToken);
        if (!binary.IsFound || binary.ExecutablePath is null)
        {
            return new MonitorDetectionResult([], string.Join(Environment.NewLine, binary.CheckedPaths), false, binary.InstallHint);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

        var startInfo = new ProcessStartInfo(binary.ExecutablePath)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("/list:monitor");

        try
        {
            using var process = new Process { StartInfo = startInfo };
            process.Start();
            var outputTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var errorTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token);

            var rawOutput = string.Join(Environment.NewLine, [await outputTask, await errorTask]).Trim();
            var parsed = parser.Parse(rawOutput);
            return parsed with { ErrorMessage = parsed.Parsed ? null : parsed.ErrorMessage };
        }
        catch (OperationCanceledException)
        {
            return new MonitorDetectionResult([], string.Empty, false, "Monitor detection timed out.");
        }
        catch (Exception ex)
        {
            return new MonitorDetectionResult([], string.Empty, false, ex.Message);
        }
    }
}

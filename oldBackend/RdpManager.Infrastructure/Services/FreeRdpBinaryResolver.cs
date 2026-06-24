using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;

namespace RdpManager.Infrastructure.Services;

public sealed class FreeRdpBinaryResolver(IAppSettingsService settingsService) : IFreeRdpBinaryResolver
{
    private static readonly string[] MacAutoBinaryNames = ["MacFreeRDP", "sdl-freerdp", "xfreerdp"];
    private static readonly string[] WindowsAutoBinaryNames = ["wfreerdp.exe", "sdl-freerdp.exe", "xfreerdp.exe", "wfreerdp"];

    public async Task<BinaryResolutionResult> ResolveAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var requested = settings.FreeRdpBinaryName;
        var checkedPaths = new List<string>();

        if (requested.Equals("custom", StringComparison.OrdinalIgnoreCase))
        {
            var customPath = ExpandHome(settings.CustomBinaryPath);
            checkedPaths.Add(customPath ?? "(empty custom path)");
            return File.Exists(customPath)
                ? Found(requested, customPath, checkedPaths)
                : Missing(requested, checkedPaths);
        }

        var autoBinaryNames = AutoBinaryNames();
        var names = requested.Equals("auto", StringComparison.OrdinalIgnoreCase)
            ? autoBinaryNames
            : new[] { requested }
                .Concat(autoBinaryNames)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        foreach (var name in names.Where(name => !string.IsNullOrWhiteSpace(name)))
        {
            var resolvedPath = ResolvePath(name.Trim(), checkedPaths);
            if (resolvedPath is not null)
            {
                return Found(requested, resolvedPath, checkedPaths);
            }
        }

        return Missing(requested, checkedPaths);
    }

    private static string? ResolvePath(string binaryName, List<string> checkedPaths)
    {
        var expanded = ExpandHome(binaryName);
        if (expanded is not null && (expanded.Contains(Path.DirectorySeparatorChar) || expanded.Contains(Path.AltDirectorySeparatorChar)))
        {
            checkedPaths.Add(expanded);
            return File.Exists(expanded) ? expanded : null;
        }

        foreach (var directory in SearchDirectories())
        {
            var candidate = Path.Combine(directory, binaryName);
            checkedPaths.Add(candidate);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IEnumerable<string> SearchDirectories()
    {
        var pathEntries = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return pathEntries
            .Concat(PlatformSearchDirectories())
            .Distinct(StringComparer.Ordinal);
    }

    private static string[] AutoBinaryNames()
        => OperatingSystem.IsWindows()
            ? WindowsAutoBinaryNames
            : MacAutoBinaryNames;

    private static IEnumerable<string> PlatformSearchDirectories()
    {
        if (OperatingSystem.IsWindows())
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            return new[]
            {
                Path.Combine(programFiles, "FreeRDP"),
                Path.Combine(programFiles, "FreeRDP", "bin"),
                Path.Combine(programFilesX86, "FreeRDP"),
                Path.Combine(programFilesX86, "FreeRDP", "bin")
            }.Where(path => !string.IsNullOrWhiteSpace(path));
        }

        return ["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin"];
    }

    private static string? ExpandHome(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (path == "~")
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return path.StartsWith("~/", StringComparison.Ordinal)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..])
            : path;
    }

    private static BinaryResolutionResult Found(string requested, string path, IReadOnlyList<string> checkedPaths)
        => new(requested, path, true, string.Empty, checkedPaths);

    private static BinaryResolutionResult Missing(string requested, IReadOnlyList<string> checkedPaths)
        => new(requested, null, false, "FreeRDP binary was not found. Install it with: brew install freerdp", checkedPaths);
}

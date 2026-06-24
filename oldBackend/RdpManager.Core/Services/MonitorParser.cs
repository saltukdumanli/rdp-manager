using System.Text.RegularExpressions;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;

namespace RdpManager.Core.Services;

public sealed partial class MonitorParser : IMonitorParser
{
    public MonitorDetectionResult Parse(string rawOutput)
    {
        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return new MonitorDetectionResult([], rawOutput, false, "FreeRDP returned no monitor output.");
        }

        var monitors = new Dictionary<int, MonitorInfo>();
        foreach (var line in rawOutput.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var idMatch = IdRegex().Match(line);
            if (!idMatch.Success)
            {
                continue;
            }

            if (!int.TryParse(idMatch.Groups["id"].Value, out var id))
            {
                continue;
            }

            var dimensionMatch = DimensionRegex().Match(line);
            int? width = null;
            int? height = null;
            if (dimensionMatch.Success)
            {
                width = int.Parse(dimensionMatch.Groups["width"].Value);
                height = int.Parse(dimensionMatch.Groups["height"].Value);
            }

            var positionMatch = PositionRegex().Match(line);
            int? x = null;
            int? y = null;
            if (positionMatch.Success)
            {
                x = int.Parse(positionMatch.Groups["x"].Value);
                y = int.Parse(positionMatch.Groups["y"].Value);
            }

            var name = ExtractName(line, id);
            bool? isPrimary = line.TrimStart().StartsWith('*') || line.Contains("primary", StringComparison.OrdinalIgnoreCase)
                ? true
                : null;
            monitors[id] = new MonitorInfo(id, name, width, height, x, y, isPrimary);
        }

        if (monitors.Count == 0)
        {
            return new MonitorDetectionResult([], rawOutput, false, "Could not parse monitor output.");
        }

        return new MonitorDetectionResult(
            monitors.Values
                .OrderBy(m => m.X ?? int.MaxValue)
                .ThenBy(m => m.Y ?? int.MaxValue)
                .ThenBy(m => m.Id)
                .ToList(),
            rawOutput,
            true);
    }

    private static string ExtractName(string line, int id)
    {
        var quotedName = QuotedNameRegex().Match(line);
        if (quotedName.Success)
        {
            return quotedName.Groups["name"].Value.Trim();
        }

        var bracketName = BracketNameRegex().Match(line);
        if (bracketName.Success)
        {
            return bracketName.Groups["name"].Value.Trim();
        }

        var dashName = DashNameRegex().Match(line);
        if (dashName.Success)
        {
            return dashName.Groups["name"].Value.Trim();
        }

        return $"Monitor {id}";
    }

    [GeneratedRegex(@"(?:Monitor\s*#?\s*|\[\s*|^\s*)(?<id>\d+)(?:\s*\]|:)?", RegexOptions.IgnoreCase)]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"(?<width>\d{3,5})\s*x\s*(?<height>\d{3,5})", RegexOptions.IgnoreCase)]
    private static partial Regex DimensionRegex();

    [GeneratedRegex(@"(?<x>[+-]\d+)\s*(?<y>[+-]\d+)")]
    private static partial Regex PositionRegex();

    [GeneratedRegex("\"(?<name>[^\"]+)\"")]
    private static partial Regex QuotedNameRegex();

    [GeneratedRegex(@"\[\s*\d+\s*\]\s*\[(?<name>[^\]]+)\]", RegexOptions.IgnoreCase)]
    private static partial Regex BracketNameRegex();

    [GeneratedRegex(@"\bMonitor\s*\d+\s*-\s*(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex DashNameRegex();
}

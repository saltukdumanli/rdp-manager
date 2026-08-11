using System.Text;
using RdpManager.Core.Entities;
using RdpManager.Core.Enums;

namespace RdpManager.Infrastructure.Services;

public static class WindowsRdpFileBuilder
{
    public static string Build(Connection connection)
    {
        var display = connection.DisplaySettings;
        var lines = new List<string>
        {
            $"full address:s:{connection.Host.Trim()}:{connection.Port}",
            $"username:s:{BuildUsername(connection)}",
            "prompt for credentials:i:1",
            "enablecredsspsupport:i:1",
            "session bpp:i:32",
            $"redirectclipboard:i:{Flag(display.EnableClipboard)}",
            $"audiomode:i:{(display.EnableAudio ? 0 : 2)}",
            $"drivestoredirect:s:{(display.EnableDriveRedirection ? "*" : string.Empty)}",
            $"smart sizing:i:{Flag(display.EnableSmartSizing)}",
            $"authentication level:i:{(display.IgnoreCertificateWarning ? 0 : 2)}"
        };

        ApplyDisplaySettings(display, lines);
        ApplyResolutionSettings(display, lines);

        return string.Join("\r\n", lines) + "\r\n";
    }

    public static string BuildPreview(string rdpFilePath)
        => $"mstsc.exe \"{rdpFilePath}\"";

    public static string BuildCredentialTarget(Connection connection)
        => connection.Port == 3389
            ? $"TERMSRV/{connection.Host.Trim()}"
            : $"TERMSRV/{connection.Host.Trim()}:{connection.Port}";

    public static string BuildUsername(Connection connection)
    {
        var username = connection.Username.Trim();
        return string.IsNullOrWhiteSpace(connection.Domain)
            ? username
            : $"{connection.Domain.Trim()}\\{username}";
    }

    public static string BuildSafeFileName(Connection connection)
    {
        var name = string.IsNullOrWhiteSpace(connection.Name) ? connection.Host : connection.Name;
        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            builder.Append(Path.GetInvalidFileNameChars().Contains(character) ? '_' : character);
        }

        var safeName = builder.ToString().Trim();
        return string.IsNullOrWhiteSpace(safeName) ? connection.Id.ToString("N") : safeName;
    }

    private static void ApplyDisplaySettings(ConnectionDisplaySetting display, List<string> lines)
    {
        var isFullscreen = display.DisplayMode is DisplayMode.Fullscreen or DisplayMode.AllMonitors or DisplayMode.SelectedMonitors or DisplayMode.Span;
        var usesMultipleMonitors = display.DisplayMode is DisplayMode.AllMonitors or DisplayMode.SelectedMonitors;

        lines.Add($"screen mode id:i:{(isFullscreen ? 2 : 1)}");
        lines.Add($"use multimon:i:{Flag(usesMultipleMonitors)}");

        if (display.DisplayMode == DisplayMode.SelectedMonitors && display.SelectedMonitorIds.Count > 0)
        {
            lines.Add($"selectedmonitors:s:{string.Join(',', display.SelectedMonitorIds)}");
        }

        if (display.DisplayMode == DisplayMode.Span)
        {
            lines.Add("span monitors:i:1");
        }
    }

    private static void ApplyResolutionSettings(ConnectionDisplaySetting display, List<string> lines)
    {
        if (display.ResolutionMode == ResolutionMode.Dynamic)
        {
            lines.Add("dynamic resolution:i:1");
            return;
        }

        lines.Add("dynamic resolution:i:0");
        lines.Add($"desktopwidth:i:{display.Width}");
        lines.Add($"desktopheight:i:{display.Height}");
    }

    private static int Flag(bool value) => value ? 1 : 0;
}

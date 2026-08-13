using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Models;

namespace RdpManager.Core.Services;

public sealed class FreeRdpCommandBuilder(IConnectionValidator validator) : IFreeRdpCommandBuilder
{
    public FreeRdpCommand Build(Connection connection, string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        validator.ValidateHost(connection.Host);
        validator.ValidatePort(connection.Port);
        validator.ValidateUsername(connection.Username);
        validator.ValidateDomain(connection.Domain);

        var display = connection.DisplaySettings;
        var arguments = new List<string>
        {
            $"/v:{connection.Host.Trim()}:{connection.Port}",
            $"/u:{connection.Username.Trim()}"
        };

        if (!string.IsNullOrWhiteSpace(connection.Domain))
        {
            arguments.Add($"/d:{connection.Domain.Trim()}");
        }

        ApplyDisplayArguments(display, arguments);
        ApplyResolutionArguments(display, arguments);
        ApplyFeatureArguments(display, arguments);

        arguments.AddRange(FreeRdpArgumentParser.ParseAllowed(display.CustomArguments));

        var previewParts = new[] { executablePath }.Concat(arguments).Select(QuoteForPreview);
        return new FreeRdpCommand(executablePath, arguments, string.Join(' ', previewParts));
    }

    private static void ApplyDisplayArguments(ConnectionDisplaySetting display, List<string> arguments)
    {
        if (UsesFullscreen(display.DisplayMode))
        {
            arguments.Add("/f");
            if (display.EnableFullscreenFloatbar)
            {
                arguments.Add("/floatbar:sticky:on,default:visible,show:fullscreen");
            }
        }

        if (display.DisplayMode is DisplayMode.AllMonitors or DisplayMode.SelectedMonitors)
        {
            arguments.Add("/multimon");
        }

        if (display.DisplayMode == DisplayMode.SelectedMonitors)
        {
            if (display.SelectedMonitorIds.Count == 0)
            {
                throw new ArgumentException("SelectedMonitors requires at least one monitor.");
            }

            if (display.SelectedMonitorIds.Any(id => id < 0))
            {
                throw new ArgumentException("Monitor ids must be zero or positive.");
            }

            arguments.Add($"/monitors:{string.Join(',', display.SelectedMonitorIds)}");
        }

        if (display.DisplayMode == DisplayMode.Span)
        {
            arguments.Add("/span");
        }
    }

    private static bool UsesFullscreen(DisplayMode displayMode)
        => displayMode is DisplayMode.Fullscreen or DisplayMode.AllMonitors or DisplayMode.SelectedMonitors;

    private static void ApplyResolutionArguments(ConnectionDisplaySetting display, List<string> arguments)
    {
        if (display.ResolutionMode == ResolutionMode.Dynamic)
        {
            arguments.Add("/dynamic-resolution");
            return;
        }

        if (display.Width <= 0 || display.Height <= 0)
        {
            throw new ArgumentException("Fixed resolution requires positive width and height.");
        }

        arguments.Add($"/w:{display.Width}");
        arguments.Add($"/h:{display.Height}");
    }

    private static void ApplyFeatureArguments(ConnectionDisplaySetting display, List<string> arguments)
    {
        if (display.EnableClipboard)
        {
            arguments.Add("/clipboard:direction-to:all,files-to:all");
        }

        if (display.EnableAudio)
        {
            arguments.Add("/sound");
        }

        if (display.EnableDriveRedirection)
        {
            arguments.Add("+home-drive");
        }

        if (display.EnableSmartSizing)
        {
            arguments.Add("/smart-sizing");
        }

        if (display.IgnoreCertificateWarning)
        {
            arguments.Add("/cert:ignore");
        }
    }

    private static string QuoteForPreview(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        if (!value.Any(char.IsWhiteSpace) && !value.Contains('"'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }
}

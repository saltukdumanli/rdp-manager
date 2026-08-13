using FluentAssertions;
using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Core.Services;

namespace RdpManager.Tests;

public sealed class FreeRdpCommandBuilderTests
{
    private readonly FreeRdpCommandBuilder _builder = new(new ConnectionValidator());

    [Fact]
    public void Single_monitor_command_does_not_use_multimon()
    {
        var connection = CreateConnection(display =>
        {
            display.DisplayMode = DisplayMode.Single;
        });

        var command = _builder.Build(connection, "MacFreeRDP");

        command.Arguments.Should().Contain(["/v:192.168.1.50:3389", "/u:testuser", "/dynamic-resolution", "/clipboard:direction-to:all,files-to:all"]);
        command.Arguments.Should().NotContain("/multimon");
        command.Arguments.Should().NotContain("/f");
        command.Arguments.Should().NotContain(argument => argument.StartsWith("/floatbar", StringComparison.Ordinal));
    }

    [Fact]
    public void All_monitors_command_uses_fullscreen_multimon()
    {
        var connection = CreateConnection(display =>
        {
            display.DisplayMode = DisplayMode.AllMonitors;
        });

        var command = _builder.Build(connection, "MacFreeRDP");

        command.Arguments.Should().ContainInOrder("/f", "/multimon", "/dynamic-resolution", "/clipboard:direction-to:all,files-to:all");
        command.Arguments.Should().NotContain(argument => argument.StartsWith("/monitors:", StringComparison.Ordinal));
    }

    [Fact]
    public void Selected_monitors_command_keeps_monitor_order()
    {
        var connection = CreateConnection(display =>
        {
            display.DisplayMode = DisplayMode.SelectedMonitors;
            display.SelectedMonitorIds = [0, 1];
        });

        var command = _builder.Build(connection, "MacFreeRDP");

        command.Preview.Should().Be("MacFreeRDP /v:192.168.1.50:3389 /u:testuser /f /floatbar:sticky:on,default:visible,show:fullscreen /multimon /monitors:0,1 /dynamic-resolution /clipboard:direction-to:all,files-to:all");
    }

    [Fact]
    public void Fullscreen_floatbar_can_be_disabled()
    {
        var connection = CreateConnection(display =>
        {
            display.DisplayMode = DisplayMode.Fullscreen;
            display.EnableFullscreenFloatbar = false;
        });

        var command = _builder.Build(connection, "MacFreeRDP");

        command.Arguments.Should().Contain("/f");
        command.Arguments.Should().NotContain(argument => argument.StartsWith("/floatbar", StringComparison.Ordinal));
    }

    [Fact]
    public void Fixed_resolution_command_uses_width_and_height()
    {
        var connection = CreateConnection(display =>
        {
            display.ResolutionMode = ResolutionMode.Fixed;
            display.Width = 1600;
            display.Height = 900;
        });

        var command = _builder.Build(connection, "MacFreeRDP");

        command.Arguments.Should().ContainInOrder("/w:1600", "/h:900");
        command.Arguments.Should().NotContain("/dynamic-resolution");
    }

    [Fact]
    public void Clipboard_disabled_command_omits_clipboard_argument()
    {
        var connection = CreateConnection(display =>
        {
            display.EnableClipboard = false;
        });

        var command = _builder.Build(connection, "MacFreeRDP");

        command.Arguments.Should().NotContain(argument => argument.StartsWith("/clipboard", StringComparison.Ordinal));
    }

    [Fact]
    public void Certificate_ignore_is_only_added_when_enabled()
    {
        var disabled = _builder.Build(CreateConnection(), "MacFreeRDP");
        var enabled = _builder.Build(CreateConnection(display => display.IgnoreCertificateWarning = true), "MacFreeRDP");

        disabled.Arguments.Should().NotContain("/cert:ignore");
        enabled.Arguments.Should().Contain("/cert:ignore");
    }

    [Fact]
    public void Drive_redirection_uses_home_drive_share()
    {
        var command = _builder.Build(CreateConnection(display => display.EnableDriveRedirection = true), "MacFreeRDP");

        command.Arguments.Should().Contain("+home-drive");
        command.Arguments.Should().NotContain("/drives");
    }

    [Fact]
    public void Password_is_never_included_in_command_preview()
    {
        const string password = "super-secret-password";
        var connection = CreateConnection();

        var command = _builder.Build(connection, "MacFreeRDP");

        command.Preview.Should().NotContain(password);
        command.Preview.Should().NotContain("/p:");
    }

    [Fact]
    public void Stdin_password_mode_adds_only_safe_preview_argument()
    {
        const string password = "super-secret-password";
        var connection = CreateConnection();

        var command = _builder.Build(connection, "MacFreeRDP").WithAdditionalArgument("/from-stdin");

        command.Arguments.Should().Contain("/from-stdin");
        command.Preview.Should().Contain("/from-stdin");
        command.Preview.Should().NotContain(password);
        command.Preview.Should().NotContain("/p:");
    }

    private static Connection CreateConnection(Action<ConnectionDisplaySetting>? configure = null)
    {
        var connectionId = Guid.NewGuid();
        var display = new ConnectionDisplaySetting
        {
            ConnectionId = connectionId,
            DisplayMode = DisplayMode.Windowed,
            ResolutionMode = ResolutionMode.Dynamic,
            EnableClipboard = true
        };
        configure?.Invoke(display);

        return new Connection
        {
            Id = connectionId,
            Name = "Lab PC",
            Host = "192.168.1.50",
            Port = 3389,
            Username = "testuser",
            DisplaySettings = display
        };
    }
}

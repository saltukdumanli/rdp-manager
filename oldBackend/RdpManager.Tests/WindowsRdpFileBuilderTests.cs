using FluentAssertions;
using RdpManager.Core.Entities;
using RdpManager.Core.Enums;
using RdpManager.Infrastructure.Services;

namespace RdpManager.Tests;

public sealed class WindowsRdpFileBuilderTests
{
    [Fact]
    public void Selected_monitors_are_written_to_rdp_file()
    {
        var connection = CreateConnection(display =>
        {
            display.DisplayMode = DisplayMode.SelectedMonitors;
            display.SelectedMonitorIds = [1, 3, 2];
            display.EnableClipboard = true;
            display.EnableDriveRedirection = true;
            display.EnableAudio = true;
        });
        connection.Domain = "ACME";

        var content = WindowsRdpFileBuilder.Build(connection);

        content.Should().Contain("full address:s:server01.example.com:3390");
        content.Should().Contain("username:s:ACME\\saltuk");
        content.Should().Contain("screen mode id:i:2");
        content.Should().Contain("use multimon:i:1");
        content.Should().Contain("selectedmonitors:s:1,3,2");
        content.Should().Contain("redirectclipboard:i:1");
        content.Should().Contain("drivestoredirect:s:*");
        content.Should().Contain("audiomode:i:0");
    }

    [Fact]
    public void Windowed_fixed_resolution_uses_desktop_size()
    {
        var connection = CreateConnection(display =>
        {
            display.DisplayMode = DisplayMode.Windowed;
            display.ResolutionMode = ResolutionMode.Fixed;
            display.Width = 1600;
            display.Height = 900;
            display.EnableClipboard = false;
            display.EnableAudio = false;
        });

        var content = WindowsRdpFileBuilder.Build(connection);

        content.Should().Contain("screen mode id:i:1");
        content.Should().Contain("use multimon:i:0");
        content.Should().Contain("dynamic resolution:i:0");
        content.Should().Contain("desktopwidth:i:1600");
        content.Should().Contain("desktopheight:i:900");
        content.Should().Contain("redirectclipboard:i:0");
        content.Should().Contain("audiomode:i:2");
    }

    [Fact]
    public void Credential_target_uses_termsrv_host_and_port()
    {
        var connection = CreateConnection();

        WindowsRdpFileBuilder.BuildCredentialTarget(connection).Should().Be("TERMSRV/server01.example.com:3390");
        WindowsRdpFileBuilder.BuildUsername(connection).Should().Be("saltuk");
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
            Name = "Server 01",
            Host = "server01.example.com",
            Port = 3390,
            Username = "saltuk",
            DisplaySettings = display
        };
    }
}

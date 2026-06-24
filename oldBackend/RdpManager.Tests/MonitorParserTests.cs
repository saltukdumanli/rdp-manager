using FluentAssertions;
using RdpManager.Core.Services;

namespace RdpManager.Tests;

public sealed class MonitorParserTests
{
    private readonly MonitorParser _parser = new();

    [Fact]
    public void Example_output_parse()
    {
        const string output = """
        Monitor 0 - Built-in Display 1512x982+0+0 primary
        Monitor 1 - "LG 27" 2560x1440+1512+0
        Monitor 2 - "Dell 24" 1920x1080+4072+0
        """;

        var result = _parser.Parse(output);

        result.Parsed.Should().BeTrue();
        result.Monitors.Should().HaveCount(3);
        result.Monitors[0].Id.Should().Be(0);
        result.Monitors[0].Width.Should().Be(1512);
        result.Monitors[0].Height.Should().Be(982);
        result.Monitors[0].IsPrimary.Should().BeTrue();
        result.Monitors[1].Name.Should().Be("LG 27");
        result.Monitors[2].X.Should().Be(4072);
    }

    [Fact]
    public void Homebrew_freerdp_3_output_parse()
    {
        const string output = """
        listing 3 monitors:
             * [1] [VX3276-QHD (2)] 2560x1440	+0+0
               [2] [Built-in Retina Display] 1800x1169	+5120+271
               [3] [VX3276-QHD (1)] 2560x1440	+2560+0
        """;

        var result = _parser.Parse(output);

        result.Parsed.Should().BeTrue();
        result.Monitors.Should().HaveCount(3);
        result.Monitors.Select(monitor => monitor.Id).Should().Equal(1, 3, 2);
        result.Monitors[0].Id.Should().Be(1);
        result.Monitors[0].Name.Should().Be("VX3276-QHD (2)");
        result.Monitors[0].IsPrimary.Should().BeTrue();
        result.Monitors[1].Name.Should().Be("VX3276-QHD (1)");
        result.Monitors[1].X.Should().Be(2560);
        result.Monitors[2].Name.Should().Be("Built-in Retina Display");
        result.Monitors[2].X.Should().Be(5120);
    }

    [Fact]
    public void Parsed_monitors_are_ordered_left_to_right_before_id_order()
    {
        const string output = """
        Monitor 8 - "Right" 2560x1440+2560+0
        Monitor 2 - "Left" 2560x1440-2560+0
        Monitor 4 - "Primary" 2560x1440+0+0 primary
        Monitor 1 - "Manual fallback" 1920x1080
        """;

        var result = _parser.Parse(output);

        result.Parsed.Should().BeTrue();
        result.Monitors.Select(monitor => monitor.Id).Should().Equal(2, 4, 8, 1);
    }

    [Fact]
    public void Invalid_output_fallback_keeps_raw_output()
    {
        const string output = "freerdp returned a format this parser does not know";

        var result = _parser.Parse(output);

        result.Parsed.Should().BeFalse();
        result.Monitors.Should().BeEmpty();
        result.RawOutput.Should().Be(output);
        result.ErrorMessage.Should().NotBeNullOrWhiteSpace();
    }
}

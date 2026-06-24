using FluentAssertions;
using RdpManager.Core.Interfaces;
using RdpManager.Core.Services;

namespace RdpManager.Tests;

public sealed class PortTesterTests
{
    [Fact]
    public async Task Host_unreachable_timeout_returns_closed_result()
    {
        var tester = new PortTester(new FakePortConnector(false), new ConnectionValidator());

        var result = await tester.TestAsync("192.168.1.50", 3389, TimeSpan.FromMilliseconds(10), CancellationToken.None);

        result.IsOpen.Should().BeFalse();
        result.ErrorMessage.Should().Contain("timed out");
    }

    [Fact]
    public async Task Open_port_success_mock_returns_open_result()
    {
        var tester = new PortTester(new FakePortConnector(true), new ConnectionValidator());

        var result = await tester.TestAsync("127.0.0.1", 3389, TimeSpan.FromSeconds(1), CancellationToken.None);

        result.IsOpen.Should().BeTrue();
        result.ErrorMessage.Should().BeNull();
    }

    private sealed class FakePortConnector(bool result) : IPortConnector
    {
        public Task<bool> CanConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
            => Task.FromResult(result);
    }
}

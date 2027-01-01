using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DComEasy.Core.Connections;
using DComEasy.Windows.Connections;
using DComEasy.Windows.Network;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Tests.Connections;

public sealed class ConnectionNetworkPreflightTests
{
    [Fact]
    public async Task System_network_connects_to_the_selected_loopback_port()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var peer = await new SystemConnectionNetwork().ConnectAsync([IPAddress.Loopback], port, timeout.Token);
        Assert.Equal(IPAddress.Loopback, peer);
        using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
    }

    [Fact]
    public async Task Ping_timeout_does_not_block_an_open_rpc_port()
    {
        var network = new FakeNetwork { PingStatus = IPStatus.TimedOut };
        var result = await new ConnectionNetworkPreflight(network).RunAsync("server", default);

        Assert.Null(result.Failure);
        Assert.Equal(new[] { "DNS", "Ping", "TCP 135" }, result.Checks.Select(check => check.Name));
        Assert.False(result.Checks[1].Success);
        Assert.True(result.Checks[2].Success);
        Assert.Equal([135], network.ConnectedPorts);
        var rpc = new InspectionItem("Target", "RPC", "OK", InspectionStatus.Passed, null);
        var items = WindowsNetworkToolsService.SummarizeTarget("server", result, rpc);
        var ping = Assert.Single(items, item => item.Name == "Ping");
        Assert.Equal(InspectionStatus.Information, ping.Status);
        Assert.Contains("TimedOut", ping.Value);
        Assert.Contains("RPC", ping.Detail);
        var denied = rpc with { Status = InspectionStatus.Failed };
        Assert.Equal(InspectionStatus.Warning, WindowsNetworkToolsService.SummarizeTarget("server", result, denied)
            .Single(item => item.Name == "Ping").Status);
    }

    [Fact]
    public async Task Custom_port_is_probed_and_reported_before_com()
    {
        var network = new FakeNetwork();
        var probe = new OpcAutomationProbe(new ConnectionNetworkPreflight(network), (_, _) =>
            Task.FromResult(ProbeErrorClassifier.Succeeded(TimeSpan.Zero)));
        var result = await probe.RunAsync(new("server", "Test.Server", port: 5000), default);

        Assert.Equal([135, 5000], network.ConnectedPorts);
        Assert.Equal("TCP 5000", result.NetworkChecks[3].Name);
        Assert.True(result.Success);
    }

    [Fact]
    public async Task Custom_check_port_never_replaces_rpc_endpoint_mapper_135()
    {
        var network = new FakeNetwork();

        var result = await new ConnectionNetworkPreflight(network)
            .RunAsync("server", default, 5000);

        Assert.Equal(new[] { 135, 5000 }, network.ConnectedPorts);
        Assert.Equal(new[] { "DNS", "Ping", "TCP 135", "TCP 5000" },
            result.Checks.Select(check => check.Name));
    }

    [Fact]
    public async Task Failed_custom_port_does_not_hide_the_reachable_rpc_peer()
    {
        var network = new FakeNetwork { FailedPort = 5000 };
        var result = await new ConnectionNetworkPreflight(network).RunAsync("server", default, 5000);

        Assert.NotNull(result.Failure);
        Assert.Equal(IPAddress.Loopback, result.RpcAddress);
    }

    [Fact]
    public async Task Failed_135_is_reported_as_rpc_endpoint_and_skips_custom_port()
    {
        var network = new FakeNetwork { FailedPort = 135 };

        var result = await new ConnectionNetworkPreflight(network)
            .RunAsync("server", default, 5000);

        Assert.Equal(ProbeStage.RpcEndpoint, result.Failure?.Stage);
        Assert.Equal(new[] { 135 }, network.ConnectedPorts);
        Assert.Null(result.RpcAddress);
        var rpc = await WindowsNetworkToolsService.InspectRpcAsync("server", result, [], default);
        Assert.Equal(InspectionStatus.Information, rpc.Status);
        Assert.Equal("Backend.Network.RpcNoTcp", rpc.ValueText?.Key);
        Assert.Contains("135", result.Failure!.Message);
    }

    [Fact]
    public async Task Closed_rpc_port_blocks_com_and_preserves_successful_ping()
    {
        var network = new FakeNetwork { FailedPort = 135 };
        var result = await new ConnectionNetworkPreflight(network).RunAsync("server", default);

        Assert.Equal(ProbeStage.RpcEndpoint, result.Failure!.Stage);
        Assert.True(result.Checks[1].Success);
        Assert.False(result.Checks[2].Success);
    }

    [Fact]
    public async Task Name_resolution_failure_skips_ping_and_tcp()
    {
        var network = new FakeNetwork { DnsError = new SocketException((int)SocketError.HostNotFound) };
        var result = await new ConnectionNetworkPreflight(network).RunAsync("invalid", default);

        Assert.Equal(ProbeStage.NameResolution, result.Failure!.Stage);
        Assert.Single(result.Checks);
        var rpc = await WindowsNetworkToolsService.InspectRpcAsync("invalid", result, [], default);
        Assert.Equal(InspectionStatus.Information, rpc.Status);
        Assert.Equal("Backend.Network.RpcNoDns", rpc.ValueText?.Key);
        Assert.Equal(0, network.Pings);
        Assert.Empty(network.ConnectedPorts);
    }

    [Fact]
    public async Task Cancellation_is_not_reported_as_a_closed_port()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ConnectionNetworkPreflight(new FakeNetwork()).RunAsync("server", cancellation.Token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Network_checks_finish_before_com_and_closed_port_prevents_activation(bool portOpen)
    {
        var network = new FakeNetwork { FailedPort = portOpen ? null : 135 };
        var reported = false;
        var connected = false;
        var probe = new OpcAutomationProbe(new ConnectionNetworkPreflight(network), (_, _) =>
        {
            Assert.True(reported);
            connected = true;
            return Task.FromResult(ProbeErrorClassifier.Succeeded(TimeSpan.Zero));
        });
        var result = await probe.RunAsync(new("server", "Test.Server"), default, checks =>
        {
            Assert.Equal(3, checks.Count);
            reported = true;
            return Task.CompletedTask;
        });

        Assert.True(reported);
        Assert.Equal(portOpen, connected);
        Assert.Equal(portOpen, result.Success);
        Assert.Equal(3, result.NetworkChecks.Count);
    }

    private sealed class FakeNetwork : IConnectionNetwork
    {
        public IPStatus PingStatus { get; init; } = IPStatus.Success;
        public Exception? DnsError { get; init; }
        public int? FailedPort { get; init; }
        public int Pings { get; private set; }
        public List<int> ConnectedPorts { get; } = [];

        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken token) => DnsError is null
            ? Task.FromResult(new[] { IPAddress.Loopback }) : Task.FromException<IPAddress[]>(DnsError);

        public Task<(IPStatus Status, long Milliseconds)> PingAsync(IPAddress address, CancellationToken token)
        {
            Pings++;
            return Task.FromResult((PingStatus, 1L));
        }

        public Task<IPAddress> ConnectAsync(IPAddress[] addresses, int port, CancellationToken token)
        {
            ConnectedPorts.Add(port);
            return FailedPort == port
                ? Task.FromException<IPAddress>(new SocketException((int)SocketError.ConnectionRefused))
                : Task.FromResult(addresses[0]);
        }
    }
}

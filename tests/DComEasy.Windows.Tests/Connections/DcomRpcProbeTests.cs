using System.Net;
using System.Net.Sockets;
using DComEasy.Windows.Network;

namespace DComEasy.Windows.Tests.Connections;

public sealed class DcomRpcProbeTests
{
    private const string Accepted = "05000C03100000003C00000001000000B810B810010000000400313335000000" +
        "0100000000000000045D888AEB1CC9119FE808002B10486002000000";

    [Theory]
    [InlineData("05000203100000001C00000002000000040000000000000000000000", 0)]
    [InlineData("05000203100000001C00000002000000040000000000000005000000", 5)]
    [InlineData("0500030310000000200000000200000000000000000000000500000000000000", 5)]
    public async Task Distinguish_server_alive_from_denial_and_rpc_faults(string response, uint status)
    {
        Assert.Equal(status, await ProbeAsync(Accepted + response));
    }

    [Theory]
    [InlineData("485454502F312E3120323030204F4B0D")] // Non-RPC listener
    [InlineData("05000C0310000000FFFF000001000000")] // Oversized fragment
    [InlineData(Accepted + "05000203100000001C00000001000000040000000000000000000000")] // Wrong call
    [InlineData(Accepted + "050002031000000018000000020000000000000000000000")] // No status
    [InlineData(Accepted + "0500030310000000200000000200000000000000000000000000000000000000")] // Empty fault
    public async Task An_open_tcp_port_with_an_invalid_reply_cannot_pass(string reply)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => ProbeAsync(reply));
    }

    [Fact]
    public async Task Partial_reply_does_not_count_as_success()
    {
        await Assert.ThrowsAsync<EndOfStreamException>(() => ProbeAsync(Accepted + "05000203"));
    }

    [Fact]
    public async Task A_silent_listener_can_be_cancelled()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, cts.Token);
        using var peer = await listener.AcceptTcpClientAsync(cts.Token);
        var call = DcomRpcProbe.ServerAliveAsync(client.GetStream(), cts.Token);
        await peer.GetStream().ReadExactlyAsync(new byte[72], cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }

    private static async Task<uint> ProbeAsync(string reply)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, cts.Token);
        using var peer = await listener.AcceptTcpClientAsync(cts.Token);
        var call = DcomRpcProbe.ServerAliveAsync(client.GetStream(), cts.Token);
        await peer.GetStream().WriteAsync(Convert.FromHexString(reply), cts.Token);
        peer.Client.Shutdown(SocketShutdown.Send);
        return await call;
    }
}

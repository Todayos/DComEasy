using System.Net;
using System.Net.Sockets;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Network;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Tests.Connections;

public sealed class OpcPortTests
{
    private static readonly Guid Server = Guid.NewGuid();

    private static OperationResult<ConnectionProbeResult> Reply(bool ok, int? port, Guid? clsid = null,
        string code = "timeout", bool connected = true) =>
        OperationResult<ConnectionProbeResult>.Success(
            (ok ? ProbeErrorClassifier.Succeeded(TimeSpan.Zero) :
                ProbeErrorClassifier.ObservedFailure(ProbeStage.Timeout, code, "error", TimeSpan.Zero, null)) with
            { ResolvedClsid = clsid, RpcConnection = port is { } p ? new(p, connected) : null });

    [Fact]
    public async Task Blocked_enum_reports_only_observed_endpoint_and_skips_unresolved_service()
    {
        var calls = 0;
        var rows = await OpcPortDiagnostics.CheckAsync("192.0.2.1", "Vendor.Server", r =>
        {
            calls++;
            Assert.True(r.InspectRpcPort);
            Assert.Equal(OpcPortDiagnostics.ServerListClsid, r.Clsid);
            return Task.FromResult(Reply(false, 52126, connected: false));
        }, default);
        Assert.Equal(1, calls);
        Assert.Equal(InspectionStatus.Failed, rows[0].Status);
        Assert.Contains("52126", rows[0].Value);
        Assert.Equal(InspectionStatus.Unverified, rows[1].Status);
        Assert.DoesNotContain("52126", rows[1].Value);
    }

    [Fact]
    public async Task Each_run_uses_new_server_port_and_never_assumes_a_vendor()
    {
        foreach (var serverPort in new[] { 51828, 60259 })
        {
            var rows = await OpcPortDiagnostics.CheckAsync("192.0.2.1", "Vendor.Server", r =>
            {
                Assert.True(r.InspectRpcPort);
                if (r.Clsid == OpcPortDiagnostics.ServerListClsid)
                {
                    Assert.Equal("Vendor.Server", r.ProgId);
                    return Task.FromResult(Reply(true, 52000, Server));
                }
                Assert.Equal(Server, r.Clsid);
                return Task.FromResult(Reply(true, serverPort));
            }, default);
            Assert.All(rows, row => Assert.Equal(InspectionStatus.Passed, row.Status));
            Assert.Contains("52000", rows[0].Value);
            Assert.Contains(serverPort.ToString(), rows[1].Value);
        }
    }

    [Fact]
    public async Task Explicit_clsid_works_even_if_enum_is_denied_and_missing_port_is_not_guessed()
    {
        var rows = await OpcPortDiagnostics.CheckAsync("192.0.2.1", Server.ToString("B"), r =>
            Task.FromResult(r.Clsid == Server ? Reply(true, null) : Reply(false, null, code: "0x80070005")), default);
        Assert.Contains("0x80070005", rows[0].Value);
        Assert.Equal(InspectionStatus.Unverified, rows[1].Status);
        Assert.DoesNotContain("135", rows[1].Value);
    }

    [Fact]
    public async Task Connected_tcp_with_failed_com_is_not_reported_as_a_blocked_port()
    {
        var rows = await OpcPortDiagnostics.CheckAsync("192.0.2.1", "Vendor.Server", r =>
            Task.FromResult(r.Clsid == Server ? Reply(false, 51248, code: "0x80070005") :
                Reply(true, 51001, Server)), default);
        Assert.Equal(InspectionStatus.Failed, rows[1].Status);
        Assert.Contains("51248", rows[1].Value);
        Assert.Contains("0x80070005", rows[1].Value);
        Assert.Equal("Backend.Network.OpcDenied", rows[1].DetailText?.Key);
    }

    [Fact]
    public async Task Established_connection_and_unknown_port_do_not_claim_a_tcp_timeout()
    {
        var rows = await OpcPortDiagnostics.CheckAsync("192.0.2.1", Server.ToString(), r =>
            Task.FromResult(Reply(false, r.Clsid == Server ? null : 53421)), default);
        Assert.All(rows, row => Assert.DoesNotContain("连接超时", row.Value));
        Assert.Contains("53421", rows[0].Value);
        Assert.Equal("Backend.Network.CheckService", rows[0].DetailText?.Key);
        Assert.Equal("Backend.Network.CallTimeout", rows[0].ValueText?.Arguments.Last().Key);
        Assert.Equal("Backend.Network.CallTimeout", rows[1].ValueText?.Arguments.Last().Key);
    }

    [Theory]
    [InlineData("127.0.0.2")]
    [InlineData("::1")]
    public async Task Socket_evidence_is_scoped_to_the_probe_pid_and_target(string ip)
    {
        var peer = IPAddress.Parse(ip);
        using var listener = new TcpListener(peer, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var client = new TcpClient(peer.AddressFamily);
        if (peer.AddressFamily == AddressFamily.InterNetwork)
            client.Client.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        await client.ConnectAsync(peer, port);
        using var server = await listener.AcceptTcpClientAsync();
        var actual = ProbeTcpConnection.Find(System.Environment.ProcessId, [peer]);
        if (peer.Equals(IPAddress.IPv6Loopback))
            Assert.Null(actual); // Both ends have the same PID and address but different ports.
        else
        {
            Assert.True(actual is { Connected: true });
            Assert.Equal(port, actual.Port);
        }
        Assert.Null(ProbeTcpConnection.Find(-1, [peer]));
        Assert.Null(ProbeTcpConnection.Find(System.Environment.ProcessId, [IPAddress.Parse("192.0.2.1")]));
    }
}

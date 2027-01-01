using DComEasy.Core.Connections;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Tests.Connections;

public sealed class WindowsProbeProcessLauncherTests
{
    [Fact]
    public void Parent_timeout_result_does_not_claim_cleanup_was_running()
    {
        var limit = WindowsProbeProcessLauncher.TimeoutFor(new ConnectionProbeRequest("server", "Test.Server"));
        var result = WindowsProbeProcessLauncher.CreateTimeoutResult(limit);

        Assert.False(result.Success);
        Assert.Equal(ProbeStage.Timeout, result.Stage);
        Assert.Equal("timeout", result.Code);
        Assert.Equal(TimeSpan.FromSeconds(30), result.Elapsed);
    }

    [Fact]
    public void Parent_timeout_preserves_completed_network_checks()
    {
        NetworkCheckResult[] checks = [new("TCP 135", true, DComEasy.Core.Common.BackendText.B("Probe.PortOpen"))];
        var result = WindowsProbeProcessLauncher.CreateTimeoutResult(ConnectionProbeRequest.TestTimeout, checks);
        Assert.Same(checks, result.NetworkChecks);
        Assert.False(result.Success);
    }

    [Fact]
    public void Independent_rpc_checks_and_node_operations_keep_their_timeouts()
    {
        var request = new ConnectionProbeRequest("server", "Test.Server");
        Assert.Equal(TimeSpan.FromSeconds(8), WindowsProbeProcessLauncher.TimeoutFor(request with { InspectRpcPort = true }));
        var browse = request.ForNodes(OpcNodeOperation.Browse);
        var limit = WindowsProbeProcessLauncher.TimeoutFor(browse);
        Assert.Equal(TimeSpan.FromSeconds(60), limit);
        Assert.Equal(limit, WindowsProbeProcessLauncher.CreateTimeoutResult(limit).Elapsed);
    }
}

using DComEasy.Core.Environment;
using DComEasy.Windows.Network;
using System.Net;

namespace DComEasy.Windows.Tests.Connections;

public sealed class NetworkSummaryTests
{
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("::ffff:192.168.1.10", true)]
    [InlineData("192.168.1.11", false)]
    public void Local_target_detection_uses_resolved_addresses(string address, bool expected)
    {
        Assert.Equal(expected, WindowsNetworkToolsService.IsLocalTarget([IPAddress.Parse(address)],
            [IPAddress.Parse("192.168.1.10")]));
    }

    [Fact]
    public void Empty_and_mixed_dns_answers_do_not_trigger_local_inspection()
    {
        Assert.False(WindowsNetworkToolsService.IsLocalTarget([], []));
        Assert.False(WindowsNetworkToolsService.IsLocalTarget([IPAddress.Loopback, IPAddress.Parse("192.0.2.1")], []));
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task Local_target_keeps_listener_and_firewall_results(string host)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var items = await new WindowsNetworkToolsService().InspectAsync(host, 135, timeout.Token);
        Assert.Contains(items, item => item.CategoryText?.Key == "Backend.Network.Local" && item.Name == "TCP 135");
        var rpc = Assert.Single(items, item => item.NameText?.Key == "Backend.Network.Rpc");
        Assert.Equal(InspectionStatus.Passed, rpc.Status);
        Assert.Equal("Backend.Network.RpcLocal", rpc.ValueText?.Key);
        Assert.Same(items[0], rpc);
        Assert.Contains("IP", rpc.Detail);
        Assert.Contains(items, item => item.CategoryText?.Key == "Backend.Network.Local" && item.Name == "UDP 135");
    }
    [Fact]
    public async Task Remote_target_does_not_include_local_listeners_or_firewall()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var items = await new WindowsNetworkToolsService().InspectAsync("192.0.2.1", 135, timeout.Token);
        Assert.DoesNotContain(items, item => item.CategoryText?.Key == "Backend.Network.Local");
        Assert.Single(items, item => item.NameText?.Key == "Backend.Network.Rpc");
        Assert.Contains(items, item => item.Name == "TCP 135");
    }
    [Fact]
    public void Many_rules_produce_one_summary_and_only_active_profiles_are_shown()
    {
        var state = State(Enumerable.Range(0, 200).Select(i => Rule() with { Name = $"Rule {i}" }).ToArray());

        var items = WindowsNetworkToolsService.SummarizeFirewall(state, 135);

        Assert.Equal(2, items.Count);
        Assert.Equal("Backend.Firewall.Profile", items[0].NameText?.Key);
        Assert.Equal("Backend.Network.RuleCounts", items[1].ValueText?.Key);
        Assert.Contains("200", items[1].Value);
        Assert.Equal(InspectionStatus.Information, items[1].Status);
    }

    [Fact]
    public void Disabled_inactive_outbound_udp_and_other_port_rules_are_excluded()
    {
        var state = State([
            Rule(),
            Rule() with { Action = 0, Enabled = false },
            Rule() with { Action = 0, Profiles = 4 },
            Rule() with { Action = 0, Direction = 2 },
            Rule() with { Action = 0, Protocol = 17 },
            Rule() with { Action = 0, LocalPorts = "5000" }
        ]);

        var summary = WindowsNetworkToolsService.SummarizeFirewall(state, 135)[1];

        Assert.Equal(InspectionStatus.Information, summary.Status);
        Assert.Collection(summary.ValueText!.Arguments,
            allowed => Assert.Equal("1", allowed.Literal),
            blocked => Assert.Equal("0", blocked.Literal));
    }

    [Fact]
    public void Potential_block_and_restricted_policy_remain_visible_as_warnings()
    {
        var state = State([Rule() with { Action = 0, LocalPorts = "*", Protocol = 256 }]) with
        {
            ModifyState = 1,
            Profiles = [new(2, true, true, 0)]
        };

        var items = WindowsNetworkToolsService.SummarizeFirewall(state, 135);

        Assert.All(items, item => Assert.Equal(InspectionStatus.Warning, item.Status));
        Assert.NotNull(items[0].DetailText);
        Assert.Equal("Backend.Network.BlockRuleHint", items[1].DetailText?.Key);
    }

    [Fact]
    public void Missing_active_profile_is_reported_without_irrelevant_rules()
    {
        var items = WindowsNetworkToolsService.SummarizeFirewall(State([Rule()]) with { CurrentProfiles = 0 }, 135);

        var item = Assert.Single(items);
        Assert.Equal(InspectionStatus.Warning, item.Status);
        Assert.Equal("Backend.Network.NoActiveProfile", item.ValueText?.Key);
    }

    private static LocalFirewallRule Rule() => new("Test", "", true, 1, 1, 6, "135", 2, "", "", "*");
    private static LocalFirewallState State(LocalFirewallRule[] rules) =>
        new(2, 0, [new(1, true, false, 0), new(2, true, false, 0), new(4, true, false, 0)], rules);
}

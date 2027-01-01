using DComEasy.Core.Network;
using DComEasy.Windows.Network;

namespace DComEasy.Windows.Tests.Connections;

public sealed class FirewallPortManagerTests
{
    [Fact]
    public void Opening_a_port_adds_only_the_requested_rule_and_reuses_it_on_retry()
    {
        var store = new FakeFirewall();
        var manager = new FirewallPortManager(store);
        var request = new FirewallPortRequest(5000, PortProtocol.Tcp, FirewallProfiles.Current);
        var first = manager.Open(request, default);
        var second = manager.Open(request, default);

        Assert.True(first.Added);
        Assert.False(second.Added);
        var rule = Assert.Single(store.Rules);
        Assert.Equal(5000.ToString(), rule.LocalPorts);
        Assert.Equal(6, rule.Protocol);
        Assert.Equal(2, rule.Profiles);
        Assert.Equal(1, rule.Direction);
        Assert.Equal(1, rule.Action);
        Assert.True(rule.Enabled);
    }

    [Fact]
    public void A_conflicting_rule_is_not_overwritten()
    {
        var store = new FakeFirewall();
        var manager = new FirewallPortManager(store);
        var request = new FirewallPortRequest(5000, PortProtocol.Tcp, FirewallProfiles.Private);
        manager.Open(request, default);
        store.Rules[0] = store.Rules[0] with { Grouping = "User rules", Action = 0 };

        Assert.Throws<InvalidOperationException>(() => manager.Open(request, default));
        Assert.Equal(0, store.Rules[0].Action);
        Assert.Single(store.Rules);
    }

    [Fact]
    public void Missing_readback_does_not_report_success()
    {
        var manager = new FirewallPortManager(new FakeFirewall { IgnoreWrites = true });
        Assert.Throws<InvalidOperationException>(() =>
            manager.Open(new(5000, PortProtocol.Udp, FirewallProfiles.Private), default));
    }

    [Theory]
    [InlineData("135", 135, true)]
    [InlineData("80,5000-5010", 5005, true)]
    [InlineData("80,5000-5010", 5011, false)]
    [InlineData("*", 5000, true)]
    [InlineData("RPC", 135, false)]
    public void Port_matching_handles_explicit_ports_ranges_and_wildcards(string ports, int port, bool expected)
    {
        Assert.Equal(expected, FirewallPortManager.ContainsPort(ports, port));
    }

    private sealed class FakeFirewall : ILocalFirewall
    {
        public List<LocalFirewallRule> Rules { get; } = [];
        public bool IgnoreWrites { get; init; }
        public LocalFirewallState Read() => new(2, 0, [], Rules.ToArray());
        public void Add(LocalFirewallRule rule) { if (!IgnoreWrites) Rules.Add(rule); }
        public void Remove(string name) => Rules.RemoveAll(rule => rule.Name == name);
    }
}

using System.Runtime.InteropServices;
using DComEasy.Core.Network;
using DComEasy.Windows.Network;

namespace DComEasy.Windows.Tests.Connections;

public sealed class ScopedFirewallTests
{
    private const string Local = "192.168.100.2";
    private static InboundRule Rule(string source, string? ports = null, PortProtocol protocol = PortProtocol.Tcp)
        => new(Local, source, protocol, ports);

    [Theory]
    [InlineData("", null)]
    [InlineData("192.168.100.2", null)]
    [InlineData("192.168.100.1/28", null)]
    [InlineData("1.2.3", null)]
    [InlineData("0.0.0.0/0", null)]
    [InlineData("192.168.100.4-192.168.100.3", null)]
    [InlineData("192.168.100.3", "")]
    [InlineData("192.168.100.3", "0-100")]
    [InlineData("192.168.100.3", "65536")]
    [InlineData("192.168.100.3", "123-120")]
    [InlineData("192.168.100.3", "1,2")]
    public void Invalid_scope_never_expands_to_any(string source, string? ports) =>
        Assert.Throws<ArgumentException>(() => Rule(source, ports));

    [Fact]
    public void Normalizes_ranges_and_detects_overlaps()
    {
        var rule = Rule("192.168.100.16/28", "5000/5010");
        Assert.Equal("5000-5010", rule.Ports);
        Assert.Equal("192.168.100.31", rule.LastAddress);
        Assert.Equal(16L, rule.AddressCount);
        Assert.Equal(11, rule.PortCount);
        Assert.True(rule.Overlaps(Rule("192.168.100.10-192.168.100.16", "5010")));
        Assert.False(rule.Overlaps(Rule("192.168.100.31", "5011")));
        Assert.False(rule.Overlaps(Rule("192.168.100.20", "5000", PortProtocol.Udp)));
        Assert.False(rule.Overlaps(Rule("192.168.100.32", "5000")));
        Assert.True(Rule("192.168.100.3/32").Overlaps(Rule("192.168.100.3")));
    }

    [Fact]
    public void Rule_names_are_valid_for_Windows_policy_for_both_OPC_and_custom_ports()
    {
        var store = new Store();
        var requested = new[] { Rule("192.168.100.1"), Rule("192.168.100.16/28", "5000-5010") };
        var manager = new ScopedFirewall(store);
        manager.Apply(requested.Select(r => new FirewallChange(r, false)).ToArray(), [Local], default);
        Assert.Equal(3, store.Rules.Count);
        Assert.All(store.Rules, rule => Assert.DoesNotContain('|', rule.Name));
        Assert.Equal(requested.OrderBy(r => r.Source), manager.Read([Local]).Rules.OrderBy(r => r.Source));
    }

    [Fact]
    public void Opc_clients_are_independent_and_only_owned_rules_are_removed()
    {
        var store = new Store();
        var manager = new ScopedFirewall(store);
        var first = Rule("192.168.100.1");
        var second = Rule("192.168.100.3");
        manager.Apply([new(first, false), new(second, false)], [Local], default);
        Assert.Equal(4, store.Rules.Count);
        Assert.All(store.Rules, r =>
        {
            Assert.Equal(Local, r.LocalAddresses);
            Assert.Equal(2, r.Profiles);
            Assert.Equal(6, r.Protocol);
            Assert.Contains(r.LocalPorts, new[] { "RPC-EPMap", "RPC" });
            Assert.Contains(r.RemoteAddresses, new[] { first.Source, second.Source });
        });
        var other = store.Rules[0] with { Name = "Existing admin rule", Grouping = "" };
        store.Rules.Add(other);
        manager.Apply([new(first, true)], [Local], default);
        Assert.Equal(second, Assert.Single(manager.Read([Local]).Rules));
        Assert.Equal(3, store.Rules.Count);
        Assert.Contains(other, store.Rules);
        Assert.Throws<ArgumentException>(() => manager.Apply([new(second, false)], [Local], default));
        Assert.Equal(3, store.Rules.Count);
    }

    [Fact]
    public void Partial_write_is_rolled_back_and_a_modified_rule_is_protected()
    {
        var store = new Store { FailSecond = true };
        var manager = new ScopedFirewall(store);
        var rule = Rule("192.168.100.1");
        Assert.Throws<InvalidOperationException>(() => manager.Apply([new(rule, false)], [Local], default));
        Assert.Empty(store.Rules);
        store.FailSecond = false;
        manager.Apply([new(rule, false)], [Local], default);
        store.Rules[1] = store.Rules[1] with { RemoteAddresses = "*" };
        Assert.Throws<InvalidOperationException>(() => manager.Apply([new(rule, true)], [Local], default));
        Assert.Equal(2, store.Rules.Count);
    }

    [Fact]
    public void Failed_replacement_restores_removed_rule_and_preserves_other_clients()
    {
        var store = new Store();
        var manager = new ScopedFirewall(store);
        var original = Rule("192.168.100.3", "4840");
        var other = Rule("192.168.100.4", "4840");
        manager.Apply([new(original, false), new(other, false)], [Local], default);
        store.FailSecond = true;
        Assert.Throws<InvalidOperationException>(() => manager.Apply(
            [new(original, true), new(Rule("192.168.100.5"), false)], [Local], default));
        var saved = manager.Read([Local]).Rules;
        Assert.Equal(2, saved.Count);
        Assert.Contains(original, saved);
        Assert.Contains(other, saved);
    }

    [Fact]
    public void Disconnected_local_address_does_not_redirect_rules_to_another_adapter()
    {
        var store = new Store();
        var manager = new ScopedFirewall(store);
        Assert.Throws<InvalidOperationException>(() => manager.Apply(
            [new(Rule("192.168.100.1"), false)], ["192.168.80.1"], default));
        Assert.Empty(store.Rules);
    }

    [Fact]
    public void Ranges_and_rpc_keywords_roundtrip_in_detached_Windows_objects()
    {
        if (!OperatingSystem.IsWindows()) return;
        var store = new Store { Detached = true };
        var manager = new ScopedFirewall(store);
        var rules = new[] { Rule("192.168.100.3"), Rule("192.168.100.16/28", "5000/5010"),
            Rule("192.168.100.40-192.168.100.48", "4840", PortProtocol.Udp) };
        manager.Apply(rules.Select(r => new FirewallChange(r, false)).ToArray(), [Local], default);
        Assert.Equal(rules.OrderBy(r => r.Source), manager.Read([Local]).Rules.OrderBy(r => r.Source));
        manager.Apply(rules.Select(r => new FirewallChange(r, true)).ToArray(), [Local], default);
        Assert.Empty(store.Rules);
    }

    private sealed class Store : ILocalFirewall
    {
        internal List<LocalFirewallRule> Rules { get; } = [];
        internal bool FailSecond { get; set; }
        internal bool Detached { get; init; }
        public LocalFirewallState Read() => new(2, 0, [], Rules.ToArray());
        public void Remove(string name) => Rules.RemoveAll(r => r.Name == name);
        public void Add(LocalFirewallRule rule)
        {
            if (FailSecond && Rules.Count == 1)
            {
                FailSecond = false;
                throw new InvalidOperationException();
            }
            if (!Detached) { Rules.Add(rule); return; }
            var instance = WindowsLocalFirewall.CreateRule(rule);
            try { Rules.Add(WindowsLocalFirewall.ReadRule(instance)); }
            finally { Marshal.FinalReleaseComObject(instance); }
        }
    }
}

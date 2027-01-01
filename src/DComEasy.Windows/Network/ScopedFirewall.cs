using System.Net;
using DComEasy.Core.Network;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.Network;

internal sealed class ScopedFirewall(ILocalFirewall firewall)
{
    private const string Group = "DComEasy.Inbound";
    private static InvalidOperationException Conflict(string name) =>
        TextException<InvalidOperationException>(B("Network.RuleConflict", name));

    private static IEnumerable<LocalFirewallRule> Definitions(InboundRule rule, int profiles)
    {
        // Windows rejects '|' when adding a rule to policy. Normalized addresses and ports contain no spaces.
        var prefix = $"{Group} {profiles} {rule.LocalIp} {rule.Source} {rule.Protocol}";
        foreach (var port in rule.Ports is string range ? new[] { range } : new[] { "RPC-EPMap", "RPC" })
            yield return new($"{prefix} {port}", Group, true, 1, 1, (int)rule.Protocol, port,
                profiles, "", "", rule.Source, rule.LocalIp);
    }

    // COM returns CIDR as dotted masks and can append a comma to RPC keywords.
    private static string WindowsAddress(string source)
    {
        if (source.Contains('-')) return source;
        var parts = source.Split('/');
        var bits = parts.Length == 1 ? 32 : int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        var mask = uint.MaxValue << (32 - bits);
        return parts[0] + "/" + new IPAddress(BitConverter.GetBytes(IPAddress.HostToNetworkOrder((int)mask)));
    }

    private static bool Exists(LocalFirewallState state, LocalFirewallRule expected)
    {
        var matches = state.Rules.Where(r => string.Equals(r.Name, expected.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0) return false;
        var rule = matches[0];
        if (matches.Length != 1 || (rule with
            {
                LocalPorts = rule.LocalPorts.TrimEnd(','),
                LocalAddresses = rule.LocalAddresses == WindowsAddress(expected.LocalAddresses) ? expected.LocalAddresses : rule.LocalAddresses,
                RemoteAddresses = rule.RemoteAddresses == WindowsAddress(expected.RemoteAddresses) ? expected.RemoteAddresses : rule.RemoteAddresses
            }) != expected) throw Conflict(expected.Name);
        return true;
    }

    public FirewallSnapshot Read(string[] addresses) => Snapshot(firewall.Read(), addresses);

    private static FirewallSnapshot Snapshot(LocalFirewallState state, string[] addresses)
    {
        var profiles = state.CurrentProfiles & 7;
        if (profiles == 0) throw TextException<InvalidOperationException>(B("Network.NoProfile"));
        var saved = new HashSet<InboundRule>();
        foreach (var row in state.Rules.Where(r => r.Grouping == Group && r.Profiles == profiles))
        {
            var parts = row.Name.Split(' ');
            if (parts.Length != 6 || parts[0] != Group || !addresses.Contains(parts[2])) continue;
            var rule = new InboundRule(parts[2], parts[3], parts[4] == "Tcp" ? PortProtocol.Tcp : PortProtocol.Udp,
                parts[5] is "RPC" or "RPC-EPMap" ? null : parts[5]);
            if (!saved.Add(rule)) continue;
            foreach (var expected in Definitions(rule, profiles))
                if (!Exists(state, expected)) throw Conflict(expected.Name);
        }
        return new(addresses, saved.ToArray(), state.Rules.Any(r => r.Grouping == "DComEasy.PortRules"
            && r.Enabled && r.RemoteAddresses == "*" && (r.Profiles & profiles) != 0));
    }

    public FirewallSnapshot Apply(IReadOnlyList<FirewallChange> changes, string[] addresses, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var before = firewall.Read();
        if (before.ModifyState != 0) throw TextException<InvalidOperationException>(B("Network.PolicyRestricted"));
        var profiles = before.CurrentProfiles & 7;
        var final = Snapshot(before, addresses).Rules.ToList();
        var writes = new List<(LocalFirewallRule Rule, bool Remove)>();
        foreach (var change in changes.OrderByDescending(c => c.Remove))
        {
            var rule = change.Rule;
            if (!addresses.Contains(rule.LocalIp)) throw Conflict(rule.LocalIp);
            if (change.Remove)
            {
                if (!final.Remove(rule)) throw Conflict(rule.Source);
            }
            else
            {
                if (final.Any(rule.Overlaps)) throw TextException<ArgumentException>(B("Firewall.Overlap", rule.Source));
                final.Add(rule);
            }
            foreach (var definition in Definitions(rule, profiles))
            {
                if (Exists(before, definition) != change.Remove) throw Conflict(definition.Name);
                writes.Add((definition, change.Remove));
            }
        }

        var undo = new Stack<(LocalFirewallRule Rule, bool Remove)>();
        try
        {
            foreach (var (rule, remove) in writes)
            {
                token.ThrowIfCancellationRequested();
                if (remove) firewall.Remove(rule.Name);
                else firewall.Add(rule);
                undo.Push((rule, remove));
            }
            var after = firewall.Read();
            foreach (var (rule, remove) in writes)
                if (Exists(after, rule) == remove) throw TextException<InvalidOperationException>(B("Network.RuleReadback", rule.Name));
            return Snapshot(after, addresses);
        }
        catch (Exception failure)
        {
            Exception? recovery = null;
            foreach (var (rule, removed) in undo)
            {
                try
                {
                    if (Exists(firewall.Read(), rule) == removed) continue;
                    if (removed) firewall.Add(rule);
                    else firewall.Remove(rule.Name);
                }
                catch (Exception ex) { recovery = ex; }
            }
            if (recovery is not null) throw TextException<InvalidOperationException>(B("Firewall.Rollback", failure, recovery));
            throw;
        }
    }
}

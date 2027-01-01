using static DComEasy.Core.Common.BackendText;
using DComEasy.Core.Network;

namespace DComEasy.Windows.Network;

internal sealed record LocalFirewallRule(string Name, string Grouping, bool Enabled, int Direction,
    int Action, int Protocol, string LocalPorts, int Profiles, string Application, string Service,
    string RemoteAddresses, string LocalAddresses = "*", string RemotePorts = "*", string InterfaceTypes = "All");
internal sealed record FirewallProfileState(int Profile, bool Enabled, bool BlockAllInbound, int DefaultInbound);
internal sealed record LocalFirewallState(int CurrentProfiles, int ModifyState,
    IReadOnlyList<FirewallProfileState> Profiles, IReadOnlyList<LocalFirewallRule> Rules);

internal interface ILocalFirewall
{
    LocalFirewallState Read();
    void Add(LocalFirewallRule rule);
    void Remove(string name);
}

internal sealed class FirewallPortManager(ILocalFirewall firewall)
{
    private const string Group = "DComEasy.PortRules";

    internal FirewallPortOutcome Open(FirewallPortRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var state = firewall.Read();
        var profiles = request.Profiles == FirewallProfiles.Current ? state.CurrentProfiles & 7 : (int)request.Profiles;
        if (profiles == 0) throw TextException<InvalidOperationException>(B("Network.NoProfile"));
        if (state.ModifyState != 0) throw TextException<InvalidOperationException>(B("Network.PolicyRestricted"));
        var name = $"DComEasy {request.Protocol.ToString().ToUpperInvariant()} {request.Port} Inbound ({profiles})";
        var expected = new LocalFirewallRule(name, Group, true, 1, 1, (int)request.Protocol,
            request.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), profiles, "", "", "*");
        var matches = state.Rules.Where(rule => rule.Name == name).ToArray();
        if (matches.Length > 0)
        {
            if (matches.Length != 1 || matches[0] != expected)
                throw TextException<InvalidOperationException>(B("Network.RuleConflict", name));
            return new(name, false, (FirewallProfiles)profiles);
        }
        token.ThrowIfCancellationRequested();
        firewall.Add(expected);
        // Once the rule is added, finish the readback even if cancellation was requested.
        if (!firewall.Read().Rules.Any(rule => rule == expected))
            throw TextException<InvalidOperationException>(B("Network.RuleReadback", name));
        return new(name, true, (FirewallProfiles)profiles);
    }

    internal static bool ContainsPort(string ports, int port) => ports.Split(',', StringSplitOptions.TrimEntries)
        .Any(part => part == "*" || int.TryParse(part, out var number) && number == port
            || part.Split('-') is [var first, var last] && int.TryParse(first, out var lower)
                && int.TryParse(last, out var upper) && lower <= port && port <= upper);
}

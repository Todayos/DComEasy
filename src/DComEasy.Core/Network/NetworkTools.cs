using DComEasy.Core.Common;
using DComEasy.Core.Environment;

namespace DComEasy.Core.Network;

public enum PortProtocol { Tcp = 6, Udp = 17 }
[Flags]
public enum FirewallProfiles { Current = 0, Domain = 1, Private = 2, Public = 4 }

public sealed record FirewallPortRequest
{
    public FirewallPortRequest(int port, PortProtocol protocol, FirewallProfiles profiles)
    {
        if (port is < 1 or > 65535)
            throw BackendText.TextException<ArgumentException>(BackendText.B("Probe.InvalidPort"));
        if (protocol is not (PortProtocol.Tcp or PortProtocol.Udp)) throw new ArgumentOutOfRangeException(nameof(protocol));
        if ((int)profiles < 0 || ((int)profiles & ~7) != 0) throw new ArgumentOutOfRangeException(nameof(profiles));
        Port = port;
        Protocol = protocol;
        Profiles = profiles;
    }
    public int Port { get; }
    public PortProtocol Protocol { get; }
    public FirewallProfiles Profiles { get; }
}

public sealed record FirewallPortOutcome(string RuleName, bool Added, FirewallProfiles Profiles);

public interface INetworkToolsService
{
    Task<FirewallSnapshot> ReadFirewallAsync(CancellationToken token);
    Task<FirewallSnapshot> ApplyFirewallAsync(IReadOnlyList<FirewallChange> changes, CancellationToken token);
    Task<IReadOnlyList<InspectionItem>> InspectAsync(string host, int port, CancellationToken token);
    Task<FirewallPortOutcome> OpenLocalPortAsync(FirewallPortRequest request, CancellationToken token);
}

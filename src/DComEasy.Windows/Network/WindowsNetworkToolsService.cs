using static DComEasy.Core.Common.BackendText;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net;
using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Network;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Network;

public sealed class WindowsNetworkToolsService : INetworkToolsService
{
    public async Task<IReadOnlyList<InspectionItem>> InspectAsync(string host, int port, CancellationToken token)
    {
        var request = new ConnectionProbeRequest(host, "Network", port: port);
        var remote = await new ConnectionNetworkPreflight().RunAsync(request.Host, token, port).ConfigureAwait(false);
        var localAddresses = remote.ResolvedAddresses.Length == 0 ? [] : NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Select(address => address.Address).ToArray();
        var rpc = await InspectRpcAsync(request.Host, remote, localAddresses, token).ConfigureAwait(false);
        var result = SummarizeTarget(request.Host, remote, rpc);
        if (IsLocalTarget(remote.ResolvedAddresses, localAddresses))
            result.AddRange(await Task.Run(() => InspectLocal(port, token), token).ConfigureAwait(false));
        return result;
    }

    internal static List<InspectionItem> SummarizeTarget(string host, NetworkPreflightResult remote, InspectionItem rpc)
    {
        var target = B("Network.Target", host);
        var result = new List<InspectionItem>();
        foreach (var check in remote.Checks)
        {
            if (check is { Name: "DNS", Success: true }) continue;
            if (rpc.Status == InspectionStatus.Passed && check is
                { Name: "Ping", Success: false, Detail: { Key: "Backend.Probe.PingNoReply", Arguments: [var reason] } })
            {
                result.Add(new(target, "Ping", B("Network.PingNoReply", reason),
                    InspectionStatus.Information, B("Network.PingOptional")));
                continue;
            }
            result.Add(new(target, check.Name, check.Detail,
                check.Success ? InspectionStatus.Passed : check.Name == "Ping" ? InspectionStatus.Warning : InspectionStatus.Failed,
                !check.Success && check.Name != "Ping" ? remote.Failure?.SuggestionText : null));
        }
        result.Insert(remote.RpcAddress is null ? result.Count : 0, rpc);
        return result;
    }

    internal static async Task<InspectionItem> InspectRpcAsync(string host, NetworkPreflightResult remote,
        IReadOnlyList<IPAddress> localAddresses, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var name = B("Network.Rpc");
        if (remote.RpcAddress is not { } peer)
            return new(B("Network.Target", host), name,
                B(remote.ResolvedAddresses.Length == 0 ? "Network.RpcNoDns" : "Network.RpcNoTcp"),
                InspectionStatus.Information, null);

        var target = B("Network.Target", peer);
        var local = IsLocalTarget([peer], localAddresses);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var client = new TcpClient(peer.AddressFamily);
            await client.ConnectAsync(peer, 135, limit.Token).ConfigureAwait(false);
            var status = await DcomRpcProbe.ServerAliveAsync(client.GetStream(), limit.Token).ConfigureAwait(false);
            if (status != 0)
                return new(target, name, B(status is 5 or 0x80070005 ? "Network.RpcDenied" : "Network.RpcFault",
                    $"0x{status:X8}"), InspectionStatus.Failed, B("Network.RpcHelp"));
            return new(target, name, B(local ? "Network.RpcLocal" : "Network.RpcRemote"),
                InspectionStatus.Passed, B(local ? "Network.RpcLocalHint" : "Network.RpcRemoteHint"));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new(target, name, B("Network.RpcTimeout"), InspectionStatus.Failed, B("Network.RpcHelp"));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or SocketException)
        {
            token.ThrowIfCancellationRequested();
            return new(target, name, B(ex is InvalidDataException ? "Network.RpcInvalid" : "Network.RpcDisconnected"),
                InspectionStatus.Failed, B("Network.RpcHelp"));
        }
    }

    internal static bool IsLocalTarget(IReadOnlyList<IPAddress> target, IReadOnlyList<IPAddress> local)
    {
        static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        var localSet = local.Select(Normalize).ToHashSet();
        // A mixed local/remote DNS answer must not be labelled as a local inspection.
        return target.Count > 0 && target.All(address => IPAddress.IsLoopback(Normalize(address))
            || localSet.Contains(Normalize(address)));
    }

    private static string[] LocalIPv4() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
        .Select(a => a.Address.ToString()).Distinct().ToArray();

    public Task<FirewallSnapshot> ReadFirewallAsync(CancellationToken token) =>
        Task.Run(() => new ScopedFirewall(new WindowsLocalFirewall()).Read(LocalIPv4()), token);

    public Task<FirewallSnapshot> ApplyFirewallAsync(IReadOnlyList<FirewallChange> changes, CancellationToken token) =>
        Task.Run(() => new ScopedFirewall(new WindowsLocalFirewall()).Apply(changes, LocalIPv4(), token), token);

    public Task<FirewallPortOutcome> OpenLocalPortAsync(FirewallPortRequest request, CancellationToken token) =>
        Task.Run(() => new FirewallPortManager(new WindowsLocalFirewall()).Open(request, token), token);

    private static IReadOnlyList<InspectionItem> InspectLocal(int port, CancellationToken token)
    {
        var items = new List<InspectionItem>();
        var local = B("Network.Local");
        void Read(string item, Action action)
        {
            token.ThrowIfCancellationRequested();
            try { action(); }
            catch (Exception exception) when (exception is not OperationCanceledException)
            { items.Add(new(local, B(item), B("State.ReadFailed"), InspectionStatus.Failed, FromException(exception))); }
        }
        Read("Network.Listeners", () =>
        {
            var ip = IPGlobalProperties.GetIPGlobalProperties();
            foreach (var (protocol, endpoints) in new[] { ("TCP", ip.GetActiveTcpListeners()), ("UDP", ip.GetActiveUdpListeners()) })
            {
                var matching = endpoints.Where(endpoint => endpoint.Port == port).ToArray();
                items.Add(new(local, protocol + " " + port, matching.Length == 0 ? B("State.NotListening")
                    : B("Network.Listening"), InspectionStatus.Information,
                    matching.Length == 0 ? B("Network.ListenScope") : null));
            }
        });
        Read("Category.Firewall", () => items.AddRange(SummarizeFirewall(new WindowsLocalFirewall().Read(), port)));
        return items;
    }

    internal static IReadOnlyList<InspectionItem> SummarizeFirewall(LocalFirewallState firewall, int port)
    {
        var items = new List<InspectionItem>();
        var local = B("Network.Local");
        var profiles = firewall.Profiles.Where(profile => (firewall.CurrentProfiles & profile.Profile) != 0).ToArray();
        if (profiles.Length == 0)
        {
            items.Add(new(local, B("Category.Firewall"), B("Network.NoActiveProfile"), InspectionStatus.Warning, null));
            return items;
        }
        foreach (var profile in profiles)
        {
            var hints = new List<DComEasy.Core.Localization.LocalizedText>();
            if (profile.Enabled && profile.BlockAllInbound) hints.Add(B("Network.BlockAll"));
            if (firewall.ModifyState != 0) hints.Add(B("Network.PolicyRestricted"));
            items.Add(new(local, B("Firewall.Profile", B("Firewall." + ProfileKey(profile.Profile))),
                profile.Enabled ? B("State.Enabled") : B("State.Disabled"),
                hints.Count > 0 ? InspectionStatus.Warning : InspectionStatus.Information,
                hints.Count > 0 ? JoinText(" / ", hints) : null));
        }
        // Count candidate TCP rules only; app/address restrictions still determine whether they apply.
        var matches = firewall.Rules.Where(rule => rule.Enabled && rule.Direction == 1 && rule.Protocol is 6 or 256
            && (rule.Profiles & firewall.CurrentProfiles) != 0
            && FirewallPortManager.ContainsPort(rule.LocalPorts, port)).ToArray();
        var blocked = matches.Count(rule => rule.Action == 0);
        items.Add(new(local, B("Network.TcpRules", port),
            B("Network.RuleCounts", matches.Count(rule => rule.Action == 1), blocked),
            blocked > 0 ? InspectionStatus.Warning : InspectionStatus.Information,
            B(blocked > 0 ? "Network.BlockRuleHint" : "Network.RuleSummaryHint")));
        return items;
    }

    private static string ProfileKey(int profile) => profile switch { 1 => "Domain", 2 => "Private", _ => "Public" };
}

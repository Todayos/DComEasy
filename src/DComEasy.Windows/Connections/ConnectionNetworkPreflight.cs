using static DComEasy.Core.Common.BackendText;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DComEasy.Core.Connections;

namespace DComEasy.Windows.Connections;

internal interface IConnectionNetwork
{
    Task<IPAddress[]> ResolveAsync(string host, CancellationToken token);
    Task<(IPStatus Status, long Milliseconds)> PingAsync(IPAddress address, CancellationToken token);
    Task<IPAddress> ConnectAsync(IPAddress[] addresses, int port, CancellationToken token);
}

internal sealed record NetworkPreflightResult(
    IReadOnlyList<NetworkCheckResult> Checks, ConnectionProbeResult? Failure)
{
    internal IPAddress[] ResolvedAddresses { get; init; } = [];
    internal IPAddress? RpcAddress { get; init; }
}

internal sealed class ConnectionNetworkPreflight(IConnectionNetwork? network = null)
{
    private readonly IConnectionNetwork _network = network ?? new SystemConnectionNetwork();

    internal async Task<NetworkPreflightResult> RunAsync(string host, CancellationToken token, int port = 135)
    {
        token.ThrowIfCancellationRequested();
        var elapsed = Stopwatch.StartNew();
        var checks = new List<NetworkCheckResult>();
        IPAddress[] addresses;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            addresses = await _network.ResolveAsync(host, timeout.Token).ConfigureAwait(false);
            if (addresses.Length == 0) throw new SocketException((int)SocketError.HostNotFound);
            checks.Add(new("DNS", true, B("Probe.DnsResolved", string.Join(", ", addresses.Select(address => address.ToString())))));
        }
        catch (Exception exception) when (!token.IsCancellationRequested && exception is SocketException or ArgumentException or OperationCanceledException)
        {
            var detail = B("Probe.DnsFailed", FromException(exception));
            checks.Add(new("DNS", false, detail));
            return new(checks, ProbeErrorClassifier.ObservedFailure(ProbeStage.NameResolution,
                exception is SocketException socket ? socket.ErrorCode.ToString() : "dns", detail,
                elapsed.Elapsed, B("Probe.DnsCheck")));
        }

        // ICMP can be filtered independently of RPC. Record it without gating TCP/COM.
        var pings = await Task.WhenAll(addresses.Select(PingAsync)).ConfigureAwait(false);
        checks.Add(pings.FirstOrDefault(check => check.Success) ?? pings[0]);
        token.ThrowIfCancellationRequested();

        IPAddress? rpcAddress = null;
        var endpointFailure = await CheckTcpAsync(135, ProbeStage.RpcEndpoint, endpointMapper: true)
            .ConfigureAwait(false);
        if (endpointFailure is not null)
            return new(checks, endpointFailure) { ResolvedAddresses = addresses };

        if (port != 135)
        {
            var customFailure = await CheckTcpAsync(port, ProbeStage.RpcEndpoint, endpointMapper: false)
                .ConfigureAwait(false);
            if (customFailure is not null)
                return new(checks, customFailure) { ResolvedAddresses = addresses, RpcAddress = rpcAddress };
        }

        return new(checks, null) { ResolvedAddresses = addresses, RpcAddress = rpcAddress };

        async Task<ConnectionProbeResult?> CheckTcpAsync(
            int checkedPort,
            ProbeStage failureStage,
            bool endpointMapper)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                var peer = await _network.ConnectAsync(addresses, checkedPort, timeout.Token)
                    .ConfigureAwait(false);
                if (endpointMapper) rpcAddress = peer;
                checks.Add(new($"TCP {checkedPort}", true, B("Probe.PortOpen")));
                return null;
            }
            catch (Exception exception) when (!token.IsCancellationRequested
                                              && exception is SocketException or OperationCanceledException)
            {
                var reason = exception is OperationCanceledException
                    ? B("Probe.PortTimeout")
                    : exception is SocketException { SocketErrorCode: SocketError.ConnectionRefused }
                        ? B("Probe.PortRefused")
                        : B("Probe.EndpointFailed", FromException(exception));
                var detail = endpointMapper
                    ? B("Probe.EndpointMapperPortFailed", checkedPort, reason)
                    : B("Probe.CustomPortFailed", checkedPort, reason);
                checks.Add(new($"TCP {checkedPort}", false, detail));
                return ProbeErrorClassifier.ObservedFailure(
                    failureStage,
                    exception is SocketException socket ? socket.ErrorCode.ToString() : "timeout",
                    detail,
                    elapsed.Elapsed,
                    endpointMapper
                        ? B("Probe.EndpointMapperCheck")
                        : B("Probe.EndpointCheck", checkedPort));
            }
        }

        async Task<NetworkCheckResult> PingAsync(IPAddress address)
        {
            try
            {
                var reply = await _network.PingAsync(address, token).ConfigureAwait(false);
                return reply.Status == IPStatus.Success
                    ? new("Ping", true, B("Probe.PingReply", address.ToString(), reply.Milliseconds))
                    : new("Ping", false, B("Probe.PingNoReply", reply.Status.ToString()));
            }
            catch (Exception exception) when (!token.IsCancellationRequested && exception is PingException or SocketException)
            {
                return new("Ping", false, B("Probe.PingNoReply", FromException(exception)));
            }
        }
    }
}

internal sealed class SystemConnectionNetwork : IConnectionNetwork
{
    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken token) =>
        Dns.GetHostAddressesAsync(host, token);

    public async Task<(IPStatus Status, long Milliseconds)> PingAsync(IPAddress address, CancellationToken token)
    {
        using var ping = new Ping();
        var reply = await ping.SendPingAsync(address, TimeSpan.FromSeconds(2), cancellationToken: token)
            .ConfigureAwait(false);
        return (reply.Status, reply.RoundtripTime);
    }

    public async Task<IPAddress> ConnectAsync(IPAddress[] addresses, int port, CancellationToken token)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(addresses, port, token).ConfigureAwait(false);
        var peer = ((IPEndPoint)tcp.Client.RemoteEndPoint!).Address;
        return peer.IsIPv4MappedToIPv6 ? peer.MapToIPv4() : peer;
    }
}

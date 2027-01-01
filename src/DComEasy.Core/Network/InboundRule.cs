using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Network;

public sealed record FirewallSnapshot(string[] LocalAddresses, IReadOnlyList<InboundRule> Rules, bool HasLegacyRules = false);
public sealed record FirewallChange(InboundRule Rule, bool Remove);

// A null port range selects Windows RPC. Empty user input must never select that option.
public sealed record InboundRule
{
    private readonly uint _start, _end;
    private readonly ushort _firstPort, _lastPort;
    public string LocalIp { get; }
    public string Source { get; }
    public PortProtocol Protocol { get; }
    public string? Ports { get; }
    public bool IsOpc => Ports is null;
    public string LastAddress => new IPAddress(BitConverter.GetBytes(IPAddress.HostToNetworkOrder((int)_end))).ToString();
    public long AddressCount => (long)_end - _start + 1;
    public int PortCount => _lastPort - _firstPort + 1;

    public InboundRule(string localIp, string source, PortProtocol protocol, string? ports)
    {
        var local = Address(localIp);
        LocalIp = localIp;
        var parts = source.Trim().Split(['-', '/'], StringSplitOptions.TrimEntries);
        if (parts.Length > 2) throw Invalid("Source");
        _start = _end = Address(parts[0]);
        Source = parts[0];
        if (source.Contains('/'))
        {
            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var bits)
                || bits is < 1 or > 32) throw Invalid("Source");
            var mask = uint.MaxValue >> bits;
            if (bits != 32)
            {
                if ((_start & mask) != 0) throw Invalid("Source");
                _end |= mask;
                Source += "/" + bits;
            }
        }
        else if (parts.Length == 2)
        {
            _end = Address(parts[1]);
            if (_end < _start) throw Invalid("Source");
            if (_end != _start) Source += "-" + parts[1];
        }
        if (_start == local && _end == local) throw Invalid("Self");
        if (protocol is not (PortProtocol.Tcp or PortProtocol.Udp) || (ports is null && protocol != PortProtocol.Tcp))
            throw Invalid("Ports");
        Protocol = protocol;
        if (ports is null) return;
        var range = ports.Trim().Split(['-', '/'], StringSplitOptions.TrimEntries);
        if (range.Length > 2 || !ushort.TryParse(range[0], NumberStyles.None, CultureInfo.InvariantCulture, out _firstPort)
            || !ushort.TryParse(range[^1], NumberStyles.None, CultureInfo.InvariantCulture, out _lastPort)
            || _firstPort == 0 || _lastPort < _firstPort) throw Invalid("Ports");
        Ports = _firstPort == _lastPort ? $"{_firstPort}" : $"{_firstPort}-{_lastPort}";
    }

    private static uint Address(string value)
    {
        if (!IPAddress.TryParse(value, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork
            || ip.ToString() != value || ip.GetAddressBytes()[0] is 0 or >= 224 || IPAddress.IsLoopback(ip))
            throw Invalid("Source");
        return BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
    }

    public bool Overlaps(InboundRule other) =>
        LocalIp == other.LocalIp && IsOpc == other.IsOpc && Protocol == other.Protocol &&
        _start <= other._end && other._start <= _end &&
        _firstPort <= other._lastPort && other._firstPort <= _lastPort;

    private static ArgumentException Invalid(string reason) => TextException<ArgumentException>(B("Firewall." + reason));
}

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using DComEasy.Core.Connections;

namespace DComEasy.Windows.Connections;

internal static class ProbeTcpConnection
{
    // Only attribute outbound connections of this single-use probe to its requested peer.
    // Neither a machine-wide before/after diff nor a port range identifies an OPC service.
    internal static RpcConnection? Find(int processId, IReadOnlyList<IPAddress> peers)
    {
        RpcConnection? match = null;
        foreach (var family in peers.Select(p => p.AddressFamily).Distinct())
        {
            var table = ReadTable(family);
            if (table is null) return null;
            // MIB_TCPROW_OWNER_PID and MIB_TCP6ROW_OWNER_PID have different field order.
            var v6 = family == AddressFamily.InterNetworkV6;
            int size = v6 ? 56 : 24;
            int count = BitConverter.ToInt32(table);
            if (count < 0 || count > (table.Length - 4) / size) return null;
            for (var i = 0; i < count; i++)
            {
                var row = table.AsSpan(4 + i * size, size);
                if (BitConverter.ToInt32(row[^4..]) != processId) continue;
                var state = (TcpState)BitConverter.ToInt32(row[(v6 ? 48 : 0)..]);
                if (state is not (TcpState.SynSent or TcpState.Established)) continue;
                var port = BinaryPrimitives.ReadUInt16BigEndian(row[(v6 ? 44 : 16)..]);
                if (port is 0 or 135) continue;
                var remote = v6 ? new IPAddress(row.Slice(24, 16), BinaryPrimitives.ReadUInt32BigEndian(row[40..]))
                    : new IPAddress(row.Slice(12, 4));
                if (!peers.Contains(remote)) continue;
                if (match is not null && match.Port != port) return null;
                match = new(port, state == TcpState.Established || match?.Connected == true);
            }
        }
        return match;
    }

    private static byte[]? ReadTable(AddressFamily family)
    {
        const int connectionsWithPid = 4, insufficientBuffer = 122;
        byte[]? table = null;
        var size = 0;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var status = GetExtendedTcpTable(table, ref size, false, (int)family, connectionsWithPid, 0);
            if (status == 0) return table;
            if (status != insufficientBuffer || size < 4) return null;
            table = new byte[size];
        }
        return null;
    }

    [DllImport("iphlpapi.dll")]
    private static extern int GetExtendedTcpTable([Out] byte[]? table, ref int size, bool sort,
        int family, int tableClass, int reserved);
}

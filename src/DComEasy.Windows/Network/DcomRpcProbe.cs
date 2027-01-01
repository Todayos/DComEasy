using System.Buffers.Binary;

namespace DComEasy.Windows.Network;

// MS-DCOM §3.1.2.5.1.4: IObjectExporter::ServerAlive has no input and returns one status.
// Use a single unauthenticated NDR32 context. No endpoint enumeration, credentials or activation.
internal static class DcomRpcProbe
{
    private const string Ndr32 = "045D888AEB1CC9119FE808002B10486002000000";
    private static readonly byte[] Bind = Convert.FromHexString(
        "05000B03100000004800000001000000" + // bind, 72 bytes, call 1
        "B810B810000000000100000000000100" + // 4280-byte fragments, context 0
        "C4FEFC9960521B10BBCB00AA0021347A00000000" + Ndr32);
    private static readonly byte[] ServerAlive = Convert.FromHexString(
        "05000003100000001800000002000000" + // request, 24 bytes, call 2
        "0000000000000300");                 // context 0, opnum 3
    private static readonly byte[] TransferSyntax = Convert.FromHexString(Ndr32);

    internal static async Task<uint> ServerAliveAsync(Stream stream, CancellationToken token)
    {
        var buffer = new byte[4280];
        await stream.WriteAsync(Bind, token).ConfigureAwait(false);
        var length = await ReadAsync(1).ConfigureAwait(false);
        if (buffer[2] == 3) return Fault(length);
        if (buffer[2] != 12 || length < 26) throw new InvalidDataException();

        // bind_ack has a variable length secondary address and a 4-byte aligned result list.
        var list = (26 + UInt16At(24) + 3) & ~3;
        if (list + 28 != length || buffer[list] != 1 || UInt16At(list + 4) != 0 ||
            !buffer.AsSpan(list + 8, 20).SequenceEqual(TransferSyntax))
            throw new InvalidDataException();

        await stream.WriteAsync(ServerAlive, token).ConfigureAwait(false);
        length = await ReadAsync(2).ConfigureAwait(false);
        if (buffer[2] == 3) return Fault(length);
        if (buffer[2] != 2 || length != 28 || UInt16At(20) != 0)
            throw new InvalidDataException();
        return UInt32At(24);

        ushort UInt16At(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(offset));
        uint UInt32At(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(offset));

        uint Fault(int size) => size >= 32 && UInt32At(24) != 0
            ? UInt32At(24) : throw new InvalidDataException();

        async Task<int> ReadAsync(uint call)
        {
            await stream.ReadExactlyAsync(buffer.AsMemory(0, 16), token).ConfigureAwait(false);
            var size = UInt16At(8);
            // This fixed reply fits one fragment. Reject partial, authenticated or unrelated replies.
            if (buffer[0] != 5 || buffer[1] != 0 || (buffer[3] & 3) != 3 ||
                UInt32At(4) != 0x10 || UInt16At(10) != 0 || UInt32At(12) != call ||
                size < 16 || size > buffer.Length)
                throw new InvalidDataException();
            await stream.ReadExactlyAsync(buffer.AsMemory(16, size - 16), token).ConfigureAwait(false);
            return size;
        }
    }
}

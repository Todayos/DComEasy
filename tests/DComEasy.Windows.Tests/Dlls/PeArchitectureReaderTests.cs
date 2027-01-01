using System.Buffers.Binary;
using DComEasy.Windows.Dlls;

namespace DComEasy.Windows.Tests.Dlls;

public sealed class PeArchitectureReaderTests
{
    [Fact]
    public void X86_machine_is_accepted()
    {
        Assert.True(PeArchitectureReader.IsX86(CreatePe(0x014c)));
    }

    [Theory]
    [InlineData(0x8664)]
    [InlineData(0xAA64)]
    public void Non_x86_machine_is_rejected(ushort machine)
    {
        Assert.False(PeArchitectureReader.IsX86(CreatePe(machine)));
    }

    [Theory]
    [MemberData(nameof(CorruptPayloads))]
    public void Corrupt_payload_is_rejected(byte[] payload)
    {
        Assert.False(PeArchitectureReader.IsX86(payload));
    }

    public static TheoryData<byte[]> CorruptPayloads => new()
    {
        Array.Empty<byte>(),
        new byte[64],
        new byte[] { 0x4d, 0x5a }
    };

    private static byte[] CreatePe(ushort machine)
    {
        var bytes = new byte[128];
        bytes[0] = 0x4d;
        bytes[1] = 0x5a;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x3c, 4), 0x50);
        bytes[0x50] = 0x50;
        bytes[0x51] = 0x45;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x54, 2), machine);
        return bytes;
    }
}

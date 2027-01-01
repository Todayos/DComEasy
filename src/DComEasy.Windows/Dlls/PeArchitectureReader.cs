using System.Buffers.Binary;

namespace DComEasy.Windows.Dlls;

public static class PeArchitectureReader
{
    private const ushort X86Machine = 0x014c;

    public static bool IsX86(ReadOnlySpan<byte> image)
    {
        if (image.Length < 0x40 || image[0] != (byte)'M' || image[1] != (byte)'Z')
        {
            return false;
        }

        var peOffset = BinaryPrimitives.ReadInt32LittleEndian(image.Slice(0x3c, 4));
        if (peOffset < 0 || peOffset > image.Length - 6)
        {
            return false;
        }

        var signature = image.Slice(peOffset, 4);
        if (!signature.SequenceEqual("PE\0\0"u8))
        {
            return false;
        }

        return BinaryPrimitives.ReadUInt16LittleEndian(image.Slice(peOffset + 4, 2))
               == X86Machine;
    }

    public static bool IsX86(string path) => IsX86(File.ReadAllBytes(path));
}

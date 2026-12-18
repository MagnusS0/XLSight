using System.Buffers.Binary;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Changes the zip headers of a finished package, to build the packages that a hostile file can have.</summary>
internal static class ZipForge
{
    private const uint CentralSignature = 0x02014b50;

    /// <summary>
    /// States the sizes of an entry in a zip64 extra field of its central directory record, as a hostile file can: the record keeps the marker
    /// values and the field holds the sizes, whatever the data is. The package must have no comment.
    /// </summary>
    public static byte[] SetZip64Sizes(byte[] zip, string name, long uncompressedSize, long compressedSize)
    {
        int end = zip.Length - 22;
        int directory = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 16));
        int central = FindCentralRecord(zip, name);
        int recordLength = 46 + BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(central + 28))
            + BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(central + 30)) + BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(central + 32));
        byte[] extra = new byte[20];
        BinaryPrimitives.WriteUInt16LittleEndian(extra, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(extra.AsSpan(2), 16);
        BinaryPrimitives.WriteInt64LittleEndian(extra.AsSpan(4), uncompressedSize);
        BinaryPrimitives.WriteInt64LittleEndian(extra.AsSpan(12), compressedSize);
        int insertAt = central + recordLength;
        var result = new byte[zip.Length + extra.Length];
        zip.AsSpan(0, insertAt).CopyTo(result);
        extra.CopyTo(result.AsSpan(insertAt));
        zip.AsSpan(insertAt).CopyTo(result.AsSpan(insertAt + extra.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(central + 30), (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(central + 30)) + extra.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(central + 20), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(central + 24), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(end + extra.Length + 12), (uint)(end - directory + extra.Length));
        return result;
    }

    private static int FindCentralRecord(byte[] zip, string name)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(name);
        for (int i = zip.Length - 46; i >= 0; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) == CentralSignature
                && BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(i + 28)) == bytes.Length
                && zip.AsSpan(i + 46, bytes.Length).SequenceEqual(bytes))
            {
                return i;
            }
        }

        throw new InvalidOperationException($"No entry {name}.");
    }
}

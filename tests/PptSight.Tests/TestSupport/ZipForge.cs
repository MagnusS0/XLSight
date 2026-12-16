using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PptSight.Tests.TestSupport;

/// <summary>Changes the fields of the zip headers of a finished package, to build the packages that a hostile file can have.</summary>
internal static class ZipForge
{
    private const uint CentralSignature = 0x02014b50;

    /// <summary>Sets the uncompressed size of an entry in its central directory record and in its local header.</summary>
    public static void SetDeclaredSize(byte[] zip, string name, uint size)
    {
        int central = FindCentralRecord(zip, name);
        BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(central + 24), size);
        BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(LocalHeader(zip, central) + 22), size);
    }

    /// <summary>Sets the CRC-32 of an entry in its central directory record and in its local header.</summary>
    public static void SetCrc(byte[] zip, string name, uint crc)
    {
        int central = FindCentralRecord(zip, name);
        BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(central + 16), crc);
        BinaryPrimitives.WriteUInt32LittleEndian(zip.AsSpan(LocalHeader(zip, central) + 14), crc);
    }

    /// <summary>
    /// Sets the block type of the first deflate block of an entry to the reserved value 3, which no inflater accepts, so that the entry fails to inflate
    /// whatever the compressor wrote.
    /// </summary>
    public static void CorruptFirstDeflateBlockHeader(byte[] zip, string name)
    {
        int central = FindCentralRecord(zip, name);
        int local = LocalHeader(zip, central);
        if (BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(local + 8)) != 8)
        {
            throw new InvalidOperationException($"The entry '{name}' is not deflated.");
        }

        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(local + 26));
        int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(local + 28));

        // The first three bits of the data are BFINAL and the two bits of BTYPE, least significant bit first.
        zip[local + 30 + nameLength + extraLength] |= 0b110;
    }

    /// <summary>Flips bytes in the middle of the compressed data of an entry. Whether the data still inflates depends on the compressor, so a test that needs a failure uses <see cref="CorruptFirstDeflateBlockHeader"/>.</summary>
    public static void CorruptDataInTheMiddle(byte[] zip, string name)
    {
        int central = FindCentralRecord(zip, name);
        int local = LocalHeader(zip, central);
        int compressed = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(central + 20));
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(local + 26));
        int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(local + 28));
        int middle = local + 30 + nameLength + extraLength + (compressed / 2);
        for (int i = 0; i < 16 && middle + i < zip.Length; i++)
        {
            zip[middle + i] ^= 0xA5;
        }
    }

    /// <summary>
    /// Rewrites the end of a package that has no comment into the zip64 form: a zip64 end record and its locator are inserted, and the
    /// fields of the end record that they replace are set to their marker values. <paramref name="entries"/> overrides the entry count of the zip64 record.
    /// </summary>
    public static byte[] ToZip64(byte[] zip, ulong? entries = null)
    {
        int end = zip.Length - 22;
        if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end)) != 0x06054b50)
        {
            throw new InvalidOperationException("The package has a comment or no end record.");
        }

        ushort count = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(end + 10));
        uint directorySize = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 12));
        uint directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 16));
        var result = new byte[zip.Length + 56 + 20];
        zip.AsSpan(0, end).CopyTo(result);
        Span<byte> record = result.AsSpan(end, 56);
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x06064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(record[4..], 44);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], 45);
        BinaryPrimitives.WriteUInt16LittleEndian(record[14..], 45);
        BinaryPrimitives.WriteUInt64LittleEndian(record[24..], entries ?? count);
        BinaryPrimitives.WriteUInt64LittleEndian(record[32..], entries ?? count);
        BinaryPrimitives.WriteUInt64LittleEndian(record[40..], directorySize);
        BinaryPrimitives.WriteUInt64LittleEndian(record[48..], directoryOffset);
        Span<byte> locator = result.AsSpan(end + 56, 20);
        BinaryPrimitives.WriteUInt32LittleEndian(locator, 0x07064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(locator[8..], (ulong)end);
        BinaryPrimitives.WriteUInt32LittleEndian(locator[16..], 1);
        zip.AsSpan(end).CopyTo(result.AsSpan(end + 76));
        Span<byte> endRecord = result.AsSpan(end + 76, 22);
        BinaryPrimitives.WriteUInt16LittleEndian(endRecord[8..], ushort.MaxValue);
        BinaryPrimitives.WriteUInt16LittleEndian(endRecord[10..], ushort.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(endRecord[12..], uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(endRecord[16..], uint.MaxValue);
        return result;
    }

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

    /// <summary>Reads every entry of a package, in the order of the central directory.</summary>
    public static List<(string Name, byte[] Content)> ReadAll(byte[] zip)
    {
        var parts = new List<(string, byte[])>();
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            parts.Add((entry.FullName, copy.ToArray()));
        }

        return parts;
    }

    private static int LocalHeader(byte[] zip, int central) =>
        (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(central + 42));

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

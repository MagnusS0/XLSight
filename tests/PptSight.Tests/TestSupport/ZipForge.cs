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

    /// <summary>Flips bytes in the middle of the compressed data of an entry.</summary>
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

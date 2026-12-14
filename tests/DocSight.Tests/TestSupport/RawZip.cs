using System.IO.Compression;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Writes a zip whose entries have the bytes that the test gives, so that an entry can hold a deflate stream that is damaged on purpose.</summary>
internal static class RawZip
{
    /// <summary>The bytes of a deflate stream that decodes to <paramref name="prefix"/> and then has a stored block with a wrong length check.</summary>
    public static byte[] DeflateThenDamage(byte[] prefix)
    {
        using var stream = new MemoryStream();
        using var deflate = new DeflateStream(stream, CompressionLevel.Optimal, leaveOpen: true);
        deflate.Write(prefix);
        deflate.Flush();

        // The copy is taken before the stream ends, because the end of a deflate stream writes its final block. After the flushed data comes a
        // stored block whose length and its complement do not match.
        return [.. stream.ToArray(), 0x00, 0x01, 0x00, 0x00, 0x00];
    }

    /// <summary>Writes the entries as they are. A deflated entry declares <c>DeclaredLength</c> bytes of content, whatever it holds.</summary>
    public static byte[] Write(IEnumerable<(string Name, byte[] Data, bool Deflated, int DeclaredLength)> entries) =>
        Write(entries.Select(static e => (e.Name, e.Data, e.Deflated, e.DeclaredLength, 0u)));

    /// <summary>Writes the entries as they are, each with the CRC-32 that it declares.</summary>
    public static byte[] Write(IEnumerable<(string Name, byte[] Data, bool Deflated, int DeclaredLength, uint Crc)> entries)
    {
        using var output = new MemoryStream();
        using var directory = new MemoryStream();
        using var local = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        using var central = new BinaryWriter(directory, Encoding.UTF8, leaveOpen: true);
        int count = 0;
        foreach (var entry in entries)
        {
            byte[] name = Encoding.UTF8.GetBytes(entry.Name);
            int offset = (int)output.Position;
            WriteHeader(local, 0x04034B50, entry.Data.Length, entry.Deflated ? entry.DeclaredLength : entry.Data.Length, entry.Deflated, name, central: false, offset, entry.Crc);
            local.Write(name);
            local.Write(entry.Data);
            WriteHeader(central, 0x02014B50, entry.Data.Length, entry.Deflated ? entry.DeclaredLength : entry.Data.Length, entry.Deflated, name, central: true, offset, entry.Crc);
            central.Write(name);
            count++;
        }

        int directoryOffset = (int)output.Position;
        directory.WriteTo(output);
        local.Write(0x06054B50);
        local.Write(0);
        local.Write((ushort)count);
        local.Write((ushort)count);
        local.Write((int)directory.Length);
        local.Write(directoryOffset);
        local.Write((ushort)0);
        return output.ToArray();
    }

    // The fixed part of a local file header or of a central directory header: no extra field and no comment.
    private static void WriteHeader(BinaryWriter writer, int signature, int compressedLength, int length, bool deflated, byte[] name, bool central, int offset, uint crc)
    {
        writer.Write(signature);
        if (central)
        {
            writer.Write((ushort)20);
        }

        writer.Write((ushort)20);
        writer.Write((ushort)0);
        writer.Write((ushort)(deflated ? 8 : 0));
        writer.Write(0);
        writer.Write(crc);
        writer.Write(compressedLength);
        writer.Write(length);
        writer.Write((ushort)name.Length);
        writer.Write((ushort)0);
        if (central)
        {
            writer.Write(0);
            writer.Write((ushort)0);
            writer.Write(0);
            writer.Write(offset);
        }
    }
}

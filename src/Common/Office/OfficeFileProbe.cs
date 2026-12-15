using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace Sight.Common.Office;

/// <summary>
/// Recognizes a password-protected Office file. Office stores such a file as a Compound File Binary
/// (CFB) container instead of a zip archive, with the encrypted package in a stream named
/// <c>EncryptedPackage</c>.
/// </summary>
/// <remarks>
/// This code is not a general CFB reader. The probe reads the CFB header and the directory entries, and looks for a
/// stream entry named <c>EncryptedPackage</c> or <c>EncryptionInfo</c>. It follows the directory sector
/// chain through the file allocation table that the header lists, and it reads at most
/// <see cref="MaxDirectoryBytes"/> bytes of directory. Text with the same name in other parts of the
/// file does not count. A file whose directory is damaged, or is longer than the bound, is not reported
/// as encrypted.
/// </remarks>
internal static class OfficeFileProbe
{
    /// <summary>The most directory bytes the probe reads.</summary>
    public const int MaxDirectoryBytes = 64 * 1024;

    private const int HeaderLength = 512;
    private const int DirectoryEntryLength = 128;
    private const int HeaderFatListOffset = 0x4C;
    private const int HeaderFatListCount = 109;
    private const uint MaxRegularSector = 0xFFFFFFFA;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const byte StreamObjectType = 2;

    private static readonly byte[] s_cfbSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] s_encryptedPackage = Encoding.Unicode.GetBytes("EncryptedPackage");
    private static readonly byte[] s_encryptionInfo = Encoding.Unicode.GetBytes("EncryptionInfo");

    /// <summary>
    /// Determines whether <paramref name="stream"/> is a CFB container whose directory holds an
    /// encryption stream. The method moves the stream position.
    /// </summary>
    /// <param name="stream">A seekable stream.</param>
    /// <returns><see langword="true"/> when the input starts with the CFB signature and its directory names an encryption stream.</returns>
    public static bool IsEncryptedOfficeFile(Stream stream)
    {
        Span<byte> header = stackalloc byte[HeaderLength];
        stream.Position = 0;
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
            || !header.StartsWith(s_cfbSignature))
        {
            return false;
        }

        // Version 3 files use 512-byte sectors and version 4 files use 4096-byte sectors.
        int sectorShift = BinaryPrimitives.ReadUInt16LittleEndian(header[0x1E..]);
        if (sectorShift is not (9 or 12))
        {
            return false;
        }

        int sectorSize = 1 << sectorShift;
        uint sector = BinaryPrimitives.ReadUInt32LittleEndian(header[0x30..]);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(sectorSize);
        try
        {
            for (int read = 0; read < MaxDirectoryBytes && sector <= MaxRegularSector; read += sectorSize)
            {
                Span<byte> content = buffer.AsSpan(0, sectorSize);
                if (!TrySeek(stream, (((long)sector) + 1) * sectorSize)
                    || stream.ReadAtLeast(content, sectorSize, throwOnEndOfStream: false) < sectorSize)
                {
                    return false;
                }

                if (HasEncryptionStream(content))
                {
                    return true;
                }

                sector = NextSector(stream, header, sector, sectorSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return false;
    }

    private static bool HasEncryptionStream(ReadOnlySpan<byte> sector)
    {
        for (int offset = 0; offset + DirectoryEntryLength <= sector.Length; offset += DirectoryEntryLength)
        {
            ReadOnlySpan<byte> entry = sector.Slice(offset, DirectoryEntryLength);
            if (entry[66] != StreamObjectType)
            {
                continue;
            }

            // The name length counts the UTF-16 terminator.
            int nameBytes = BinaryPrimitives.ReadUInt16LittleEndian(entry[64..]) - 2;
            if (nameBytes is > 0 and <= 64)
            {
                ReadOnlySpan<byte> name = entry[..nameBytes];
                if (name.SequenceEqual(s_encryptedPackage) || name.SequenceEqual(s_encryptionInfo))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Reads the file allocation table entry of a sector. The probe uses only the table sectors that the header lists,
    // which cover files up to about 7 MB (version 3) or 450 MB (version 4) of sectors. A directory beyond them is not read.
    private static uint NextSector(Stream stream, ReadOnlySpan<byte> header, uint sector, int sectorSize)
    {
        uint entriesPerSector = (uint)sectorSize / 4;
        uint tableIndex = sector / entriesPerSector;
        if (tableIndex >= HeaderFatListCount)
        {
            return EndOfChain;
        }

        uint tableSector = BinaryPrimitives.ReadUInt32LittleEndian(header[(HeaderFatListOffset + (4 * (int)tableIndex))..]);
        if (tableSector > MaxRegularSector)
        {
            return EndOfChain;
        }

        Span<byte> entry = stackalloc byte[4];
        long position = ((((long)tableSector) + 1) * sectorSize) + (4L * (sector % entriesPerSector));
        return !TrySeek(stream, position) || stream.ReadAtLeast(entry, entry.Length, throwOnEndOfStream: false) < entry.Length
            ? EndOfChain
            : BinaryPrimitives.ReadUInt32LittleEndian(entry);
    }

    // A position at or past the end holds no data. Setting it can throw on a stream with a smaller position range,
    // such as a MemoryStream, and the header values can name any sector up to 4 billion.
    private static bool TrySeek(Stream stream, long position)
    {
        if (position >= stream.Length)
        {
            return false;
        }

        stream.Position = position;
        return true;
    }
}

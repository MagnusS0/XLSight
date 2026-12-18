using System.Buffers;
using System.Buffers.Binary;

namespace DocSight.Internal.Package;

/// <summary>
/// Checks the size of the zip central directory before a <see cref="System.IO.Compression.ZipArchive"/> reads it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="System.IO.Compression.ZipArchive"/> reads the whole central directory and keeps one object for each
/// entry when it opens an archive. A small file can hold hundreds of thousands of empty entries, so the memory
/// that opening costs depends on the shape of the package, not on its size. A real Word document has fewer than
/// 200 entries. The guard reads the end-of-central-directory record, and the zip64 record when there is one,
/// and rejects a package whose directory is larger than the limits before any entry exists.
/// </para>
/// <para>
/// The guard checks two values: the entry count that the record states, and the distance from the start of the
/// directory to the end record. The second value is the one that bounds the work, because the archive reads the
/// bytes between those two points whatever the record states as count.
/// </para>
/// <para>
/// The guard follows the rules of <see cref="System.IO.Compression.ZipArchive"/> for the choice of the end record and
/// for the fields that make it read the zip64 records, so that the limits hold for the directory the archive reads.
/// A stream that has no readable end record, or whose records the archive rejects, passes. The archive then rejects it
/// as it would without the guard.
/// </para>
/// </remarks>
internal static class ZipDirectoryGuard
{
    private const int EndRecordLength = 22;
    private const int MaxCommentLength = ushort.MaxValue;
    private const uint EndRecordSignature = 0x06054b50;
    private const uint Zip64LocatorSignature = 0x07064b50;
    private const uint Zip64EndRecordSignature = 0x06064b50;
    private const int Zip64LocatorLength = 20;
    private const int Zip64EndRecordMinimumLength = 56;

    // The zip64 record and its locator sit between the directory and the end record. Allow for both and for a little slack.
    private const long DirectorySlackBytes = 256;

    /// <summary>Throws when the central directory of the zip archive in <paramref name="stream"/> passes a limit.</summary>
    /// <param name="stream">A seekable stream. The method restores its position.</param>
    /// <param name="limits">The limits.</param>
    /// <exception cref="DocSightException">The directory has too many entries, or is too large.</exception>
    public static void Check(Stream stream, DocxLimits limits)
    {
        long position = stream.Position;
        try
        {
            CheckCore(stream, limits);
        }
        finally
        {
            stream.Position = position;
        }
    }

    private static void CheckCore(Stream stream, DocxLimits limits)
    {
        long length = stream.Length;
        if (length < EndRecordLength)
        {
            return;
        }

        int tailLength = (int)Math.Min(length, EndRecordLength + MaxCommentLength);
        byte[] tail = ArrayPool<byte>.Shared.Rent(tailLength);
        try
        {
            long tailStart = length - tailLength;
            stream.Position = tailStart;
            stream.ReadExactly(tail.AsSpan(0, tailLength));
            int end = FindEndRecord(tail.AsSpan(0, tailLength));
            if (end < 0)
            {
                return;
            }

            ReadOnlySpan<byte> record = tail.AsSpan(end, EndRecordLength);
            ulong entries = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
            ulong directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
            long endPosition = tailStart + end;

            // The same three fields make ZipArchive look for the zip64 records. The size of the directory is not one of them.
            bool needsZip64 = entries == ushort.MaxValue
                || directoryOffset == uint.MaxValue
                || BinaryPrimitives.ReadUInt16LittleEndian(record[4..]) == ushort.MaxValue;
            if (needsZip64 && TryReadZip64(stream, endPosition, out ulong zip64Entries, out ulong zip64Offset))
            {
                entries = zip64Entries;
                directoryOffset = zip64Offset;
            }

            if (entries > (ulong)limits.MaxPackageEntries)
            {
                throw new DocSightException(
                    DocSightErrorKind.LimitExceeded,
                    $"The package has more than {limits.MaxPackageEntries} entries. A Word document has far fewer.");
            }

            if (directoryOffset <= (ulong)endPosition
                && (ulong)endPosition - directoryOffset > (ulong)(limits.MaxCentralDirectoryBytes + DirectorySlackBytes))
            {
                throw new DocSightException(
                    DocSightErrorKind.LimitExceeded,
                    $"The central directory of the package is larger than {limits.MaxCentralDirectoryBytes} bytes.");
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(tail);
        }
    }

    // ZipArchive takes the last record with the signature, and rejects the archive when its comment is longer than
    // the data that follows. The guard picks the same record, so that both read the same values. A record that the
    // archive rejects ends the check, and the archive reports the error.
    private static int FindEndRecord(ReadOnlySpan<byte> tail)
    {
        for (int i = tail.Length - EndRecordLength; i >= 0; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail[i..]) == EndRecordSignature)
            {
                return i + EndRecordLength + BinaryPrimitives.ReadUInt16LittleEndian(tail[(i + 20)..]) <= tail.Length ? i : -1;
            }
        }

        return -1;
    }

    private static bool TryReadZip64(Stream stream, long endPosition, out ulong entries, out ulong directoryOffset)
    {
        entries = 0;
        directoryOffset = 0;
        if (endPosition < Zip64LocatorLength)
        {
            return false;
        }

        Span<byte> locator = stackalloc byte[Zip64LocatorLength];
        stream.Position = endPosition - Zip64LocatorLength;
        stream.ReadExactly(locator);
        if (BinaryPrimitives.ReadUInt32LittleEndian(locator) != Zip64LocatorSignature)
        {
            return false;
        }

        // ZipArchive reads the record wherever the locator points inside the stream, also after the end record.
        ulong recordPosition = BinaryPrimitives.ReadUInt64LittleEndian(locator[8..]);
        if (recordPosition > (ulong)stream.Length)
        {
            return false;
        }

        Span<byte> record = stackalloc byte[Zip64EndRecordMinimumLength];
        stream.Position = (long)recordPosition;
        if (stream.ReadAtLeast(record, record.Length, throwOnEndOfStream: false) < record.Length
            || BinaryPrimitives.ReadUInt32LittleEndian(record) != Zip64EndRecordSignature)
        {
            return false;
        }

        entries = BinaryPrimitives.ReadUInt64LittleEndian(record[32..]);
        directoryOffset = BinaryPrimitives.ReadUInt64LittleEndian(record[48..]);
        return true;
    }
}

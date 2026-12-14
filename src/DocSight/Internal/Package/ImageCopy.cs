using System.Buffers;
using DocSight.Internal.Hashing;

namespace DocSight.Internal.Package;

/// <summary>Copies the inflated bytes of an image entry to a caller's stream, with a cap on the bytes, a pooled buffer and an integrity check.</summary>
/// <remarks>
/// <para>
/// System.IO.Compression in .NET 10 ends an entry stream at the size that the zip directory declares, and does not check the CRC. So a directory
/// that understates the size cuts the image short, and one that overstates it gives fewer bytes than it declares. After the last byte the copy
/// compares the count with the declared size and the CRC-32 of the bytes with the declared checksum, and throws
/// <see cref="DocSightErrorKind.InvalidPackage"/> when either differs. This check comes after the bytes are written.
/// </para>
/// <para>
/// The cap counts the bytes that the entry stream returns, as a guard that does not depend on how System.IO.Compression treats the declared
/// size. No inflate-ratio check applies: the cap already bounds the work, and a blank bitmap can pass any ratio honestly.
/// </para>
/// <para>
/// An unexpected exception of a read is a defect and becomes <see cref="DocSightErrorKind.InternalError"/>. The exception of a write to the
/// caller's stream passes through with its own type, as in a conversion.
/// </para>
/// </remarks>
internal static class ImageCopy
{
    private const int BufferBytes = 81920;

    /// <summary>The activity of the message of an unexpected error in a copy, for <see cref="Defects.Wrap"/>.</summary>
    public const string CopyActivity = "copied an image";

    /// <summary>Copies <paramref name="source"/> to <paramref name="destination"/>.</summary>
    /// <param name="source">The inflating stream of the entry.</param>
    /// <param name="destination">The caller's stream.</param>
    /// <param name="maxBytes">The most bytes to copy. A positive number.</param>
    /// <param name="expectedLength">The size that the zip directory declares for the entry.</param>
    /// <param name="expectedCrc32">The CRC-32 that the zip directory declares for the entry.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="DocSightException">
    /// The source has more than <paramref name="maxBytes"/> bytes (<see cref="DocSightErrorKind.LimitExceeded"/>), or it cannot be
    /// decompressed or does not match the declared size and CRC-32 (<see cref="DocSightErrorKind.InvalidPackage"/>). The bytes before the error
    /// stay in <paramref name="destination"/>.
    /// </exception>
    public static long Copy(Stream source, Stream destination, long maxBytes, long expectedLength, uint expectedCrc32)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            long total = 0;
            uint crc = 0;
            int read;
            while ((read = Read(source, buffer.AsSpan(0, ReadSize(total, maxBytes)))) > 0)
            {
                total = Count(total, read, maxBytes);
                crc = Crc32.Append(crc, buffer.AsSpan(0, read));
                destination.Write(buffer, 0, read);
            }

            return Verify(total, crc, expectedLength, expectedCrc32);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Copies <paramref name="source"/> to <paramref name="destination"/> asynchronously.</summary>
    /// <param name="source">The inflating stream of the entry.</param>
    /// <param name="destination">The caller's stream.</param>
    /// <param name="maxBytes">The most bytes to copy. A positive number.</param>
    /// <param name="expectedLength">The size that the zip directory declares for the entry.</param>
    /// <param name="expectedCrc32">The CRC-32 that the zip directory declares for the entry.</param>
    /// <param name="cancellationToken">A token that is checked before each read and passed to each read and write.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="DocSightException">As for <see cref="Copy"/>.</exception>
    public static async ValueTask<long> CopyAsync(Stream source, Stream destination, long maxBytes, long expectedLength, uint expectedCrc32, CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            long total = 0;
            uint crc = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = await ReadAsync(source, buffer.AsMemory(0, ReadSize(total, maxBytes)), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return Verify(total, crc, expectedLength, expectedCrc32);
                }

                total = Count(total, read, maxBytes);
                crc = Crc32.Append(crc, buffer.AsSpan(0, read));
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>The error for an entry that cannot be opened or decompressed.</summary>
    /// <param name="inner">The exception of System.IO.Compression.</param>
    /// <returns>The exception to throw.</returns>
    public static DocSightException Damaged(Exception inner) =>
        new(DocSightErrorKind.InvalidPackage, "The image part is damaged and cannot be decompressed.", inner);

    // A read asks for at most one byte more than the cap allows, so a source that passes the cap is caught without inflating more. The bytes
    // of that last read are not written. The remainder is compared before one is added, so a cap of long.MaxValue cannot overflow.
    internal static int ReadSize(long total, long maxBytes)
    {
        long remaining = maxBytes - total;
        return remaining >= BufferBytes ? BufferBytes : (int)remaining + 1;
    }

    private static long Verify(long total, uint crc, long expectedLength, uint expectedCrc32)
    {
        if (total != expectedLength)
        {
            throw new DocSightException(
                DocSightErrorKind.InvalidPackage,
                $"The image part has {total} bytes, but the zip directory declares {expectedLength}.");
        }

        return crc == expectedCrc32
            ? total
            : throw new DocSightException(DocSightErrorKind.InvalidPackage, "The image part does not match the checksum in the zip directory.");
    }

    private static int Read(Stream source, Span<byte> buffer)
    {
        try
        {
            return source.Read(buffer);
        }
        catch (InvalidDataException ex)
        {
            throw Damaged(ex);
        }
        catch (Exception ex) when (Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, CopyActivity);
        }
    }

    private static async ValueTask<int> ReadAsync(Stream source, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            throw Damaged(ex);
        }
        catch (Exception ex) when (Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, CopyActivity);
        }
    }

    private static long Count(long total, int read, long maxBytes)
    {
        total += read;
        return total <= maxBytes
            ? total
            : throw new DocSightException(DocSightErrorKind.LimitExceeded, $"The image inflates to more than the limit of {maxBytes} bytes.");
    }
}

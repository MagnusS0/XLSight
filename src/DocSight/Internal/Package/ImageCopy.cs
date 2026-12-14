using System.Buffers;

namespace DocSight.Internal.Package;

/// <summary>Copies the inflated bytes of an image entry to a caller's stream, with a cap on the bytes and a pooled buffer.</summary>
/// <remarks>
/// The cap counts the bytes that the entry stream returns, not the size that the zip directory declares, because a hostile package can
/// declare any size. System.IO.Compression in .NET 10 ends an entry stream at the declared size, so the count is a second guard that does
/// not depend on that behavior. No inflate-ratio check applies: the cap already bounds the work, and a blank bitmap can pass any ratio
/// honestly.
/// </remarks>
internal static class ImageCopy
{
    private const int BufferBytes = 81920;

    /// <summary>Copies <paramref name="source"/> to <paramref name="destination"/>.</summary>
    /// <param name="source">The inflating stream of the entry.</param>
    /// <param name="destination">The caller's stream.</param>
    /// <param name="maxBytes">The most bytes to copy. A positive number.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="DocSightException">
    /// The source has more than <paramref name="maxBytes"/> bytes (<see cref="DocSightErrorKind.LimitExceeded"/>), or it cannot be
    /// decompressed (<see cref="DocSightErrorKind.InvalidPackage"/>). The bytes before the error stay in <paramref name="destination"/>.
    /// </exception>
    public static long Copy(Stream source, Stream destination, long maxBytes)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            long total = 0;
            int read;
            while ((read = Read(source, buffer.AsSpan(0, ReadSize(total, maxBytes)))) > 0)
            {
                total = Count(total, read, maxBytes);
                destination.Write(buffer, 0, read);
            }

            return total;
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
    /// <param name="cancellationToken">A token that is checked before each read and passed to each read and write.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="DocSightException">As for <see cref="Copy"/>.</exception>
    public static async ValueTask<long> CopyAsync(Stream source, Stream destination, long maxBytes, CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            long total = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = await ReadAsync(source, buffer.AsMemory(0, ReadSize(total, maxBytes)), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return total;
                }

                total = Count(total, read, maxBytes);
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
    }

    // A read asks for at most one byte more than the cap allows, so a source that passes the cap is caught without inflating more. The bytes
    // of that last read are not written.
    private static int ReadSize(long total, long maxBytes) => (int)Math.Min(BufferBytes, maxBytes - total + 1);

    private static long Count(long total, int read, long maxBytes)
    {
        total += read;
        return total <= maxBytes
            ? total
            : throw new DocSightException(DocSightErrorKind.LimitExceeded, $"The image inflates to more than the limit of {maxBytes} bytes.");
    }
}

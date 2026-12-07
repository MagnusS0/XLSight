using System.Buffers;
using System.Text;

namespace DocSight.Internal.Package;

/// <summary>
/// Recognizes a password-protected Office file. Word stores such a file as a Compound File Binary
/// (CFB) container instead of a zip archive, with the encrypted package in a stream named
/// <c>EncryptedPackage</c>.
/// </summary>
/// <remarks>
/// DocSight has no CFB reader. It does not parse the container: it looks for the UTF-16 names of
/// the two streams that hold the encryption data, which CFB stores in its directory as UTF-16 text.
/// The scan reads the whole input, so callers use it only after the zip open has failed.
/// </remarks>
internal static class OfficeFileProbe
{
    private const int ChunkSize = 64 * 1024;

    private static readonly byte[] s_cfbSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] s_encryptedPackage = Encoding.Unicode.GetBytes("EncryptedPackage");
    private static readonly byte[] s_encryptionInfo = Encoding.Unicode.GetBytes("EncryptionInfo");

    /// <summary>
    /// Determines whether <paramref name="stream"/> is a CFB container that holds encryption
    /// streams. The method moves the stream position.
    /// </summary>
    /// <param name="stream">A seekable stream.</param>
    /// <returns><see langword="true"/> when the input starts with the CFB signature and names an encryption stream.</returns>
    public static bool IsEncryptedOfficeFile(Stream stream)
    {
        stream.Position = 0;
        Span<byte> header = stackalloc byte[8];
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
            || !header.SequenceEqual(s_cfbSignature))
        {
            return false;
        }

        return ContainsEncryptionStreamName(stream);
    }

    private static bool ContainsEncryptionStreamName(Stream stream)
    {
        // The overlap keeps a name that straddles two chunks visible to the search.
        int overlap = Math.Max(s_encryptedPackage.Length, s_encryptionInfo.Length) - 1;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkSize + overlap);
        try
        {
            int filled = 0;
            while (true)
            {
                int read = stream.Read(buffer.AsSpan(filled, ChunkSize));
                if (read == 0)
                {
                    return false;
                }

                filled += read;
                ReadOnlySpan<byte> window = buffer.AsSpan(0, filled);
                if (window.IndexOf(s_encryptedPackage) >= 0 || window.IndexOf(s_encryptionInfo) >= 0)
                {
                    return true;
                }

                int keep = Math.Min(overlap, filled);
                buffer.AsSpan(filled - keep, keep).CopyTo(buffer);
                filled = keep;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

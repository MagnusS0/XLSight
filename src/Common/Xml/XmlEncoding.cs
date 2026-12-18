using System.Text;

namespace Sight.Common.Xml;

/// <summary>Prepares XML part streams for <see cref="XmlLexer"/>, which reads only UTF-8.</summary>
internal static class XmlEncoding
{
    /// <summary>
    /// Returns a stream that produces UTF-8 for an XML part. Input that starts with a UTF-16 byte
    /// order mark is transcoded, and the mark is removed. Any other input passes through unchanged.
    /// </summary>
    /// <remarks>
    /// OPC allows UTF-8 and UTF-16 parts, and almost all are UTF-8. The method reads two bytes to
    /// detect the encoding, so <paramref name="source"/> does not need to be seekable. It does not
    /// read the XML declaration and does not detect UTF-32.
    /// </remarks>
    /// <param name="source">The part stream. The returned stream owns it.</param>
    public static Stream OpenUtf8(Stream source) => OpenUtf8(source, out _);

    /// <inheritdoc cref="OpenUtf8(Stream)"/>
    /// <param name="source">The part stream. The returned stream owns it.</param>
    /// <param name="transcoded"><see langword="true"/> when the input started with a UTF-16 byte order mark and the returned stream transcodes it.</param>
    public static Stream OpenUtf8(Stream source, out bool transcoded)
    {
        ArgumentNullException.ThrowIfNull(source);

        Span<byte> bom = stackalloc byte[2];
        int read = source.ReadAtLeast(bom, 2, throwOnEndOfStream: false);
        Encoding? encoding = read == 2 ? DetectUtf16(bom) : null;
        transcoded = encoding is not null;
        if (encoding is not null)
        {
            // The byte order mark is consumed here; transcoding it would emit U+FEFF as text.
            return Encoding.CreateTranscodingStream(source, encoding, Encoding.UTF8, leaveOpen: false);
        }

        return new PrefixedStream(bom[..read].ToArray(), source);
    }

    private static Encoding? DetectUtf16(ReadOnlySpan<byte> bom) => bom switch
    {
        [0xFF, 0xFE] => Encoding.Unicode,
        [0xFE, 0xFF] => Encoding.BigEndianUnicode,
        _ => null,
    };
}

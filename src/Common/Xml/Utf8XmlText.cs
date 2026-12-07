using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace Sight.Common.Xml;

/// <summary>Decodes XML character data and attribute values from UTF-8 without allocating.</summary>
internal static class Utf8XmlText
{
    /// <summary>
    /// The longest entity reference, including <c>&amp;</c> and <c>;</c>, that is decoded. A longer
    /// one is kept as literal text. The lexer uses the same limit when it splits text into chunks.
    /// </summary>
    public const int MaxReferenceBytes = 32;

    // U+FFFD REPLACEMENT CHARACTER in UTF-8.
    private static ReadOnlySpan<byte> ReplacementCharacter => [0xEF, 0xBF, 0xBD];

    /// <summary>Gets a value indicating whether <paramref name="raw"/> contains an entity reference.</summary>
    public static bool NeedsDecoding(ReadOnlySpan<byte> raw) => raw.Contains((byte)'&');

    /// <summary>
    /// Decodes the five predefined entities and numeric character references in
    /// <paramref name="raw"/> into <paramref name="destination"/>.
    /// </summary>
    /// <remarks>
    /// Decoded text is never longer than its source, so a destination of
    /// <c>raw.Length</c> bytes is always large enough. The destination may be the same memory as
    /// the source. Unknown or malformed references are copied unchanged. A character reference to
    /// a code point that XML does not allow, or to a surrogate, becomes U+FFFD.
    /// </remarks>
    /// <returns>The number of bytes written.</returns>
    public static int Decode(ReadOnlySpan<byte> raw, Span<byte> destination)
    {
        if (destination.Length < raw.Length)
        {
            throw new ArgumentException("The destination must be at least as long as the source.", nameof(destination));
        }

        int written = 0;
        while (true)
        {
            int amp = raw.IndexOf((byte)'&');
            if (amp < 0)
            {
                raw.CopyTo(destination[written..]);
                return written + raw.Length;
            }

            raw[..amp].CopyTo(destination[written..]);
            written += amp;
            raw = raw[amp..];

            int semicolon = raw[..Math.Min(raw.Length, MaxReferenceBytes)].IndexOf((byte)';');
            if (semicolon > 1 && TryDecodeReference(raw[1..semicolon], destination[written..], out int produced))
            {
                written += produced;
                raw = raw[(semicolon + 1)..];
            }
            else
            {
                destination[written++] = (byte)'&';
                raw = raw[1..];
            }
        }
    }

    /// <summary>Decodes <paramref name="raw"/> and appends the result to <paramref name="writer"/>.</summary>
    public static void DecodeTo(ReadOnlySpan<byte> raw, IBufferWriter<byte> writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        Span<byte> destination = writer.GetSpan(raw.Length);
        writer.Advance(Decode(raw, destination));
    }

    // Decodes the text between '&' and ';'. Every result is shorter than the reference it
    // replaces, which is what makes in-place decoding safe.
    private static bool TryDecodeReference(ReadOnlySpan<byte> body, Span<byte> destination, out int produced)
    {
        produced = 1;
        switch (body)
        {
            case [(byte)'l', (byte)'t']:
                destination[0] = (byte)'<';
                return true;
            case [(byte)'g', (byte)'t']:
                destination[0] = (byte)'>';
                return true;
            case [(byte)'a', (byte)'m', (byte)'p']:
                destination[0] = (byte)'&';
                return true;
            case [(byte)'q', (byte)'u', (byte)'o', (byte)'t']:
                destination[0] = (byte)'"';
                return true;
            case [(byte)'a', (byte)'p', (byte)'o', (byte)'s']:
                destination[0] = (byte)'\'';
                return true;
            case [(byte)'#', ..]:
                return TryDecodeCharacterReference(body[1..], destination, out produced);
            default:
                produced = 0;
                return false;
        }
    }

    private static bool TryDecodeCharacterReference(ReadOnlySpan<byte> digits, Span<byte> destination, out int produced)
    {
        produced = 0;
        bool parsed = digits is [(byte)'x' or (byte)'X', ..]
            ? Utf8Parser.TryParse(digits[1..], out uint value, out int consumed, 'x') && consumed == digits.Length - 1
            : Utf8Parser.TryParse(digits, out value, out consumed) && consumed == digits.Length;
        if (!parsed || consumed == 0)
        {
            return false;
        }

        if (!IsXmlChar(value) || !Rune.TryCreate(value, out Rune rune))
        {
            ReplacementCharacter.CopyTo(destination);
            produced = ReplacementCharacter.Length;
            return true;
        }

        produced = rune.EncodeToUtf8(destination);
        return true;
    }

    // XML 1.0 Char production: #x9 | #xA | #xD | [#x20-#xD7FF] | [#xE000-#xFFFD] | [#x10000-#x10FFFF].
    private static bool IsXmlChar(uint value) =>
        value is 0x9 or 0xA or 0xD
        || value is >= 0x20 and <= 0xD7FF
        || value is >= 0xE000 and <= 0xFFFD
        || value is >= 0x10000 and <= 0x10FFFF;
}

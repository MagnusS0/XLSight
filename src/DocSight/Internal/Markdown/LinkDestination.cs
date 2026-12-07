using System.Buffers;
using System.Text;

namespace DocSight.Internal.Markdown;

/// <summary>Writes link destinations as Markdown (MD-LNK-02, MD-LNK-04).</summary>
/// <remarks>
/// The external form is the port of <c>format_url</c> in <c>src/render/markdown/escape.rs</c> of anydoc
/// (https://github.com/firecrawl/anydoc, MIT).
/// </remarks>
internal static class LinkDestination
{
    private const string Hex = "0123456789ABCDEF";

    /// <summary>
    /// Writes a destination that is a URL or a relative path. <c>&lt;</c>, <c>&gt;</c>, <c>|</c> and control characters
    /// become <c>%XX</c> escapes. A destination with white space or parentheses is wrapped in <c>&lt;...&gt;</c>.
    /// </summary>
    /// <param name="destination">The destination as UTF-8. Bytes that are not valid UTF-8 become <c>%XX</c> escapes.</param>
    /// <param name="unit">The unit buffer to append to.</param>
    public static void WriteExternal(ReadOnlySpan<byte> destination, UnitBuffer unit)
    {
        bool wrap = NeedsWrapping(destination);
        if (wrap)
        {
            unit.WriteByte((byte)'<');
        }

        int position = 0;
        while (position < destination.Length)
        {
            OperationStatus status = Rune.DecodeFromUtf8(destination[position..], out Rune rune, out int consumed);
            if (status != OperationStatus.Done)
            {
                WritePercent(destination[position], unit);
                position++;
                continue;
            }

            switch (rune.Value)
            {
                case '<':
                    unit.Write("%3C"u8);
                    break;
                case '>':
                    unit.Write("%3E"u8);
                    break;
                case '|':
                    unit.Write("%7C"u8);
                    break;
                case '\\':
                    // A backslash before ')' or '>' would escape it, and a destination that ends in one is no link (MD-LNK-02).
                    unit.Write("%5C"u8);
                    break;
                case '&' when MarkdownEscaper.EntityAhead(destination[position..], textContinues: false):
                    // A renderer decodes a character reference before it reads the scheme, so "javascript&#58;" would be a script
                    // URL. "&amp;" is decoded once, to the "&" that the document has, so the URL is unchanged (MD-LNK-02).
                    unit.Write("&amp;"u8);
                    break;
                default:
                    WriteCharacter(destination.Slice(position, consumed), rune, unit);
                    break;
            }

            position += consumed;
        }

        if (wrap)
        {
            unit.WriteByte((byte)'>');
        }
    }

    // A character with no special meaning stays; a control character becomes %XX for each of its bytes.
    private static void WriteCharacter(ReadOnlySpan<byte> bytes, Rune rune, UnitBuffer unit)
    {
        if (!Rune.IsControl(rune))
        {
            unit.Write(bytes);
            return;
        }

        foreach (byte b in bytes)
        {
            WritePercent(b, unit);
        }
    }

    /// <summary>
    /// Tests whether a destination may be written (MD-LNK-03). A destination whose scheme is <c>javascript</c>, <c>vbscript</c> or
    /// <c>data</c> may not, and an image destination may not have the scheme <c>file</c> either (MD-LNK-05). The scheme is read as a
    /// browser reads it: ASCII case-insensitive, after leading white space and control characters, and with tab and line-end
    /// characters inside it ignored. A character reference such as <c>javascript&amp;#58;</c> has no scheme, because <c>&amp;</c>
    /// is not a scheme character and <see cref="WriteExternal"/> writes it as <c>&amp;amp;</c>.
    /// </summary>
    /// <param name="destination">The destination as UTF-8.</param>
    /// <param name="isImage">Whether the destination is the source of an image.</param>
    /// <returns><see langword="false"/> when the destination has a scheme that DocSight does not write.</returns>
    public static bool IsUsable(ReadOnlySpan<byte> destination, bool isImage)
    {
        int position = 0;
        while (position < destination.Length && destination[position] <= (byte)' ')
        {
            position++;
        }

        Span<byte> scheme = stackalloc byte[16];
        int length = 0;
        bool first = true;
        for (; position < destination.Length; position++)
        {
            byte b = destination[position];
            if (b is (byte)'\t' or (byte)'\n' or (byte)'\r')
            {
                continue;
            }

            if (b == (byte)':')
            {
                break;
            }

            bool schemeCharacter = char.IsAsciiLetter((char)b) || (!first && (char.IsAsciiDigit((char)b) || b is (byte)'+' or (byte)'-' or (byte)'.'));
            if (!schemeCharacter)
            {
                return true;
            }

            first = false;
            if (length == scheme.Length)
            {
                // No unusable scheme is this long.
                return true;
            }

            scheme[length++] = (byte)(b | 0x20);
        }

        if (position == destination.Length)
        {
            return true;
        }

        ReadOnlySpan<byte> name = scheme[..length];
        return !(name.SequenceEqual("javascript"u8) || name.SequenceEqual("vbscript"u8) || name.SequenceEqual("data"u8) || (isImage && name.SequenceEqual("file"u8)));
    }

    /// <summary>Writes <c>#</c> and a bookmark name. Only ASCII letters, digits and <c>-._~</c> stay as they are; every other byte becomes <c>%XX</c>.</summary>
    /// <param name="name">The bookmark name as UTF-8.</param>
    /// <param name="unit">The unit buffer to append to.</param>
    public static void WriteInternal(ReadOnlySpan<byte> name, UnitBuffer unit)
    {
        unit.WriteByte((byte)'#');
        foreach (byte b in name)
        {
            if (char.IsAsciiLetterOrDigit((char)b) || b is (byte)'-' or (byte)'.' or (byte)'_' or (byte)'~')
            {
                unit.WriteByte(b);
            }
            else
            {
                WritePercent(b, unit);
            }
        }
    }

    // After the escapes, white space remains only as a non-control character, so this tests the destination as written.
    private static bool NeedsWrapping(ReadOnlySpan<byte> destination)
    {
        int position = 0;
        while (position < destination.Length)
        {
            if (Rune.DecodeFromUtf8(destination[position..], out Rune rune, out int consumed) == OperationStatus.Done
                && (rune.Value is '(' or ')' || (Rune.IsWhiteSpace(rune) && !Rune.IsControl(rune))))
            {
                return true;
            }

            position += consumed;
        }

        return false;
    }

    private static void WritePercent(byte value, UnitBuffer unit)
    {
        unit.WriteByte((byte)'%');
        unit.WriteByte((byte)Hex[value >> 4]);
        unit.WriteByte((byte)Hex[value & 0xF]);
    }
}

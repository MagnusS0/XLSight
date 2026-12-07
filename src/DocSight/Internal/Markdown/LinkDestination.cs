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
                default:
                    if (Rune.IsControl(rune))
                    {
                        for (int i = 0; i < consumed; i++)
                        {
                            WritePercent(destination[position + i], unit);
                        }
                    }
                    else
                    {
                        unit.Write(destination.Slice(position, consumed));
                    }

                    break;
            }

            position += consumed;
        }

        if (wrap)
        {
            unit.WriteByte((byte)'>');
        }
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

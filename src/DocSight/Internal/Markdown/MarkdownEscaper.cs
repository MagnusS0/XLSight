using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Escapes document text so that it cannot parse as Markdown syntax in its context (MD-ESC-01 to MD-ESC-06).
/// </summary>
/// <remarks>
/// <para>
/// This is a port of <c>escape_text</c> in <c>src/render/markdown/escape.rs</c> of anydoc
/// (https://github.com/firecrawl/anydoc, MIT) over UTF-8. The port is the conservative form of the
/// escaper: a pairable delimiter (<c>*</c>, <c>_</c>, <c>~</c>, <c>`</c>, <c>[</c> and <c>$</c>) is escaped as if a partner followed
/// it, without the look-ahead for a real partner that MD-ESC-03 describes. The result parses to the
/// same text and differs from the full escaper only by extra backslashes. The look-ahead needs the
/// delimiters of later items and belongs to the full escaper.
/// </para>
/// </remarks>
internal static class MarkdownEscaper
{
    /// <summary>Appends <paramref name="text"/> to <paramref name="destination"/> with Markdown syntax escaped.</summary>
    /// <param name="text">Valid, cleaned UTF-8 text without line breaks.</param>
    /// <param name="context">Where the text is rendered.</param>
    /// <param name="options">Where the text sits relative to its neighbours.</param>
    /// <param name="destination">The unit buffer to append to.</param>
    /// <param name="anchors">The anchors of the paragraph. The method writes those that sit inside the text, without changing any escaping decision.</param>
    /// <param name="baseOffset">The offset of <paramref name="text"/> in the paragraph text, for the positions of the anchors.</param>
    public static void Escape(ReadOnlySpan<byte> text, InlineContext context, EscapeOptions options, UnitBuffer destination, ref AnchorCursor anchors, int baseOffset)
    {
        destination.Tally?.Literals(text);
        bool lineHasContent = !(options.AtLineStart && context == InlineContext.Block);
        int index = 0;
        Rune previous = default;
        while (index < text.Length)
        {
            anchors.WriteInsideUpTo(baseOffset + index, destination);
            Rune.DecodeFromUtf8(text[index..], out Rune current, out int width);
            int nextIndex = index + width;
            Rune next = default;
            bool hasNext = nextIndex < text.Length && Rune.DecodeFromUtf8(text[nextIndex..], out next, out _) == OperationStatus.Done;
            bool startOfLine = !lineHasContent;
            lineHasContent |= !Rune.IsWhiteSpace(current);
            bool nextNonSpace = hasNext ? !Rune.IsWhiteSpace(next) : options.TrailingActive || options.TrailingNonSpace;
            var around = new Neighbours(previous, next, hasNext, startOfLine, nextNonSpace);

            switch (Decide(current, text, index, around, options, context, out int digitsEnd))
            {
                case EscapeAction.Backslash:
                    destination.WriteByte((byte)'\\');
                    destination.Write(current);
                    break;
                case EscapeAction.Entity:
                    destination.Write("&amp;"u8);
                    break;
                case EscapeAction.NumberMarker:
                    destination.Write(text[index..digitsEnd]);
                    destination.WriteByte((byte)'\\');
                    destination.WriteByte(text[digitsEnd]);
                    previous = new Rune(text[digitsEnd]);
                    index = digitsEnd + 1;
                    continue;
                default:
                    destination.Write(current);
                    break;
            }

            previous = current;
            index = nextIndex;
        }

        anchors.WriteInsideUpTo(baseOffset + text.Length, destination);
    }

    private static EscapeAction Decide(Rune current, ReadOnlySpan<byte> text, int index, in Neighbours around, in EscapeOptions options, InlineContext context, out int digitsEnd)
    {
        digitsEnd = 0;
        if (current.Value >= 0x80)
        {
            return EscapeAction.Copy;
        }

        switch ((char)current.Value)
        {
            case '\\' or '`' or '[':
                return ToAction(escape: true);
            case '(' when index == 0 && options.AfterReference:
                return ToAction(escape: true);
            case ':' when index == 0 && options.AfterLeadingReference:
                return ToAction(escape: true);
            case ']':
                return ToAction(options.InLabel);
            case '$':
                return ToAction(around.NextNonSpace);
            case '~':
                return ToAction(options.Styled || around.NextNonSpace);
            case '*':
                return ToAction(options.Styled || around.StartOfLine || around.NextNonSpace);
            case '_':
                return ToAction(options.Styled || (around.NextNonSpace && !(IsAlphanumeric(around.Previous) && around.HasNext && IsAlphanumeric(around.Next))));
            case '<':
                return ToAction((!around.HasNext && options.TextContinues)
                    || (around.HasNext && around.Next.Value < 0x80 && (char.IsAsciiLetter((char)around.Next.Value) || around.Next.Value is '/' or '!' or '?')));
            case '!':
                return ToAction(!around.HasNext && options.TrailingActive);
            case '|':
                // A row is split into cells before the text is parsed, so a pipe is syntax in a cell (MD-TBL-07).
                return ToAction(context == InlineContext.Cell);
            case '&':
                return EntityAhead(text[index..], options.TextContinues) ? EscapeAction.Entity : EscapeAction.Copy;
            default:
                return around.StartOfLine ? DecideAtLineStart((char)current.Value, text, index, around, out digitsEnd) : EscapeAction.Copy;
        }
    }

    // Characters that start block syntax, which matters only at the start of an output line.
    private static EscapeAction DecideAtLineStart(char value, ReadOnlySpan<byte> text, int index, in Neighbours around, out int digitsEnd)
    {
        digitsEnd = 0;
        switch (value)
        {
            case '#':
                return ToAction(HashesEndTheLine(text, index));
            case '-':
                return ToAction(!around.NextNonSpace || LineHasOnly(text[index..], (byte)'-'));
            case '+':
                return ToAction(!around.NextNonSpace);
            case '>':
                return ToAction(escape: true);
            case '=':
                return ToAction(LineHasOnly(text[index..], (byte)'='));
            case >= '0' and <= '9':
                digitsEnd = index;
                while (digitsEnd < text.Length && text[digitsEnd] is >= (byte)'0' and <= (byte)'9')
                {
                    digitsEnd++;
                }

                bool delimiter = digitsEnd < text.Length && text[digitsEnd] is (byte)'.' or (byte)')';
                return delimiter && (digitsEnd + 1 == text.Length || IsWhiteSpaceAt(text, digitsEnd + 1))
                    ? EscapeAction.NumberMarker
                    : EscapeAction.Copy;
            default:
                return EscapeAction.Copy;
        }
    }

    private static EscapeAction ToAction(bool escape) => escape ? EscapeAction.Backslash : EscapeAction.Copy;

    // Matches Rust's char::is_alphanumeric closely: letters and every kind of number.
    private static bool IsAlphanumeric(Rune rune) =>
        rune.Value != 0 && (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber);

    private static bool IsWhiteSpaceAt(ReadOnlySpan<byte> text, int index) =>
        Rune.DecodeFromUtf8(text[index..], out Rune rune, out _) == OperationStatus.Done && Rune.IsWhiteSpace(rune);

    // A run of '#' followed by white space or the end of the line opens a heading.
    private static bool HashesEndTheLine(ReadOnlySpan<byte> text, int start)
    {
        int end = start;
        while (end < text.Length && text[end] == (byte)'#')
        {
            end++;
        }

        return end == text.Length || IsWhiteSpaceAt(text, end);
    }

    // True when the rest of the line has only the given byte, spaces and tabs: a setext underline or a thematic break.
    private static bool LineHasOnly(ReadOnlySpan<byte> rest, byte value)
    {
        foreach (byte b in rest)
        {
            if (b != value && b != (byte)' ' && b != (byte)'\t')
            {
                return false;
            }
        }

        return true;
    }

    // The text starts with '&'. True when it begins a character or entity reference. When the text continues in the next piece,
    // a name that reaches the end of the text can still get its ';' there, and so can a lone '&'.
    internal static bool EntityAhead(ReadOnlySpan<byte> text, bool textContinues)
    {
        if (text.Length > 1 && text[1] == (byte)'#')
        {
            return true;
        }

        int end = 1;
        while (end < text.Length && char.IsAsciiLetterOrDigit((char)text[end]))
        {
            end++;
        }

        if (end == text.Length)
        {
            return textContinues;
        }

        return end > 1 && text[end] == (byte)';';
    }

    private enum EscapeAction : byte
    {
        Copy,
        Backslash,
        Entity,
        NumberMarker,
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Neighbours(Rune Previous, Rune Next, bool HasNext, bool StartOfLine, bool NextNonSpace);
}

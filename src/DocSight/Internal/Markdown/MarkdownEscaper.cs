using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Escapes document text so that it cannot parse as Markdown syntax in its context (MD-ESC-01 to MD-ESC-07).
/// </summary>
/// <remarks>
/// <para>
/// This is a port of <c>escape_text</c> in <c>src/render/markdown/escape.rs</c> of anydoc
/// (https://github.com/firecrawl/anydoc, MIT) over UTF-8. A pairable delimiter (<c>*</c>, <c>_</c>, <c>~</c>, <c>`</c>, <c>[</c> and <c>$</c>)
/// is escaped only when a partner can pair with it: a later partner run in the text, or one that the later runs of the paragraph supply
/// (<see cref="EscapeOptions.Ahead"/>). Where the later text is unknown, the delimiter is escaped as if a partner followed it.
/// </para>
/// <para>
/// DocSight differs from anydoc in the cases that a renderer reads differently from the text alone. An anchor that the renderer
/// writes into the text counts as a non-space neighbour. In a table cell, the blocks of the cell are one inline container, so an
/// opener that a block leaves unescaped is carried to the later blocks, which escape every character that could close it, and every
/// backtick of a cell is escaped. A literal <c>*</c> or <c>~</c> directly after an emphasis marker, a <c>|</c> at the start of a line, a
/// trailing <c>#</c> of a heading and the delimiter row of a table after a hard break are escaped as well (MD-ESC-03, MD-ESC-04, MD-ESC-06).
/// </para>
/// </remarks>
internal static class MarkdownEscaper
{
    // A paragraph holds at most 64 anchors (MD-LNK-04).
    private const int MaxAnchorOffsets = 64;

    private static readonly SearchValues<byte> s_plain = SearchValues.Create(" abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"u8);

    /// <summary>Appends <paramref name="text"/> to <paramref name="destination"/> with Markdown syntax escaped.</summary>
    /// <param name="text">Valid, cleaned UTF-8 text without line breaks.</param>
    /// <param name="context">Where the text is rendered.</param>
    /// <param name="options">Where the text sits relative to its neighbours.</param>
    /// <param name="destination">The unit buffer to append to.</param>
    /// <param name="anchors">The anchors of the paragraph. The method writes those that sit inside the text.</param>
    /// <param name="baseOffset">The offset of <paramref name="text"/> in the paragraph text, for the positions of the anchors.</param>
    public static void Escape(ReadOnlySpan<byte> text, InlineContext context, EscapeOptions options, UnitBuffer destination, ref AnchorCursor anchors, int baseOffset)
    {
        Delims carry = Delims.None;
        Escape(text, context, options, destination, ref anchors, baseOffset, ref carry);
    }

    /// <summary>Appends <paramref name="text"/> to <paramref name="destination"/> with Markdown syntax escaped, and carries the openers of a table cell.</summary>
    /// <param name="text">Valid, cleaned UTF-8 text without line breaks.</param>
    /// <param name="context">Where the text is rendered.</param>
    /// <param name="options">Where the text sits relative to its neighbours.</param>
    /// <param name="destination">The unit buffer to append to.</param>
    /// <param name="anchors">The anchors of the paragraph. The method writes those that sit inside the text.</param>
    /// <param name="baseOffset">The offset of <paramref name="text"/> in the paragraph text, for the positions of the anchors.</param>
    /// <param name="carry">
    /// In a table cell: the openers that the earlier text of the cell left unescaped. A delimiter that could close one of them is escaped, and the
    /// method adds each opener that it leaves unescaped. Outside a cell the value is not read or changed.
    /// </param>
    public static void Escape(ReadOnlySpan<byte> text, InlineContext context, EscapeOptions options, UnitBuffer destination, ref AnchorCursor anchors, int baseOffset, ref Delims carry)
    {
        destination.Tally?.Literals(text);
        bool lineHasContent = !(options.AtLineStart && context == InlineContext.Block);

        Span<int> last = stackalloc int[PartnerSearch.Slots];
        Span<int> offsets = anchors.HasInside ? stackalloc int[MaxAnchorOffsets] : default;
        int offsetCount = FindPartners(text, options, anchors, baseOffset, offsets, last);
        var search = new Search(last, offsets[..offsetCount], options.Before);
        Delims carriedIn = carry;
        bool previousEscaped = false;
        bool hasAnchors = anchors.HasInside;
        int index = 0;
        Rune previous = options.Before != 0 ? new Rune(options.Before) : default;
        while (index < text.Length)
        {
            // Letters and spaces never need a decision, so a run of them is copied as it is.
            int plain = hasAnchors ? 0 : PlainLength(text[index..]);
            if (plain > 0)
            {
                destination.Write(text.Slice(index, plain));
                previous = new Rune(text[index + plain - 1]);
                previousEscaped = false;
                lineHasContent |= text.Slice(index, plain).ContainsAnyExcept((byte)' ');
                index += plain;
                continue;
            }

            if (anchors.WriteInsideUpTo(baseOffset + index, destination))
            {
                // The anchor is the character before this one: it is neither white space nor alphanumeric, and it starts the line, so no block syntax follows it.
                previous = default;
                lineHasContent = true;
                previousEscaped = false;
            }

            Neighbours around = Look(text, index, previous, previousEscaped, !lineHasContent, options, anchors, baseOffset, out Rune current, out int nextIndex);
            lineHasContent |= !Rune.IsWhiteSpace(current);

            EscapeAction action = Decide(current, text, index, around, options, context, ref search, carriedIn, out int digitsEnd);
            if (action == EscapeAction.NumberMarker)
            {
                WriteNumberMarker(text, index, digitsEnd, destination);
                previous = new Rune(text[digitsEnd]);
                previousEscaped = false;
                index = digitsEnd + 1;
                continue;
            }

            WriteCharacter(action, current, destination);
            if (action == EscapeAction.Copy && context == InlineContext.Cell)
            {
                carry |= OpenedBy(current, around);
            }

            previous = current;
            previousEscaped = action == EscapeAction.Backslash;
            index = nextIndex;
        }

        anchors.WriteInsideUpTo(baseOffset + text.Length, destination);
    }

    // The length of the run of letters and spaces at the start of the text.
    private static int PlainLength(ReadOnlySpan<byte> rest)
    {
        int length = rest.IndexOfAnyExcept(s_plain);
        return length < 0 ? rest.Length : length;
    }

    // Finds the partner runs of the text, and the offsets of the anchors that are written into it. Returns the number of offsets.
    private static int FindPartners(ReadOnlySpan<byte> text, in EscapeOptions options, in AnchorCursor anchors, int baseOffset, Span<int> offsets, Span<int> last)
    {
        if (!PartnerSearch.HasDelimiter(text))
        {
            last.Fill(-1);
            return 0;
        }

        int count = anchors.CopyInsideOffsets(baseOffset, text.Length, offsets);
        PartnerSearch.LastPartners(text, offsets[..count], options.Before, last);
        return count;
    }

    // Reads the character at index and what is around it, including an anchor that is written between this character and the next.
    private static Neighbours Look(ReadOnlySpan<byte> text, int index, Rune previous, bool previousEscaped, bool startOfLine, in EscapeOptions options, in AnchorCursor anchors, int baseOffset, out Rune current, out int nextIndex)
    {
        Rune.DecodeFromUtf8(text[index..], out current, out int width);
        nextIndex = index + width;
        Rune next = default;
        bool hasNext = nextIndex < text.Length && Rune.DecodeFromUtf8(text[nextIndex..], out next, out _) == OperationStatus.Done;
        bool anchorNext = anchors.InsideAtOrBefore(baseOffset + nextIndex);
        bool nextNonSpace = anchorNext || (hasNext ? !Rune.IsWhiteSpace(next) : !options.TrailingSpace && (options.TrailingActive || options.TrailingNonSpace));
        return new Neighbours(previous, anchorNext ? default : next, hasNext, startOfLine, nextNonSpace, previousEscaped);
    }

    // The digits of a list marker, then the escaped delimiter: 1\. text.
    private static void WriteNumberMarker(ReadOnlySpan<byte> text, int index, int digitsEnd, UnitBuffer destination)
    {
        destination.Write(text[index..digitsEnd]);
        destination.WriteByte((byte)'\\');
        destination.WriteByte(text[digitsEnd]);
    }

    private static void WriteCharacter(EscapeAction action, Rune current, UnitBuffer destination)
    {
        switch (action)
        {
            case EscapeAction.Backslash or EscapeAction.BreakGuard:
                destination.WriteByte((byte)'\\');
                destination.Write(current);
                break;
            case EscapeAction.Entity:
                destination.Write("&amp;"u8);
                break;
            default:
                destination.Write(current);
                break;
        }
    }

    private static EscapeAction Decide(
        Rune current,
        ReadOnlySpan<byte> text,
        int index,
        in Neighbours around,
        in EscapeOptions options,
        InlineContext context,
        ref Search search,
        Delims carry,
        out int digitsEnd)
    {
        digitsEnd = 0;
        if (current.Value >= 0x80)
        {
            return EscapeAction.Copy;
        }

        if (options.AfterNumber && index == 0 && current.Value is '.' or ')')
        {
            // The number before it started the line: "7." with white space after it would start a list (MD-ESC-04).
            return EscapeAction.Backslash;
        }

        switch ((char)current.Value)
        {
            case '\\':
                return ToAction(escape: true);
            case '`':
                return ToAction(options.Styled || Paired(Delims.Backtick, options, search, index) || FenceAtLineStart(text, index, options, context, ref search) || EveryBacktickIsEscaped(context));
            case '[':
                return ToAction(options.InLabel || Paired(Delims.CloseBracket, options, search, index) || BracketStartsSyntax(index, around, options));
            case '(' when index == 0 && options.AfterReference:
                return ToAction(escape: true);
            case ':' when index == 0 && options.AfterLeadingReference:
                return ToAction(escape: true);
            case ':':
                return around.StartOfLine ? ToAction(TableRowAfterBreak(text[index..], options)) : EscapeAction.Copy;
            case ']':
                return ToAction(options.InLabel || ((carry & Delims.OpenBracket) != Delims.None && ClosingBracketMayContinue(around)));
            case '$':
                return ToAction((around.NextNonSpace && Paired(Delims.Dollar, options, search, index)) || ClosesCarried(Delims.Dollar, carry, text, index, ref search) || RunMateEscaped(around, current)
                    || (index == 0 && options.AfterMarker == (byte)'$') || (around.StartOfLine && around.HasNext && around.Next.Value == '$'));
            case '_' when around.StartOfLine && !options.Styled && ThematicBreak(text[index..], (byte)'_'):
                // Only this character needs the backslash: the rest of the run keeps the neighbours that the search saw.
                return EscapeAction.BreakGuard;
            case '~' or '*' or '_':
                return ToAction(DelimiterEscapes((char)current.Value, text, index, around, options, context, ref search, carry) || RunMateEscaped(around, current));
            case '<':
                return ToAction((!around.HasNext && options.TextContinues)
                    || (around.HasNext && around.Next.Value < 0x80 && (char.IsAsciiLetter((char)around.Next.Value) || around.Next.Value is '/' or '!' or '?')));
            case '!':
                return ToAction(!around.HasNext && options.TrailingActive);
            case '|':
                // A row is split into cells before the text is parsed, so a pipe is syntax in a cell (MD-TBL-07). At the start of a line it
                // could make the line a table row, with the line before it as the header (MD-ESC-04).
                return ToAction(context == InlineContext.Cell || around.StartOfLine);
            case '&':
                return EntityAhead(text[index..], options.TextContinues) ? EscapeAction.Entity : EscapeAction.Copy;
            case '#' when context == InlineContext.Heading:
                return ToAction(ClosesHeading(text, index, around, options));
            default:
                return around.StartOfLine ? DecideAtLineStart((char)current.Value, text, index, around, options, out digitsEnd) : EscapeAction.Copy;
        }
    }

    // Whether a '~', '*' or '_' is escaped: inside emphasis, when a partner could pair with it, next to a written marker,
    // or when it could close an opener that an earlier block of the cell left.
    private static bool DelimiterEscapes(char c, ReadOnlySpan<byte> text, int index, in Neighbours around, in EscapeOptions options, InlineContext context, ref Search search, Delims carry)
    {
        if (options.Styled)
        {
            return true;
        }

        switch (c)
        {
            case '~':
                return (around.NextNonSpace && PairedLater(Delims.Tilde, options, ref search, text, index))
                    || (index == 0 && options.AfterMarker == (byte)'~')
                    || FenceAtLineStart(text, index, options, context, ref search)
                    || ClosesCarried(Delims.Tilde, carry, text, index, ref search);
            case '*':
                return around.StartOfLine
                    || (around.NextNonSpace && PairedLater(Delims.Star, options, ref search, text, index))
                    || (index == 0 && options.AfterMarker == (byte)'*')
                    || ClosesCarried(Delims.Star, carry, text, index, ref search);
            default:
                return (around.NextNonSpace && !Intraword(around) && PairedLater(Delims.Underscore, options, ref search, text, index))
                    || ClosesCarried(Delims.Underscore, carry, text, index, ref search);
        }
    }

    // A run of identical delimiters is escaped together once it starts escaped. The characters after an escaped one form a delimiter run of their own, with
    // other neighbours, and a raw one there could close an opener that the search did not count.
    private static bool RunMateEscaped(in Neighbours around, Rune current) => around.PreviousEscaped && around.Previous.Value == current.Value;

    // Every backtick of a cell is escaped, so the only code spans of a cell are the ones that DocSight writes (MD-ESC-03).
    private static bool EveryBacktickIsEscaped(InlineContext context) => context == InlineContext.Cell;

    // An opening bracket that starts syntax whatever follows it: "![" could start an image, "^[" an inline note and "[^" a note reference (MD-ESC-07). At the
    // end of a piece of a long paragraph the next piece can supply the "^", and a run that starts in the middle of a line may follow one.
    private static bool BracketStartsSyntax(int index, in Neighbours around, in EscapeOptions options) =>
        around.Previous.Value is '!' or '^'
        || (around.HasNext && around.Next.Value == '^')
        || (!around.HasNext && options.TextContinues)
        || (index == 0 && !options.AtLineStart && options.Before == 0);

    // A closing bracket makes link syntax only when the text goes on with "(", "[" or ":", or when it ends here and the next item is not known.
    private static bool ClosingBracketMayContinue(in Neighbours around) => !around.HasNext || around.Next.Value is 0 or '(' or '[' or ':';

    // Whether a partner can pair with the delimiter at index: the later text of the paragraph supplies one, or the run holds one after the index.
    private static bool Paired(Delims slot, in EscapeOptions options, in Search search, int index) =>
        options.TrailingActive || (options.Ahead & slot) != Delims.None || search.Last(slot) > index;

    // Like Paired for a character that pairs by flanking. A run of identical delimiters is one delimiter run, which cannot pair with itself, so only a partner run
    // after the one that holds the character counts (a deliberate narrowing of the anydoc rule, which counts the last character of the own run).
    private static bool PairedLater(Delims slot, in EscapeOptions options, ref Search search, ReadOnlySpan<byte> text, int index)
    {
        if (options.TrailingActive || (options.Ahead & slot) != Delims.None)
        {
            return true;
        }

        return search.Last(slot) >= search.RunEnd(text, index);
    }

    // A line of three or more of the same character, with only spaces and tabs between, is a thematic break.
    private static bool ThematicBreak(ReadOnlySpan<byte> rest, byte value)
    {
        int count = 0;
        foreach (byte b in rest)
        {
            if (b == value)
            {
                count++;
            }
            else if (b != (byte)' ' && b != (byte)'\t')
            {
                return false;
            }
        }

        return count >= 3;
    }

    // '_' between two alphanumeric characters is part of a word and cannot open or close.
    private static bool Intraword(in Neighbours around) =>
        PartnerSearch.IsAlphanumeric(around.Previous) && around.HasNext && PartnerSearch.IsAlphanumeric(around.Next);

    // A character that could close an opener that an earlier block of the cell left (MD-ESC-03).
    private static bool ClosesCarried(Delims slot, Delims carry, ReadOnlySpan<byte> text, int index, ref Search search) =>
        (carry & slot) != Delims.None && search.RunCanPartner(text, index);

    // The openers that an unescaped character leaves in a table cell. The end of a block counts as a non-space: a <br> follows when
    // another block comes, and the writer does not know that yet.
    private static Delims OpenedBy(Rune current, in Neighbours around)
    {
        if (current.Value >= 0x80)
        {
            return Delims.None;
        }

        bool opens = !around.HasNext || around.NextNonSpace;
        switch ((char)current.Value)
        {
            case '[':
                return Delims.OpenBracket;
            case '$' when opens:
                return Delims.Dollar;
            case '*' when opens:
                return Delims.Star;
            case '~' when opens:
                return Delims.Tilde;
            case '_' when opens && !Intraword(around):
                return Delims.Underscore;
            default:
                return Delims.None;
        }
    }

    // A run of three or more backticks or tildes at the start of a line opens a code fence (MD-ESC-06).
    private static bool FenceAtLineStart(ReadOnlySpan<byte> text, int index, in EscapeOptions options, InlineContext context, ref Search search) =>
        options.AtLineStart && context == InlineContext.Block && search.RunOpensFence(text, index);

    // A '#' at the end of a heading that starts the text or follows a space is a closing sequence, which CommonMark drops. Only the first '#' of a run
    // needs the backslash: the others follow a '#' and are no closing sequence then.
    private static bool ClosesHeading(ReadOnlySpan<byte> text, int index, in Neighbours around, in EscapeOptions options)
    {
        if (!options.EndsLine)
        {
            return false;
        }

        // At the start of the run the character before is not known here: the run follows the heading marker or another run, which is
        // plain text of the same line. The escape is then harmless, and without it the whole text could be a closing sequence.
        if ((index > 0 || around.Previous.Value != 0) && !Rune.IsWhiteSpace(around.Previous))
        {
            return false;
        }

        int end = index;
        while (end < text.Length && text[end] == (byte)'#')
        {
            end++;
        }

        return IsAllWhiteSpace(text[end..]);
    }

    private static bool IsAllWhiteSpace(ReadOnlySpan<byte> text)
    {
        int position = 0;
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                return false;
            }

            position += consumed;
        }

        return true;
    }

    // A line after a hard break that holds only '-', ':', '|', spaces and tabs, with a '-' and a '|' or a ':', would be the delimiter row of a table, with
    // the line before it as the header row (MD-ESC-04). GFM reads a row such as "-:" as the delimiter of a table with one column and no pipes.
    private static bool TableRowAfterBreak(ReadOnlySpan<byte> rest, in EscapeOptions options)
    {
        if (!options.AfterBreak || !options.EndsLine)
        {
            return false;
        }

        bool dash = false;
        bool marked = false;
        foreach (byte b in rest)
        {
            switch (b)
            {
                case (byte)'-':
                    dash = true;
                    break;
                case (byte)'|' or (byte)':':
                    marked = true;
                    break;
                case (byte)' ' or (byte)'\t':
                    break;
                default:
                    return false;
            }
        }

        return dash && marked;
    }

    // Characters that start block syntax, which matters only at the start of an output line.
    private static EscapeAction DecideAtLineStart(char value, ReadOnlySpan<byte> text, int index, in Neighbours around, in EscapeOptions options, out int digitsEnd)
    {
        digitsEnd = 0;
        switch (value)
        {
            case '#':
                return ToAction(HashesEndTheLine(text, index));
            case '-':
                return ToAction(!around.NextNonSpace || LineHasOnly(text[index..], (byte)'-') || TableRowAfterBreak(text[index..], options));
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
        BreakGuard,
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Neighbours(Rune Previous, Rune Next, bool HasNext, bool StartOfLine, bool NextNonSpace, bool PreviousEscaped);

    // The partner positions of the text, and the anchors that are written into it. The facts about a delimiter run are found once, when the
    // first character of the run is decided, and every later character of the run reuses them, so a long run costs a linear scan.
    [StructLayout(LayoutKind.Auto)]
    private ref struct Search(ReadOnlySpan<int> last, ReadOnlySpan<int> anchors, byte before)
    {
        private readonly ReadOnlySpan<int> _last = last;
        private readonly ReadOnlySpan<int> _anchors = anchors;
        private readonly byte _before = before;
        private int _runStart;
        private int _runEnd;
        private Fact _canPartner;
        private Fact _opensFence;

        private enum Fact : byte
        {
            Unknown,
            No,
            Yes,
        }

        // The index of the last byte of the last partner run of the delimiter, or -1.
        public readonly int Last(Delims slot) => _last[System.Numerics.BitOperations.TrailingZeroCount((int)slot)];

        // The end of the delimiter run that starts at index. An anchor between two identical delimiters ends the first run: the second is a run of its own (MD-LNK-04).
        public int RunEnd(ReadOnlySpan<byte> text, int index)
        {
            Enter(text, index);
            foreach (int offset in _anchors)
            {
                if (offset > index && offset < _runEnd)
                {
                    return offset;
                }
            }

            return _runEnd;
        }

        public bool RunCanPartner(ReadOnlySpan<byte> text, int index)
        {
            Enter(text, index);
            if (_canPartner == Fact.Unknown)
            {
                _canPartner = PartnerSearch.RunCanPartner(text, _runStart, _runEnd, _anchors, _before) ? Fact.Yes : Fact.No;
            }

            return _canPartner == Fact.Yes;
        }

        // Whether the run that holds index has three or more characters and only white space before it.
        public bool RunOpensFence(ReadOnlySpan<byte> text, int index)
        {
            Enter(text, index);
            if (_opensFence == Fact.Unknown)
            {
                _opensFence = _runEnd - _runStart >= 3 && IsAllWhiteSpace(text[.._runStart]) ? Fact.Yes : Fact.No;
            }

            return _opensFence == Fact.Yes;
        }

        // Makes the run of identical characters that holds index the current run.
        private void Enter(ReadOnlySpan<byte> text, int index)
        {
            if (index >= _runStart && index < _runEnd)
            {
                return;
            }

            byte c = text[index];
            int start = index;
            while (start > 0 && text[start - 1] == c)
            {
                start--;
            }

            int end = index + 1;
            while (end < text.Length && text[end] == c)
            {
                end++;
            }

            _runStart = start;
            _runEnd = end;
            _canPartner = Fact.Unknown;
            _opensFence = Fact.Unknown;
        }
    }
}

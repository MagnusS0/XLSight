using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Finds the runs of delimiter characters that can act as the partner of an earlier delimiter (MD-ESC-03).
/// </summary>
/// <remarks>
/// <para>
/// This is a port of <c>partner_slot</c>, <c>can_close</c>, <c>can_close_math</c> and <c>Delims::insert_closers</c> in
/// <c>src/render/markdown/escape.rs</c> of anydoc (https://github.com/firecrawl/anydoc, MIT), over UTF-8. A run of identical
/// delimiter characters is a partner when it can close: a backtick or <c>]</c> always can, a <c>$</c> can after a non-space and
/// before a non-digit, and <c>*</c>, <c>_</c> and <c>~</c> can when they are right-flanking by a test that holds under both definitions of punctuation (review S9).
/// </para>
/// <para>
/// A neighbour that the text does not show counts as the worst case. That holds at the edges of the text, and next to an
/// anchor that the renderer writes into the text (MD-LNK-04): the anchor is a non-space character there, which the text alone
/// would hide.
/// </para>
/// </remarks>
internal static class PartnerSearch
{
    /// <summary>The number of delimiter characters that the search tracks, in the order of <see cref="Delims"/>.</summary>
    public const int Slots = 6;

    private static readonly SearchValues<byte> s_delimiters = SearchValues.Create("*_~`]$"u8);

    /// <summary>Returns whether the text holds a byte that can be a partner.</summary>
    public static bool HasDelimiter(ReadOnlySpan<byte> text) => text.ContainsAny(s_delimiters);

    /// <summary>Returns the partners that the text supplies to an earlier delimiter.</summary>
    /// <param name="text">The text as it is written.</param>
    /// <param name="anchors">The offsets in <paramref name="text"/> where an anchor is written.</param>
    public static Delims Closers(ReadOnlySpan<byte> text, ReadOnlySpan<int> anchors)
    {
        Delims result = Delims.None;
        int at = 0;
        while (at < text.Length)
        {
            int hit = text[at..].IndexOfAny(s_delimiters);
            if (hit < 0)
            {
                break;
            }

            int start = at + hit;
            int end = RunEnd(text, start);
            if (CanPartner(text, start, end, anchors, 0))
            {
                result |= SlotOf(text[start]);
            }

            at = end;
        }

        return result;
    }

    /// <summary>
    /// Returns the partners that styled text supplies. Emphasis escapes everything in its text but a <c>]</c>, and a code span ignores
    /// backslashes, so the styled text still supplies a backtick and a <c>]</c>. A <c>$</c> counts when it follows a non-space.
    /// </summary>
    /// <param name="text">The text of the styled run.</param>
    /// <param name="style">The emphasis of the run.</param>
    public static Delims StyledClosers(ReadOnlySpan<byte> text, RunToggles style)
    {
        Delims result = Delims.None;
        if ((style & (RunToggles.Bold | RunToggles.Italic)) != RunToggles.None)
        {
            result |= Delims.Star;
        }

        if ((style & RunToggles.Strike) != RunToggles.None)
        {
            result |= Delims.Tilde;
        }

        int at = 0;
        while (at < text.Length)
        {
            int hit = text[at..].IndexOfAny((byte)'`', (byte)']', (byte)'$');
            if (hit < 0)
            {
                break;
            }

            int start = at + hit;
            switch (text[start])
            {
                case (byte)'`':
                    result |= Delims.Backtick;
                    break;
                case (byte)']':
                    result |= BracketMayContinue(text, start + 1) ? Delims.CloseBracket : Delims.None;
                    break;
                default:
                    // Any other character counts as an ordinary one, so a digit after '$' does not hide the partner.
                    if (start == 0 || !EndsWithWhiteSpace(text[..start]))
                    {
                        result |= Delims.Dollar;
                    }

                    break;
            }

            at = start + 1;
        }

        return result;
    }

    /// <summary>Fills <paramref name="last"/> with the index of the last byte of the last partner run of each delimiter, or -1.</summary>
    /// <param name="text">The text as it is written.</param>
    /// <param name="anchors">The offsets in <paramref name="text"/> where an anchor is written.</param>
    /// <param name="before">The byte that precedes the text, or 0 when it is not known.</param>
    /// <param name="last">At least <see cref="Slots"/> entries, in the order of <see cref="Delims"/>.</param>
    public static void LastPartners(ReadOnlySpan<byte> text, ReadOnlySpan<int> anchors, byte before, Span<int> last)
    {
        last[..Slots].Fill(-1);
        int at = 0;
        while (at < text.Length)
        {
            int hit = text[at..].IndexOfAny(s_delimiters);
            if (hit < 0)
            {
                break;
            }

            int start = at + hit;
            int end = RunEnd(text, start);
            if (CanPartner(text, start, end, anchors, before))
            {
                last[SlotIndex(text[start])] = end - 1;
            }

            at = end;
        }
    }

    /// <summary>Returns whether the run of delimiter characters that contains <paramref name="index"/> can be a partner.</summary>
    public static bool RunAtCanPartner(ReadOnlySpan<byte> text, int index, ReadOnlySpan<int> anchors, byte before)
    {
        byte c = text[index];
        int start = index;
        while (start > 0 && text[start - 1] == c)
        {
            start--;
        }

        return CanPartner(text, start, RunEnd(text, index), anchors, before);
    }

    /// <summary>Returns the set that holds the delimiter character, or <see cref="Delims.None"/>.</summary>
    public static Delims SlotOf(byte c) => c switch
    {
        (byte)'*' => Delims.Star,
        (byte)'_' => Delims.Underscore,
        (byte)'~' => Delims.Tilde,
        (byte)'`' => Delims.Backtick,
        (byte)']' => Delims.CloseBracket,
        (byte)'$' => Delims.Dollar,
        _ => Delims.None,
    };

    /// <summary>Matches Rust's <c>char::is_alphanumeric</c> closely: letters and every kind of number.</summary>
    internal static bool IsAlphanumeric(Rune rune) =>
        rune.Value != 0 && (Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber);

    private static int SlotIndex(byte c) => c switch
    {
        (byte)'*' => 0,
        (byte)'_' => 1,
        (byte)'~' => 2,
        (byte)'`' => 3,
        (byte)']' => 4,
        _ => 5,
    };

    private static int RunEnd(ReadOnlySpan<byte> text, int start)
    {
        byte c = text[start];
        int end = start + 1;
        while (end < text.Length && text[end] == c)
        {
            end++;
        }

        return end;
    }

    // Whether the run start..end can close a pair. The byte before is what precedes the text on its line when the
    // renderer knows it (the text of a table cell follows a space or a <br>), or 0 when the neighbour is unknown and counts as the worst case. A backtick or ']' always can: a code span pairs by the length of its backtick string, also with an
    // escaped backtick, and brackets pair as link structure.
    private static bool CanPartner(ReadOnlySpan<byte> text, int start, int end, ReadOnlySpan<int> anchors, byte before)
    {
        byte c = text[start];
        if (c == (byte)'`')
        {
            return true;
        }

        bool unknown = AnchorIn(anchors, start, end);
        if (c == (byte)']')
        {
            return unknown || BracketMayContinue(text, end);
        }

        Rune previous = default;
        bool hasPrevious = !unknown && (start > 0 ? Rune.DecodeLastFromUtf8(text[..start], out previous, out _) == OperationStatus.Done : before != 0);
        if (hasPrevious && start == 0)
        {
            previous = new Rune(before);
        }

        Rune next = default;
        bool hasNext = end < text.Length && !unknown && Rune.DecodeFromUtf8(text[end..], out next, out _) == OperationStatus.Done;
        if (c == (byte)'$')
        {
            // Each '$' of a run closes on its own: the first of "$$5" is followed by a '$', not by a digit. This is narrower than anydoc, which tests
            // the character after the whole run.
            return !(hasPrevious && Rune.IsWhiteSpace(previous)) && (end - start > 1 || !(hasNext && next.Value is >= '0' and <= '9'));
        }

        if (hasPrevious && Rune.IsWhiteSpace(previous))
        {
            return false;
        }

        if (hasPrevious && IsPunctuation(previous) && hasNext && IsAlphanumeric(next))
        {
            return false;
        }

        return c != (byte)'_' || !(hasPrevious && IsAlphanumeric(previous) && hasNext && IsAlphanumeric(next));
    }

    // True when an anchor is written at an offset from start to end, both included.
    private static bool AnchorIn(ReadOnlySpan<int> anchors, int start, int end)
    {
        foreach (int offset in anchors)
        {
            if (offset >= start && offset <= end)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns whether a closing bracket that ends before <paramref name="end"/> can still make link syntax with an opening bracket before it: the text
    /// goes on with <c>(</c> (a link), <c>[</c> or <c>:</c> (a reference or its definition), or it ends and the next item is not known. A bracket that
    /// something else follows forms nothing, because DocSight writes no reference definitions.
    /// </summary>
    internal static bool BracketMayContinue(ReadOnlySpan<byte> text, int end) => end >= text.Length || text[end] is (byte)'(' or (byte)'[' or (byte)':';

    // "Punctuation" for the flanking test is the Unicode punctuation categories only. CommonMark 0.31 and markdown-it also count the symbols
    // ($ + < = > ^ ` | ~ and every S category), but cmark-gfm does not, so a character that only one definition calls punctuation is none here: the
    // delimiter can close under the other definition, and the search must see it as a partner (review S9).
    private static bool IsPunctuation(Rune rune) => Rune.IsPunctuation(rune);

    private static bool EndsWithWhiteSpace(ReadOnlySpan<byte> text) =>
        Rune.DecodeLastFromUtf8(text, out Rune last, out _) == OperationStatus.Done && Rune.IsWhiteSpace(last);
}

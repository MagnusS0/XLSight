using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Checks the emphasis markers that were written against the bytes that surround them (MD-INL-10): each marker run is tested for left-flanking and
/// right-flanking as CommonMark defines them, and the markers are paired with the delimiter algorithm of the specification. The test runs under both
/// definitions of punctuation: P (ASCII punctuation and the Unicode categories P, as cmark-gfm counts them) and PS (P and the Unicode categories S, as CommonMark 0.31
/// and markdown-it count them). A marker passes only when it does under both.
/// </summary>
/// <remarks>
/// cmark-gfm (0.29) reads a <c>~</c> next to a <c>*</c> run inconsistently: as punctuation after an opening run, as an ordinary character where a closing run is followed
/// by it or an opening run follows it. The check therefore tries P with <c>~</c> as an ordinary character and P with <c>~</c> as punctuation, as well as PS.
/// </remarks>
internal static class EmphasisCheck
{
    private static readonly PunctuationReading[] s_readings = [PunctuationReading.Narrow, PunctuationReading.NarrowWithTilde, PunctuationReading.Wide, PunctuationReading.WideTildeIsOrdinary];

    [StructLayout(LayoutKind.Auto)]
    private struct Delimiter
    {
        public byte Character;
        public int Length;
        public int Remaining;
        public bool CanOpen;
        public bool CanClose;
        public int FirstMarker;
        public int MarkerCount;
        public int Start;
        public int End;

        // The delimiter stack of the pairing: the nearest earlier and later delimiter that is still on it.
        public int Previous;
        public int Next;

        // The elements that the pairing made from this run, by the side of the run that it used and the width of the element.
        public int OpenedStrong;
        public int OpenedSingle;
        public int ClosedStrong;
        public int ClosedSingle;
    }

    /// <summary>Tests the markers of one rendered piece and sets <see cref="EmphasisMarker.Failed"/> on those that cannot work.</summary>
    /// <param name="written">The unit buffer. The text of the piece starts at <paramref name="pieceStart"/>.</param>
    /// <param name="pieceStart">The offset of the first byte of the piece.</param>
    /// <param name="before">What precedes the piece on its line.</param>
    /// <param name="after">What follows the piece on its line.</param>
    /// <param name="markers">The markers, in the order they were written.</param>
    /// <param name="markerBefore">
    /// The marker character (<c>*</c> or <c>~</c>) that the previous piece ended with, or 0. A run of markers that starts this piece with the same character joins
    /// it into one delimiter run, which no longer pairs as written, so those markers fail.
    /// </param>
    /// <returns><see langword="true"/> when every marker works.</returns>
    public static bool Check(ReadOnlySpan<byte> written, int pieceStart, Neighbour before, Neighbour after, Span<EmphasisMarker> markers, byte markerBefore = 0)
    {
        if (markers.IsEmpty)
        {
            return true;
        }

        Delimiter[] delimiters = ArrayPool<Delimiter>.Shared.Rent(markers.Length);
        try
        {
            int count = Group(markers, delimiters);
            bool ok = true;
            foreach (PunctuationReading reading in s_readings)
            {
                ok &= CheckUnder(written, pieceStart, before, after, markerBefore, markers, delimiters.AsSpan(0, count), reading);
            }

            return ok;
        }
        finally
        {
            ArrayPool<Delimiter>.Shared.Return(delimiters);
        }
    }

    /// <summary>Classifies a character for the flanking rules.</summary>
    /// <param name="rune">The character.</param>
    /// <param name="reading">The definition of punctuation to apply.</param>
    public static Neighbour Classify(Rune rune, PunctuationReading reading)
    {
        UnicodeCategory category = Rune.GetUnicodeCategory(rune);
        if (category == UnicodeCategory.SpaceSeparator || rune.Value is '\t' or '\n' or '\f' or '\r')
        {
            return Neighbour.Space;
        }

        if (rune.IsAscii)
        {
            return IsAsciiPunctuation(rune.Value) && !(rune.Value == (int)'~' && reading is PunctuationReading.Narrow or PunctuationReading.WideTildeIsOrdinary) ? Neighbour.Punctuation : Neighbour.Word;
        }

        return category switch
        {
            UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation
                or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation => Neighbour.Punctuation,
            UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol when reading is PunctuationReading.Wide or PunctuationReading.WideTildeIsOrdinary => Neighbour.Punctuation,
            _ => Neighbour.Word,
        };
    }

    private static bool IsAsciiPunctuation(int value) => value is (>= 0x21 and <= 0x2F) or (>= 0x3A and <= 0x40) or (>= 0x5B and <= 0x60) or (>= 0x7B and <= 0x7E);

    // The markers that touch and have the same character are one delimiter run.
    private static int Group(ReadOnlySpan<EmphasisMarker> markers, Span<Delimiter> delimiters)
    {
        int count = 0;
        int i = 0;
        while (i < markers.Length)
        {
            int last = i;
            int length = markers[i].Width;
            while (last + 1 < markers.Length
                && markers[last + 1].Character == markers[i].Character
                && markers[last + 1].Position == markers[last].Position + markers[last].Width)
            {
                last++;
                length += markers[last].Width;
            }

            delimiters[count++] = new Delimiter
            {
                Character = markers[i].Character,
                Length = length,
                Remaining = length,
                FirstMarker = i,
                MarkerCount = last - i + 1,
                Start = markers[i].Position,
                End = markers[last].Position + markers[last].Width,
            };
            i = last + 1;
        }

        return count;
    }

    private static bool CheckUnder(ReadOnlySpan<byte> written, int pieceStart, Neighbour before, Neighbour after, byte markerBefore, Span<EmphasisMarker> markers, Span<Delimiter> delimiters, PunctuationReading reading)
    {
        bool flankFailed = false;
        foreach (ref Delimiter d in delimiters)
        {
            Neighbour previous = d.Start <= pieceStart ? before : ClassifyLast(written[pieceStart..d.Start], reading);
            Neighbour next = d.End >= written.Length ? after : ClassifyFirst(written[d.End..], reading);
            bool leftFlanking = next != Neighbour.Space && (next != Neighbour.Punctuation || previous != Neighbour.Word);
            bool rightFlanking = previous != Neighbour.Space && (previous != Neighbour.Punctuation || next != Neighbour.Word);
            d.CanOpen = leftFlanking;
            d.CanClose = rightFlanking;
            d.Remaining = d.Length;
            bool joinsPreviousPiece = d.Start <= pieceStart && d.Character == markerBefore;
            if (joinsPreviousPiece)
            {
                FailMarkers(markers, d);
                flankFailed = true;
            }

            for (int m = d.FirstMarker; m < d.FirstMarker + d.MarkerCount; m++)
            {
                // cmark-gfm does not pair a strike that could open and close, with punctuation on both sides, next to the markers of other emphasis.
                bool ambiguousStrike = d.Character == (byte)'~' && previous == Neighbour.Punctuation && next == Neighbour.Punctuation;
                if (ambiguousStrike || (markers[m].Closing ? !d.CanClose : !d.CanOpen))
                {
                    markers[m].Failed = true;
                    flankFailed = true;
                }
            }
        }

        if (flankFailed)
        {
            return false;
        }

        // The renderers disagree on which lengths the rule of three uses: markdown-it and the specification use the lengths of the runs as they were scanned,
        // cmark-gfm the lengths that are left. The markers must pair as written under both.
        bool ok = true;
        foreach (bool remaining in stackalloc bool[] { false, true })
        {
            ok &= PairsAsWritten(markers, delimiters, remaining);
        }

        return ok;
    }

    // Pairs the runs and compares the result with the markers. A run with characters left over fails its own markers. When every character pairs but a run
    // makes other elements than it was written for (the rule of three can hand a marker to another partner), the runs that differ fail their own markers. The runs that
    // pair as written keep their emphasis.
    private static bool PairsAsWritten(Span<EmphasisMarker> markers, Span<Delimiter> delimiters, bool oddMatchUsesRemaining)
    {
        for (int i = 0; i < delimiters.Length; i++)
        {
            ref Delimiter d = ref delimiters[i];
            d.Remaining = d.Length;
            d.Previous = i - 1;
            d.Next = i + 1;
            d.OpenedStrong = 0;
            d.OpenedSingle = 0;
            d.ClosedStrong = 0;
            d.ClosedSingle = 0;
        }

        Pair(delimiters, oddMatchUsesRemaining);
        bool ok = true;
        foreach (ref readonly Delimiter d in delimiters)
        {
            if (d.Remaining != 0)
            {
                ok = false;
                FailMarkers(markers, d);
            }
        }

        if (!ok)
        {
            return false;
        }

        foreach (ref readonly Delimiter d in delimiters)
        {
            if (!PairedAsWritten(markers, d))
            {
                ok = false;
                FailMarkers(markers, d);
            }
        }

        return ok;
    }

    private static void FailMarkers(Span<EmphasisMarker> markers, in Delimiter d)
    {
        for (int m = d.FirstMarker; m < d.FirstMarker + d.MarkerCount; m++)
        {
            markers[m].Failed = true;
        }
    }

    private static bool PairedAsWritten(ReadOnlySpan<EmphasisMarker> markers, in Delimiter d)
    {
        int openedStrong = 0;
        int openedSingle = 0;
        int closedStrong = 0;
        int closedSingle = 0;
        for (int m = d.FirstMarker; m < d.FirstMarker + d.MarkerCount; m++)
        {
            ref readonly EmphasisMarker marker = ref markers[m];
            if (marker.Closing)
            {
                _ = marker.Width == 2 ? closedStrong++ : closedSingle++;
            }
            else
            {
                _ = marker.Width == 2 ? openedStrong++ : openedSingle++;
            }
        }

        return openedStrong == d.OpenedStrong && openedSingle == d.OpenedSingle && closedStrong == d.ClosedStrong && closedSingle == d.ClosedSingle;
    }

    // The delimiter algorithm of CommonMark ("process emphasis"), for runs of * and, with the same rules for equal lengths, ~~. Like the specification, it keeps
    // the delimiters on a linked stack and, for each kind of closer, the lowest stack position that is still worth searching (openers_bottom), so the time is
    // linear in the number of runs.
    private static void Pair(Span<Delimiter> delimiters, bool oddMatchUsesRemaining)
    {
        // The bottom for each character, whether the closer can open, and the length of the closer modulo 3 (for ~: whether it has two left).
        Span<int> bottoms = stackalloc int[12];
        bottoms.Fill(-1);
        for (int closer = 0; closer < delimiters.Length; closer++)
        {
            ref Delimiter c = ref delimiters[closer];
            if (!c.CanClose)
            {
                continue;
            }

            while (c.Remaining > 0)
            {
                int kind = c.Character == (byte)'~' ? (c.Remaining == 2 ? 0 : 1) : (oddMatchUsesRemaining ? c.Remaining : c.Length) % 3;
                ref int bottom = ref bottoms[(((c.Character == (byte)'~' ? 1 : 0) * 2) + (c.CanOpen ? 1 : 0)) * 3 + kind];
                int opener = FindOpener(delimiters, closer, bottom, oddMatchUsesRemaining);
                if (opener < 0)
                {
                    bottom = c.Previous;
                    break;
                }

                ref Delimiter o = ref delimiters[opener];
                int use = c.Character == (byte)'~' ? 2 : (c.Remaining >= 2 && o.Remaining >= 2 ? 2 : 1);
                if (use == 2)
                {
                    o.OpenedStrong++;
                    c.ClosedStrong++;
                }
                else
                {
                    o.OpenedSingle++;
                    c.ClosedSingle++;
                }

                o.Remaining -= use;
                c.Remaining -= use;

                // The delimiters between the two cannot pair any more.
                o.Next = closer;
                c.Previous = opener;
                if (o.Remaining == 0)
                {
                    Unlink(delimiters, opener);
                }
            }

            if (c.Remaining == 0 || !c.CanOpen)
            {
                Unlink(delimiters, closer);
            }
        }
    }

    private static void Unlink(Span<Delimiter> delimiters, int index)
    {
        int previous = delimiters[index].Previous;
        int next = delimiters[index].Next;
        if (previous >= 0)
        {
            delimiters[previous].Next = next;
        }

        if (next < delimiters.Length)
        {
            delimiters[next].Previous = previous;
        }
    }

    private static int FindOpener(ReadOnlySpan<Delimiter> delimiters, int closer, int bottom, bool oddMatchUsesRemaining)
    {
        ref readonly Delimiter c = ref delimiters[closer];
        for (int opener = c.Previous; opener > bottom; opener = delimiters[opener].Previous)
        {
            ref readonly Delimiter o = ref delimiters[opener];
            if (o.Character != c.Character || !o.CanOpen || o.Remaining == 0)
            {
                continue;
            }

            if (c.Character == (byte)'~')
            {
                if (o.Remaining == 2 && c.Remaining == 2)
                {
                    return opener;
                }

                continue;
            }

            // The rule of three: a run that can both open and close does not pair when the lengths of the two runs add up to a multiple of three,
            // unless both are multiples of three.
            int openerLength = oddMatchUsesRemaining ? o.Remaining : o.Length;
            int closerLength = oddMatchUsesRemaining ? c.Remaining : c.Length;
            bool oddMatch = (o.CanClose || c.CanOpen) && (openerLength + closerLength) % 3 == 0 && !(openerLength % 3 == 0 && closerLength % 3 == 0);
            if (!oddMatch)
            {
                return opener;
            }
        }

        return -1;
    }

    private static Neighbour ClassifyLast(ReadOnlySpan<byte> text, PunctuationReading reading)
    {
        Rune.DecodeLastFromUtf8(text, out Rune rune, out _);

        // cmark-gfm reads a backslash-escaped '~' before a marker as punctuation, an unescaped one as an ordinary character.
        if (rune.Value == '~' && IsEscaped(text))
        {
            return Neighbour.Punctuation;
        }

        return Classify(rune, reading);
    }

    // Whether the last byte of the text is preceded by an odd number of backslashes.
    private static bool IsEscaped(ReadOnlySpan<byte> text)
    {
        int backslashes = 0;
        for (int i = text.Length - 2; i >= 0 && text[i] == (byte)'\\'; i--)
        {
            backslashes++;
        }

        return backslashes % 2 == 1;
    }

    private static Neighbour ClassifyFirst(ReadOnlySpan<byte> text, PunctuationReading reading)
    {
        Rune.DecodeFromUtf8(text, out Rune rune, out _);
        return Classify(rune, reading);
    }
}

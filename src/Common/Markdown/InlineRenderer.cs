using System.Buffers;
using System.Buffers.Text;
using System.Runtime.InteropServices;
using System.Text;
using Sight.Common.Text;
using static Sight.Common.Text.Utf8WhiteSpace;

namespace Sight.Common.Markdown;

/// <summary>
/// Turns the items of a paragraph piece into Markdown: it merges runs, moves edge white space
/// outside the emphasis markers, writes the markers, links, check boxes and anchors, and escapes the text.
/// </summary>
/// <remarks>
/// <para>
/// This is a port of <c>normalize</c> and <c>render_text_run</c> in <c>src/render/markdown/inline.rs</c>
/// of anydoc (https://github.com/firecrawl/anydoc, MIT). The merge pass reads the items without
/// changing them. A run of the document that has the same style as its neighbour merges with it,
/// a run of only white space loses its style, and two runs of one style that only white space
/// separates join (<c>**a** **b**</c> becomes <c>**a b**</c>, MD-INL-03). A link boundary or a check box
/// ends a run, so emphasis never spans a link (MD-INL-05).
/// </para>
/// <para>
/// The renderer defers two things until it knows that more content follows on the line: a hard
/// break and a space that a heading break or a piece boundary leaves. A break at the start or the
/// end of a paragraph, or one that follows another break, therefore writes nothing (MD-BLK-08).
/// The <see cref="State"/> value carries these deferrals from one piece of a paragraph to the next.
/// </para>
/// <para>
/// A piece that ends inside link text closes the link with <c>](destination)</c>. The buffer
/// remembers the destination, and the next piece opens the same link again (MD-LNK-01, MD-LIM-02).
/// A link whose text is empty or only white space writes the destination as its text, unless it is an
/// internal link or comes from a field, which write nothing (MD-LNK-03, MD-LNK-07).
/// </para>
/// <para>
/// A note reference writes <c>[^n]</c>. A reference inside link text goes after the <c>](destination)</c> that closes the link, or the piece of the
/// link, because renderers disagree on a reference inside link text (MD-NOTE-01). The first character of text after a reference is escaped when it
/// could turn the reference into a link or the line into a definition (MD-ESC-07).
/// </para>
/// </remarks>
internal sealed class InlineRenderer : IDisposable
{
    private const EmphasisStyle EmphasisMask = EmphasisStyle.Bold | EmphasisStyle.Italic | EmphasisStyle.Strike;

    private Run[] _runs = ArrayPool<Run>.Shared.Rent(256);
    private byte[] _urlText = ArrayPool<byte>.Shared.Rent(256);

    // The index of the run that opened the link text being rendered, or -1 outside link text.
    private int _openRun = -1;

    // Whether the piece that is rendered has all its text in bold.
    private bool _forceBold;

    // The emphasis markers that are open, outermost first. Adjacent styled runs that share their outer markers keep them open
    // instead of closing and opening them again (MD-INL-03).
    private readonly EmphasisStyle[] _stack = new EmphasisStyle[3];
    private int _stackCount;

    private static readonly EmphasisStyle[] s_openingOrder = [EmphasisStyle.Strike, EmphasisStyle.Bold, EmphasisStyle.Italic];

    // The length of the unit when the piece began: the bytes before it are the reserved headroom, not text.
    private int _pieceStart;
    private bool _afterDigit;

    // Whether the piece that is rendered ends the paragraph. Text at the end of an earlier piece is followed by
    // text that this piece cannot see.
    private bool _isLastPiece = true;

    // The length of the unit right after the note reference that was written last, or -1 when none is waiting. Text that starts there follows the reference directly.
    private int _refEnd = -1;

    // Whether the reference at _refEnd was the first thing on its output line.
    private bool _refLeading;

    // The length of the unit right after the emphasis marker that was written last, or -1, and the character of that marker. Text that starts there
    // follows the marker directly, so a literal of the same character would join it into one delimiter run (MD-ESC-03).
    private int _markerEnd = -1;
    private byte _markerChar;

    // An anchor was written at the start of the output line, and no text has followed it yet.
    private bool _anchorStartsLine;

    // The emphasis markers that the pass wrote, and the index of the run that is rendered, which owns the markers it writes (MD-INL-10).
    private EmphasisMarker[] _markers = ArrayPool<EmphasisMarker>.Shared.Rent(64);
    private int _markerCount;
    private int _owner;

    /// <summary>What the renderer remembers between the pieces of one paragraph.</summary>
    [StructLayout(LayoutKind.Auto)]
    internal struct State
    {
        /// <summary>The current output line has content.</summary>
        public bool LineHasContent;

        /// <summary>A hard break waits for the next content on the paragraph.</summary>
        public bool PendingBreak;

        /// <summary>One space waits for the next content on the line.</summary>
        public bool PendingSpace;

        /// <summary>All text is bold, because the paragraph is a heading in a table cell (MD-TBL-05).</summary>
        public bool ForceBold;

        /// <summary>A hard break is written as <c>&lt;br&gt;</c>, because the text is a table cell (MD-BLK-08, MD-TBL-06).</summary>
        public bool BreakAsHtml;

        /// <summary>The number of spaces that start each line after a hard break, so that the line stays in its list item (MD-LST-05).</summary>
        public int ContinuationIndent;

        /// <summary>Each line after a hard break starts with <c>&gt; </c>, because the paragraph is in a block quote (MD-BLK-11).</summary>
        public bool QuoteLines;

        /// <summary>The piece ended directly after a note reference, so the next piece starts right after it (MD-ESC-07).</summary>
        public bool AfterReference;

        /// <summary>The reference was also the first thing on its output line.</summary>
        public bool AfterLeadingReference;

        /// <summary>The piece ended directly after an emphasis marker of this character (<c>*</c> or <c>~</c>) or after an equation (<c>$</c>), or 0.</summary>
        public byte AfterMarker;

        /// <summary>The last byte written before this piece is an ASCII digit. An equation that starts the piece then gets a separating space (MD-MTH-01).</summary>
        public bool AfterDigit;

        /// <summary>
        /// In a table cell: the openers that the earlier text of the cell left unescaped. The table writer keeps the value from one block of the
        /// cell to the next, because the blocks of a cell are one inline container (MD-ESC-03).
        /// </summary>
        public Delims CellCarry;

        /// <summary>
        /// In a table cell: the byte that precedes the paragraph in the cell text, a space (the start of the cell or a list marker) or the <c>&gt;</c> of the <c>&lt;br&gt;</c> before it, or 0 when it is not known.
        /// </summary>
        public byte CellBefore;
    }

    /// <summary>Appends the Markdown of the first <paramref name="itemCount"/> items of <paramref name="buffer"/> to <paramref name="unit"/>.</summary>
    /// <param name="buffer">The paragraph buffer. The method does not change it.</param>
    /// <param name="itemCount">The number of items to render.</param>
    /// <param name="isLastPiece">Whether the piece ends the paragraph. The last piece also writes the anchors that sit after its last item.</param>
    /// <param name="context">Where the text is rendered.</param>
    /// <param name="state">The deferrals of the paragraph so far. The method updates them.</param>
    /// <param name="unit">The unit buffer to append to.</param>
    public void Render(InlineBuffer buffer, int itemCount, bool isLastPiece, InlineContext context, ref State state, UnitBuffer unit)
    {
        _forceBold = state.ForceBold;
        _isLastPiece = isLastPiece;
        int count = Normalize(buffer, itemCount);
        State initial = state;
        int start = unit.Length;
        Neighbour before = initial.LineHasContent
            ? (initial.AfterReference ? Neighbour.Punctuation : Neighbour.Word)
            : (context == InlineContext.Cell && initial.CellBefore == (byte)'>' ? Neighbour.Punctuation : Neighbour.Space);
        Neighbour after = isLastPiece ? Neighbour.Space : Neighbour.Word;

        // The markers are tested on the bytes that were written. A marker that cannot flank makes its run take the next repair, and the piece is written
        // again (MD-INL-10). Every repair removes emphasis or moves punctuation out, so the loop ends; the last resort is a piece without emphasis.
        for (int attempt = 0; ; attempt++)
        {
            RenderPass(buffer, itemCount, count, isLastPiece, context, ref state, unit);
            bool vanished = DropEmphasisThatVanished(count);
            bool markersWork = _markerCount == 0 || EmphasisCheck.Check(unit.Written, start, before, after, _markers.AsSpan(0, _markerCount), initial.AfterMarker);
            if (!vanished && markersWork)
            {
                return;
            }

            if (!markersWork && (attempt >= MaxRepairPasses || !RepairFailedRuns(buffer.Text, count)))
            {
                DropAllEmphasis(count);
            }

            count = MergeAdjacentRuns(count);
            AssignAhead(buffer, count);
            unit.Shrink(unit.Length - start);
            state = initial;
        }
    }

    // Gives each run that owns a marker which failed its next repair (MD-INL-10): first its edge punctuation moves out of the markers, then a struck run keeps only
    // its strike, then the run loses all emphasis. Returns false when no run had a repair left.
    private bool RepairFailedRuns(ReadOnlySpan<byte> text, int count)
    {
        for (int i = 0; i < _markerCount; i++)
        {
            if (_markers[i].Failed)
            {
                _runs[_markers[i].Owner].Failed = true;
            }
        }

        bool repaired = false;
        for (int i = 0; i < count; i++)
        {
            ref Run run = ref _runs[i];
            if (!run.Failed)
            {
                continue;
            }

            run.Failed = false;
            repaired |= NextRepair(ref run, text);
        }

        return repaired;
    }

    private static bool NextRepair(ref Run run, ReadOnlySpan<byte> text)
    {
        while (run.Repair < 3)
        {
            run.Repair++;
            switch (run.Repair)
            {
                case 1 when !run.ForcePeel && HasEdgePunctuation(text.Slice(run.Start, run.Length)):
                    run.ForcePeel = true;
                    return true;
                case 2 when (run.Style & EmphasisStyle.Strike) != EmphasisStyle.None && run.Style != EmphasisStyle.Strike:
                    run.Style = EmphasisStyle.Strike;
                    return true;
                case 3:
                    run.Style = EmphasisStyle.None;
                    return true;
                default:
                    break;
            }
        }

        return false;
    }

    private static bool HasEdgePunctuation(ReadOnlySpan<byte> text)
    {
        ReadOnlySpan<byte> core = TrimWhiteSpace(text);
        if (core.IsEmpty)
        {
            return false;
        }

        Rune.DecodeFromUtf8(core, out Rune first, out _);
        return IsPunctuation(first) || EndsWithPunctuation(core, out _);
    }

    // A run whose text all left the markers (it was only punctuation) writes no emphasis: it is plain text, and the runs next to it must be escaped as text next to text. Returns true when there is such a run.
    private bool DropEmphasisThatVanished(int count)
    {
        bool vanished = false;
        for (int i = 0; i < count; i++)
        {
            if (_runs[i].Vanished)
            {
                _runs[i].Vanished = false;
                _runs[i].Style = EmphasisStyle.None;
                vanished = true;
            }
        }

        return vanished;
    }

    // Runs that a repair left with the same style are one run, as in Normalize: the escaping of text next to text must see it as text (MD-INL-03).
    private int MergeAdjacentRuns(int count)
    {
        int kept = 0;
        for (int i = 0; i < count; i++)
        {
            if (kept > 0
                && _runs[i].Kind == InlineKind.Text
                && _runs[kept - 1].Kind == InlineKind.Text
                && _runs[i].Style == _runs[kept - 1].Style
                && _runs[kept - 1].Start + _runs[kept - 1].Length == _runs[i].Start)
            {
                ref Run previous = ref _runs[kept - 1];
                previous.Length += _runs[i].Length;
                previous.EndItem = _runs[i].EndItem;
                previous.WhiteSpaceOnly &= _runs[i].WhiteSpaceOnly;
                previous.Repair = Math.Max(previous.Repair, _runs[i].Repair);
                previous.ForcePeel |= _runs[i].ForcePeel;
                continue;
            }

            _runs[kept++] = _runs[i];
        }

        return kept;
    }

    private void DropAllEmphasis(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _runs[i].Style = EmphasisStyle.None;
            _runs[i].Repair = 3;
        }
    }

    // The most times that a piece is written again for the repair of its emphasis, before every run in it loses its emphasis.
    private const int MaxRepairPasses = 32;

    private void RenderPass(InlineBuffer buffer, int itemCount, int count, bool isLastPiece, InlineContext context, ref State state, UnitBuffer unit)
    {
        _pieceStart = unit.Length;
        _markerCount = 0;
        _stackCount = 0;
        _refEnd = state.AfterReference ? unit.Length : -1;
        _refLeading = state.AfterLeadingReference;
        _markerEnd = state.AfterMarker != 0 ? unit.Length : -1;
        _markerChar = state.AfterMarker;
        _afterDigit = state.AfterDigit;
        _anchorStartsLine = false;
        var anchors = new AnchorCursor(buffer.Anchors, buffer.Aux) { InTableCell = context == InlineContext.Cell };
        if (context == InlineContext.Block)
        {
            anchors.UseOwnLineMarkers(unit.Length, !state.LineHasContent, state.ContinuationIndent, state.QuoteLines);
        }

        _openRun = -1;
        for (int i = 0; i < count; i++)
        {
            // An anchor that starts the line is a non-space character, so the text after it does not start the line (MD-ESC-04).
            if (anchors.WriteBeforeItem(_runs[i].FirstItem, unit) && !state.LineHasContent && !state.PendingBreak)
            {
                _anchorStartsLine = true;
            }

            _owner = i;
            i = RenderRun(i, count, buffer, context, ref state, unit, ref anchors);
        }

        if (_openRun >= 0)
        {
            WriteLinkTail(buffer, _openRun, count, unit);
        }

        CloseStack(0, unit);
        if (isLastPiece)
        {
            anchors.WriteAll(unit);
        }
        else
        {
            anchors.WriteBeforeItem(itemCount - 1, unit);
        }

        state.AfterReference = _refEnd >= 0 && unit.Length == _refEnd;
        state.AfterLeadingReference = state.AfterReference && _refLeading;
        state.AfterMarker = _markerEnd >= 0 && unit.Length == _markerEnd ? _markerChar : (byte)0;
        state.AfterDigit = unit.Length > _pieceStart ? char.IsAsciiDigit((char)unit.Written[^1]) : _afterDigit;
    }

    // Renders the run at index. Returns the index of the last run that it consumed, which is later than index when a link without text is skipped.
    private int RenderRun(int index, int count, InlineBuffer buffer, InlineContext context, ref State state, UnitBuffer unit, ref AnchorCursor anchors)
    {
        Run run = _runs[index];
        switch (run.Kind)
        {
            case InlineKind.HardBreak:
                if (state.LineHasContent)
                {
                    if (context == InlineContext.Heading)
                    {
                        state.PendingSpace = true;
                    }
                    else
                    {
                        state.PendingBreak = true;
                    }
                }

                return index;
            case InlineKind.Checkbox:
                WriteCheckbox(index, count, buffer.Text, ref state, unit);
                return index;
            case InlineKind.Image:
                WriteImage(run, buffer, context, ref state, unit);
                return index;
            case InlineKind.Math:
                WriteMath(run, buffer, context, ref state, unit);
                return index;
            case InlineKind.Tag:
                WriteTag(run, ref state, unit);
                return index;
            case InlineKind.NoteRef:
                WriteReference(in run, index, count, ref state, unit, ref anchors);

                return index;
            case InlineKind.LinkStart:
                if (_openRun >= 0)
                {
                    return index;
                }

                if (TryWriteLinkStart(buffer, index, count, context, ref state, unit, out int skipTo))
                {
                    _openRun = index;
                    return index;
                }

                return skipTo;
            case InlineKind.LinkEnd:
                if (_openRun >= 0)
                {
                    WriteLinkTail(buffer, _openRun, index, unit);
                    _openRun = -1;
                }

                return index;
            default:
                RenderTextRun(index, count, buffer.Text, context, ref state, unit, ref anchors);
                return index;
        }
    }

    private void RenderTextRun(int index, int count, ReadOnlySpan<byte> text, InlineContext context, ref State state, UnitBuffer unit, ref AnchorCursor anchors)
    {
        Run run = _runs[index];
        InlineKind next = index + 1 < count ? _runs[index + 1].Kind : InlineKind.Text;
        bool hasNext = index + 1 < count;
        bool nextIsStyled = hasNext && (next == InlineKind.LinkStart || (next == InlineKind.NoteRef && (_runs[index + 1].Flags & InlineFlags.Comment) == InlineFlags.None) || IsObject(next) || (next == InlineKind.Text && _runs[index + 1].Style != EmphasisStyle.None));
        bool nextIsBreak = hasNext && next == InlineKind.HardBreak && context != InlineContext.Heading;
        bool nextIsMarkup = hasNext && (next == InlineKind.Checkbox || IsObject(next) || (_openRun >= 0 && next == InlineKind.LinkEnd));
        anchors.SetRunEnd(run.EndItem);

        // The next piece starts right after this run. Its first item may be a link or text, so the end of this run
        // must not rely on what follows it: a delimiter at the end can still pair, and '<' or '&' can still start syntax.
        bool continuesInNextPiece = !hasNext && !_isLastPiece;

        // An anchor that the renderer writes next is a non-space character (MD-LNK-04).
        bool nextIsAnchor = anchors.FollowsRun(run.EndItem, hasNext ? _runs[index + 1].FirstItem : int.MaxValue);
        bool breakWrites = nextIsBreak && BreakIsFollowedByContent(index + 1, count);
        var trailing = new Trailing(nextIsStyled || continuesInNextPiece, breakWrites || nextIsMarkup || nextIsAnchor || continuesInNextPiece, continuesInNextPiece || (nextIsStyled && next == InlineKind.Text))
        {
            EndsLine = EndsOutputLine(index, count, context) && !nextIsAnchor,
            Ahead = run.Ahead,
        };

        // What follows the end of the run decides whether a closing marker can close (MD-INL-10).
        bool nextIsStyledText = hasNext && next == InlineKind.Text && _runs[index + 1].Style != EmphasisStyle.None;
        bool nextTextStartsWithWhiteSpace = false;
        bool nextTextStartsWithBoundary = true;
        if (hasNext && next == InlineKind.Text)
        {
            Rune.DecodeFromUtf8(text[_runs[index + 1].Start..], out Rune first, out _);
            nextTextStartsWithWhiteSpace = Rune.IsWhiteSpace(first);
            nextTextStartsWithBoundary = IsBoundary(first);
        }

        trailing = trailing with
        {
            Joins = nextIsStyledText && !nextTextStartsWithWhiteSpace,
            NextStyle = nextIsStyledText ? _runs[index + 1].Style : EmphasisStyle.None,
            NextTextStartsWithBoundary = nextTextStartsWithBoundary,
            EndsWithBoundary = !hasNext ? _isLastPiece : next != InlineKind.Text || nextTextStartsWithBoundary,
            // An anchor between the two runs is written first, and it is not white space.
            NextStartsWithSpace = !nextIsAnchor && ((nextIsStyledText && nextTextStartsWithWhiteSpace) || (hasNext && next == InlineKind.LinkStart && _runs[index + 1].BeforeLength > 0)),
        };
        RenderText(text, run, context, trailing, _openRun >= 0, ref state, unit, ref anchors);
    }

    // Whether the text of the run at index is the last thing on its output line: the paragraph ends, or a hard break follows, with only white space in between.
    private bool EndsOutputLine(int index, int count, InlineContext context)
    {
        int following = index + 1;
        while (following < count && _runs[following].Kind == InlineKind.Text && _runs[following].WhiteSpaceOnly)
        {
            following++;
        }

        return following < count ? _runs[following].Kind == InlineKind.HardBreak && context != InlineContext.Heading : _isLastPiece;
    }

    // A hard break is written only when content follows it (MD-BLK-08): text, a check box, an image or a note reference. White space and further breaks are not content.
    private bool BreakIsFollowedByContent(int breakIndex, int count)
    {
        for (int i = breakIndex + 1; i < count; i++)
        {
            Run run = _runs[i];
            if ((run.Kind == InlineKind.Text && !run.WhiteSpaceOnly) || run.Kind is InlineKind.Checkbox or InlineKind.NoteRef || IsObject(run.Kind))
            {
                return true;
            }
        }

        return !_isLastPiece;
    }

    public void Dispose()
    {
        PooledArray.Release(ref _runs);
        PooledArray.Release(ref _urlText);
        PooledArray.Release(ref _markers);
    }

    private void RenderText(
        ReadOnlySpan<byte> buffer,
        in Run run,
        InlineContext context,
        Trailing trailing,
        bool inLabel,
        ref State state,
        UnitBuffer unit,
        ref AnchorCursor anchors)
    {
        ReadOnlySpan<byte> text = buffer.Slice(run.Start, run.Length);
        int offset = run.Start;

        // Leading white space of an output line is dropped (MD-BLK-07).
        if (!state.LineHasContent || state.PendingBreak || state.PendingSpace)
        {
            ReadOnlySpan<byte> trimmed = TrimStartWhiteSpace(text);
            offset += text.Length - trimmed.Length;
            text = trimmed;
        }

        if (text.IsEmpty)
        {
            return;
        }

        // The openers of a table cell carry from one block to the next. Link text is closed before the next block, so it neither reads nor adds to them.
        Delims scratch = Delims.None;
        ref Delims carry = ref (inLabel || context != InlineContext.Cell ? ref scratch : ref state.CellCarry);
        bool anchorStartsLine = _anchorStartsLine;
        _anchorStartsLine = false;
        bool afterBreak = state.PendingBreak && context == InlineContext.Block;
        byte before = context != InlineContext.Cell ? (byte)0 : state.PendingBreak ? (byte)'>' : !state.LineHasContent ? state.CellBefore : (byte)0;
        WriteDeferred(ref state, unit);
        if (run.Style == EmphasisStyle.None)
        {
            if (unit.Length == _markerEnd && _markerChar == (byte)'$' && char.IsAsciiDigit((char)text[0]))
            {
                // A digit after the closing '$' of a math span keeps the parser from reading the span, so a space separates them.
                unit.WriteByte((byte)' ');
            }

            bool hasContent = !IsAllWhiteSpace(text);
            bool afterReference = unit.Length == _refEnd;
            var options = new EscapeOptions(
                AtLineStart: !state.LineHasContent && !(anchorStartsLine && !afterBreak),
                Styled: false,
                TrailingActive: trailing.Active,
                TrailingNonSpace: trailing.NonSpace,
                InLabel: inLabel,
                TextContinues: trailing.TextContinues,
                AfterReference: afterReference,
                AfterLeadingReference: afterReference && _refLeading,
                Ahead: run.Ahead,
                AfterMarker: unit.Length == _markerEnd ? _markerChar : (byte)0,
                EndsLine: trailing.EndsLine,
                AfterBreak: afterBreak,
                Before: before,
                TrailingSpace: trailing.NextStartsWithSpace);
            MarkdownEscaper.Escape(text, context, options, unit, ref anchors, offset, ref carry);
            state.LineHasContent |= hasContent;
            return;
        }

        RenderStyledRun(text, offset, run.Style, run.ForcePeel, context, trailing, inLabel, !state.LineHasContent && !(anchorStartsLine && !afterBreak), unit, ref anchors, ref carry);
        state.LineHasContent = true;
    }

    // Writes a run with emphasis. Edge white space moves outside the markers (MD-INL-04). A marker only works when it can
    // flank: an opening marker needs a non-space after it, and a punctuation character there needs white space or punctuation before the marker.
    // A closing marker needs the same mirrored. When a run cannot flank, its first or last punctuation character moves outside the
    // markers, and a run that only has punctuation loses its emphasis (MD-INL-10). A closing marker follows the text of the run, so the next
    // character is a non-space one for a '$' at the end of the text (MD-ESC-03).
    private void RenderStyledRun(
        ReadOnlySpan<byte> text,
        int offset,
        EmphasisStyle style,
        bool forcePeel,
        InlineContext context,
        Trailing trailing,
        bool inLabel,
        bool atLineStart,
        UnitBuffer unit,
        ref AnchorCursor anchors,
        ref Delims carry)
    {
        int coreStart = IndexOfNonWhiteSpace(text);
        int coreEnd = LastIndexOfNonWhiteSpaceEnd(text);
        unit.Write(text[..coreStart]);
        anchors.WriteInsideUpTo(offset + coreStart, unit);
        ReadOnlySpan<byte> core = text[coreStart..coreEnd];
        int coreOffset = offset + coreStart;
        ReadOnlySpan<byte> tail = text[coreEnd..];
        var options = new EscapeOptions(AtLineStart: false, Styled: true, TrailingActive: false, TrailingNonSpace: true, InLabel: inLabel, Ahead: trailing.Ahead);

        // A character that leaves the markers is escaped alone, so it cannot see its neighbour: '<' and '&' could start syntax with it, and '!' an image.
        var peeledOptions = options with { TrailingActive = true, TrailingNonSpace = true, TextContinues = true };

        // The markers that this run opens go inside the markers that earlier runs left open.
        int carriedIn = _stackCount;
        Span<EmphasisStyle> toOpen = stackalloc EmphasisStyle[3];
        int opened = CollectOpenings(style, toOpen);

        bool prevBoundary = coreStart > 0 || (unit.Length > _pieceStart ? PreviousIsBoundary(unit) : atLineStart);
        int startWidth = opened > 0 && (forcePeel || !prevBoundary) ? PunctuationWidthAtStart(core) : 0;
        ReadOnlySpan<byte> peeledStart = core[..startWidth];
        core = core[startWidth..];
        coreOffset += startWidth;

        opened = core.IsEmpty ? 0 : opened;
        int total = carriedIn + opened;
        int keep = trailing.Joins && tail.IsEmpty ? CountKept(trailing.NextStyle, total, carriedIn, toOpen) : 0;
        ReadOnlySpan<byte> peeledEnd = default;
        int peeledEndOffset = 0;
        if (total > keep && tail.IsEmpty && (forcePeel || !EndFlanks(trailing, keep, total, carriedIn, toOpen)) && !core.IsEmpty && EndsWithPunctuation(core, out int endWidth))
        {
            int keptLength = LastIndexOfNonWhiteSpaceEnd(core[..^endWidth]);
            peeledEnd = core[keptLength..];
            peeledEndOffset = coreOffset + keptLength;
            core = core[..keptLength];
        }

        bool lineStart = atLineStart && coreStart == 0;
        if (!peeledStart.IsEmpty)
        {
            EscapeOptions startOptions = PeeledOptions(peeledOptions, lineStart, trailing.EndsLine && core.IsEmpty && peeledEnd.IsEmpty, unit);
            if (core.IsEmpty && peeledEnd.IsEmpty)
            {
                // Nothing else is written for the run: what follows is its white space, or the next run.
                startOptions = startOptions with
                {
                    TrailingActive = tail.IsEmpty && trailing.Active,
                    TrailingNonSpace = tail.IsEmpty && trailing.NonSpace,
                    TrailingSpace = !tail.IsEmpty || trailing.NextStartsWithSpace,
                };
            }

            MarkdownEscaper.Escape(peeledStart, context, startOptions, unit, ref anchors, coreOffset - peeledStart.Length, ref carry);
        }

        _runs[_owner].Vanished = core.IsEmpty;
        WriteMarkedText(core, coreOffset, toOpen[..opened], keep, context, options, unit, ref anchors, ref carry);

        EscapeOptions endOptions = PeeledOptions(peeledOptions, lineStart && peeledStart.IsEmpty && core.IsEmpty, trailing.EndsLine, unit);
        WriteEndOfStyledRun(peeledEnd, peeledEndOffset, tail, context, endOptions, unit, ref anchors, ref carry);
    }

    // Writes the text of a run between its markers. A run with nothing left to emphasize loses its own markers, and keeps only the markers that the next run shares.
    private void WriteMarkedText(
        ReadOnlySpan<byte> core,
        int coreOffset,
        scoped ReadOnlySpan<EmphasisStyle> toOpen,
        int keep,
        InlineContext context,
        in EscapeOptions options,
        UnitBuffer unit,
        ref AnchorCursor anchors,
        ref Delims carry)
    {
        if (core.IsEmpty)
        {
            CloseStack(keep, unit);
            return;
        }

        // An anchor at an edge of the text goes outside the markers: `**bold<a id="x"></a>**word` cannot close (MD-INL-10).
        anchors.WriteInsideUpTo(coreOffset, unit);
        OpenMarkers(toOpen, unit);
        anchors.HoldFrom = coreOffset + core.Length;
        MarkdownEscaper.Escape(core, context, options, unit, ref anchors, coreOffset, ref carry);
        anchors.HoldFrom = -1;
        CloseStack(keep, unit);
        anchors.WriteInsideUpTo(coreOffset + core.Length, unit);
    }

    // The options of a character that leaves the emphasis markers: it may now start the line, end it, or follow a note reference directly (MD-ESC-04, MD-ESC-07).
    private EscapeOptions PeeledOptions(in EscapeOptions peeled, bool lineStart, bool endsLine, UnitBuffer unit)
    {
        bool afterReference = unit.Length == _refEnd;
        return peeled with { AtLineStart = lineStart, EndsLine = endsLine, AfterReference = afterReference, AfterLeadingReference = afterReference && _refLeading, AfterNumber = OnlyDigitsOnLine(unit) };
    }

    // Whether the bytes of the current output line are digits and nothing else: a number that a "." or ")" would turn into a list marker.
    private bool OnlyDigitsOnLine(UnitBuffer unit)
    {
        ReadOnlySpan<byte> line = unit.Written[_pieceStart..];
        int lineEnd = line.LastIndexOf((byte)'\n');
        if (lineEnd >= 0)
        {
            line = line[(lineEnd + 1)..];
        }

        return !line.IsEmpty && line.Length <= 9 && line.IndexOfAnyExceptInRange((byte)'0', (byte)'9') < 0;
    }

    private static void WriteEndOfStyledRun(
        ReadOnlySpan<byte> peeledEnd,
        int peeledEndOffset,
        ReadOnlySpan<byte> tail,
        InlineContext context,
        EscapeOptions peeledOptions,
        UnitBuffer unit,
        ref AnchorCursor anchors,
        ref Delims carry)
    {
        if (!peeledEnd.IsEmpty)
        {
            MarkdownEscaper.Escape(peeledEnd, context, peeledOptions, unit, ref anchors, peeledEndOffset, ref carry);
        }

        unit.Write(tail);
    }

    // Puts the markers of style that are not open yet in toOpen, in the order that they open. Returns their number.
    private int CollectOpenings(EmphasisStyle style, Span<EmphasisStyle> toOpen)
    {
        int opened = 0;
        foreach (EmphasisStyle toggle in s_openingOrder)
        {
            if ((style & toggle) != EmphasisStyle.None && !IsOpen(toggle))
            {
                toOpen[opened++] = toggle;
            }
        }

        return opened;
    }

    // The number of outer markers that the next style shares. They stay open across the join of the two runs.
    private int CountKept(EmphasisStyle nextStyle, int total, int carriedIn, ReadOnlySpan<EmphasisStyle> toOpen)
    {
        int keep = 0;
        while (keep < total && (nextStyle & StackOrOpened(keep, carriedIn, toOpen)) != EmphasisStyle.None)
        {
            keep++;
        }

        return keep;
    }

    // Whether the closing markers of the run can close: what follows them is white space or punctuation, or the run ends the paragraph.
    private bool EndFlanks(Trailing trailing, int keep, int total, int carriedIn, ReadOnlySpan<EmphasisStyle> toOpen)
    {
        if (keep < total && trailing.Joins)
        {
            // The next run opens markers right after the closing ones, or continues with its text.
            return (trailing.NextStyle & ~KeptMask(keep, carriedIn, toOpen)) != EmphasisStyle.None || trailing.NextTextStartsWithBoundary;
        }

        return trailing.EndsWithBoundary;
    }

    private bool IsOpen(EmphasisStyle toggle)
    {
        for (int i = 0; i < _stackCount; i++)
        {
            if (_stack[i] == toggle)
            {
                return true;
            }
        }

        return false;
    }

    // The toggle at position index of the stack as it is after the run opens its markers.
    private EmphasisStyle StackOrOpened(int index, int carriedIn, ReadOnlySpan<EmphasisStyle> toOpen) => index < carriedIn ? _stack[index] : toOpen[index - carriedIn];

    private EmphasisStyle KeptMask(int keep, int carriedIn, ReadOnlySpan<EmphasisStyle> toOpen)
    {
        EmphasisStyle mask = EmphasisStyle.None;
        for (int i = 0; i < keep; i++)
        {
            mask |= StackOrOpened(i, carriedIn, toOpen);
        }

        return mask;
    }

    private void CloseStack(int keep, UnitBuffer unit)
    {
        while (_stackCount > keep)
        {
            WriteMarker(_stack[--_stackCount], unit, closing: true);
        }
    }

    private void WriteMarker(EmphasisStyle toggle, UnitBuffer unit, bool closing)
    {
        if (_markerCount == _markers.Length)
        {
            PooledArray.Grow(ref _markers, _markers.Length * 2, _markerCount);
        }

        byte character = toggle == EmphasisStyle.Strike ? (byte)'~' : (byte)'*';
        byte width = toggle == EmphasisStyle.Italic ? (byte)1 : (byte)2;
        _markers[_markerCount++] = new EmphasisMarker { Position = unit.Length, Character = character, Width = width, Closing = closing, Owner = _owner };
        // "**"u8[..width] is "*" for italic and "**" for bold.
        unit.Write(toggle == EmphasisStyle.Strike ? "~~"u8 : "**"u8[..width]);
        _markerChar = character;
        _markerEnd = unit.Length;
    }

    // White space and punctuation count alike for the flanking rules of CommonMark: ASCII punctuation, and Unicode punctuation and symbols.
    private static bool IsBoundary(Rune rune) => Rune.IsWhiteSpace(rune) || IsPunctuation(rune);

    private static bool IsPunctuation(Rune rune) => Rune.IsPunctuation(rune) || Rune.IsSymbol(rune);

    // Whether the character before the markers that this run opens is white space or punctuation. Emphasis markers that an earlier run
    // closed directly before are one delimiter run with them, so the flanking rules look at the character before that run (MD-INL-10).
    private bool PreviousIsBoundary(UnitBuffer unit)
    {
        ReadOnlySpan<byte> written = unit.Written[_pieceStart..];
        int end = written.Length;
        while (end > 0 && written[end - 1] is (byte)'*' or (byte)'~')
        {
            end--;
        }

        return EndsWithBoundary(end == 0 ? unit.Written : written[..end]);
    }

    private static bool EndsWithBoundary(ReadOnlySpan<byte> written)
    {
        Rune.DecodeLastFromUtf8(written, out Rune last, out _);
        return IsBoundary(last);
    }

    // The width of the first character and the white space after it when the character is punctuation, otherwise 0.
    // The white space leaves the markers too, because an opening marker cannot be followed by white space.
    private static int PunctuationWidthAtStart(ReadOnlySpan<byte> text)
    {
        if (text.IsEmpty)
        {
            return 0;
        }

        Rune.DecodeFromUtf8(text, out Rune first, out int width);
        return IsPunctuation(first) ? width + IndexOfNonWhiteSpace(text[width..]) : 0;
    }

    private void OpenMarkers(ReadOnlySpan<EmphasisStyle> toOpen, UnitBuffer unit)
    {
        foreach (EmphasisStyle toggle in toOpen)
        {
            _stack[_stackCount++] = toggle;
            WriteMarker(toggle, unit, closing: false);
        }
    }

    private static bool EndsWithPunctuation(ReadOnlySpan<byte> text, out int width)
    {
        Rune.DecodeLastFromUtf8(text, out Rune last, out width);
        return IsPunctuation(last);
    }

    // Writes the opening bracket of link text, or the whole link when its text is empty. Returns
    // false when the link writes no label: skipTo is then the index of the last run that belongs to it.
    private bool TryWriteLinkStart(InlineBuffer buffer, int index, int count, InlineContext context, ref State state, UnitBuffer unit, out int skipTo)
    {
        Run start = _runs[index];
        bool isEmpty = true;
        bool skipsWhiteSpace = false;
        int end = -1;
        for (int j = index + 1; j < count; j++)
        {
            Run next = _runs[j];
            if (next.Kind == InlineKind.LinkEnd)
            {
                end = j;
                break;
            }

            // A note reference is not link text: it goes after the link, so it cannot make the link non-empty.
            if (!(next.Kind is InlineKind.HardBreak or InlineKind.NoteRef || (next.Kind == InlineKind.Text && next.WhiteSpaceOnly)))
            {
                isEmpty = false;
                break;
            }

            skipsWhiteSpace |= next.Kind == InlineKind.Text;
        }

        if (!isEmpty)
        {
            WriteLinkOpening(buffer.Text, start, ref state, unit);
            skipTo = index;
            return true;
        }

        skipTo = end >= 0 ? end : count - 1;
        if (start.Continued || end < 0 || !InlineBuffer.WritesDestinationWhenEmpty(start.Flags))
        {
            // The link goes on in another piece, so the white space that it has here still separates the words around it.
            if ((start.Continued || end < 0) && skipsWhiteSpace && state.LineHasContent)
            {
                state.PendingSpace = true;
            }

            WriteNoteRefs(index + 1, skipTo + 1, ref state, unit);
            return false;
        }

        // A link with no text shows its destination as text (MD-LNK-03).
        ReadOnlySpan<byte> destination = buffer.Aux.Slice(start.AuxStart, start.AuxLength);
        WriteDeferred(ref state, unit);
        unit.WriteByte((byte)'[');
        var noAnchors = new AnchorCursor(default, default);
        MarkdownEscaper.Escape(UrlAsText(destination), context == InlineContext.Cell ? InlineContext.Cell : InlineContext.Block, new EscapeOptions(AtLineStart: false, Styled: false, TrailingActive: true, TrailingNonSpace: false, InLabel: true), unit, ref noAnchors, 0);
        unit.Write("]("u8);
        LinkDestination.WriteExternal(destination, unit);
        unit.WriteByte((byte)')');
        state.LineHasContent = true;
        WriteNoteRefs(index + 1, skipTo + 1, ref state, unit);
        return false;
    }

    // Writes the bracket that opens link text. White space at the start edge of the text goes before the bracket, unless the line or a deferred space already has its white space (MD-LNK-01).
    private static void WriteLinkOpening(ReadOnlySpan<byte> text, in Run start, ref State state, UnitBuffer unit)
    {
        bool edge = !state.LineHasContent || state.PendingBreak || state.PendingSpace;
        WriteDeferred(ref state, unit);
        if (start.BeforeLength > 0 && !edge)
        {
            unit.Write(text.Slice(start.BeforeStart, start.BeforeLength));
        }

        unit.WriteByte((byte)'[');
        state.LineHasContent = true;
    }

    // Closes the link text that the run at startIndex opened. The note references between the start and endIndex (exclusive) follow the link (MD-NOTE-01).
    private void WriteLinkTail(InlineBuffer buffer, int startIndex, int endIndex, UnitBuffer unit)
    {
        Run start = _runs[startIndex];
        ReadOnlySpan<byte> destination = start.Continued ? buffer.ContinuedDestination : buffer.Aux.Slice(start.AuxStart, start.AuxLength);
        unit.Write("]("u8);
        if ((start.Flags & InlineFlags.InternalLink) != InlineFlags.None)
        {
            LinkDestination.WriteInternal(destination, unit);
        }
        else
        {
            LinkDestination.WriteExternal(destination, unit);
        }

        unit.WriteByte((byte)')');
        for (int i = startIndex + 1; i < endIndex; i++)
        {
            if (_runs[i].Kind == InlineKind.NoteRef)
            {
                AppendNoteRef(_runs[i].AuxStart, _runs[i].Flags, unit);
            }
        }

        // The white space at the end edge of the link text follows the link (MD-LNK-01).
        if (start.AfterLength > 0)
        {
            unit.Write(buffer.Text.Slice(start.AfterStart, start.AfterLength));
        }
    }

    private void WriteNoteRef(int number, InlineFlags flags, ref State state, UnitBuffer unit)
    {
        WriteDeferred(ref state, unit);
        _refLeading = !state.LineHasContent;
        AppendNoteRef(number, flags, unit);
        state.LineHasContent = true;
    }

    // A note reference or a comment marker outside link text. Inside link text it follows the link (WriteLinkTail).
    private void WriteReference(in Run run, int index, int count, ref State state, UnitBuffer unit, ref AnchorCursor anchors)
    {
        if (_openRun >= 0)
        {
            return;
        }

        if ((run.Flags & InlineFlags.Comment) != InlineFlags.None)
        {
            WriteCommentMarker(run.AuxStart, index, count, ref state, unit, ref anchors);
        }
        else
        {
            WriteNoteRef(run.AuxStart, run.Flags, ref state, unit);
        }
    }

    // The marker of a comment (MD-NOTE-04). Like a placeholder marker, it is a comment that the escaping rules read as absent, so the state of the
    // line does not change. It goes before a pending space or hard break, next to the text that it follows. A marker that would start a line with
    // text after it goes on a line of its own, because a line that starts with "<!--" is an HTML block.
    private void WriteCommentMarker(int number, int index, int count, ref State state, UnitBuffer unit, ref AnchorCursor anchors)
    {
        Span<byte> marker = stackalloc byte[CommentMarkerBytes];
        int length = FormatCommentMarker(number, marker);
        if (!state.LineHasContent && !state.PendingBreak && !_anchorStartsLine && (!_isLastPiece || ContentFollows(index, count)))
        {
            anchors.WriteLineStartMarker(marker[..length], unit);
        }
        else
        {
            unit.Write(marker[..length]);
        }

        _refEnd = -1;
    }

    // Whether a run after index writes something that is not a comment marker.
    private bool ContentFollows(int index, int count)
    {
        for (int i = index + 1; i < count; i++)
        {
            Run run = _runs[i];
            bool writesNothing = run.Kind is InlineKind.HardBreak or InlineKind.LinkEnd
                || (run.Kind == InlineKind.NoteRef && (run.Flags & InlineFlags.Comment) != InlineFlags.None)
                || (run.Kind == InlineKind.Text && (run.WhiteSpaceOnly || run.Length == 0));
            if (!writesNothing)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The most bytes of a comment marker: <c>&lt;!-- comment 16384 --&gt;</c> with room to spare.</summary>
    internal const int CommentMarkerBytes = 32;

    /// <summary>Writes the marker of a comment, <c>&lt;!-- comment N --&gt;</c>, to <paramref name="destination"/>.</summary>
    /// <returns>The number of bytes written.</returns>
    internal static int FormatCommentMarker(int number, Span<byte> destination)
    {
        "<!-- comment "u8.CopyTo(destination);
        int length = 13;
        Utf8Formatter.TryFormat(number, destination[length..], out int digits);
        length += digits;
        " -->"u8.CopyTo(destination[length..]);
        return length + 4;
    }

    // The references in runs [from, to), for a link that writes no text of its own.
    private void WriteNoteRefs(int from, int to, ref State state, UnitBuffer unit)
    {
        for (int i = from; i < to; i++)
        {
            if (_runs[i].Kind == InlineKind.NoteRef)
            {
                WriteNoteRef(_runs[i].AuxStart, _runs[i].Flags, ref state, unit);
            }
        }
    }

    // A comment marker is an HTML comment, so the text after it needs none of the escapes that follow a note reference (MD-ESC-07).
    private void AppendNoteRef(int number, InlineFlags flags, UnitBuffer unit)
    {
        Span<byte> digits = stackalloc byte[16];
        Utf8Formatter.TryFormat(number, digits, out int written);
        if ((flags & InlineFlags.Comment) != InlineFlags.None)
        {
            Span<byte> marker = stackalloc byte[CommentMarkerBytes];
            unit.Write(marker[..FormatCommentMarker(number, marker)]);
            _refEnd = -1;
            return;
        }

        unit.Write("[^"u8);
        unit.Write(digits[..written]);
        unit.WriteByte((byte)']');
        _refEnd = unit.Length;
    }

    // An image with an external source: ![alt](target). The alt text is escaped as link text (MD-ESC-05), the target as a destination (MD-LNK-02).
    private static void WriteImage(in Run run, InlineBuffer buffer, InlineContext context, ref State state, UnitBuffer unit)
    {
        WriteDeferred(ref state, unit);
        unit.Write("!["u8);
        if (run.AuxLength > 0)
        {
            var noAnchors = new AnchorCursor(default, default);
            ReadOnlySpan<byte> alt = buffer.Aux.Slice(run.AuxStart, run.AuxLength);
            var options = new EscapeOptions(AtLineStart: false, Styled: false, TrailingActive: true, TrailingNonSpace: false, InLabel: true);
            MarkdownEscaper.Escape(alt, context == InlineContext.Cell ? InlineContext.Cell : InlineContext.Block, options, unit, ref noAnchors, 0);
        }

        unit.Write("]("u8);
        LinkDestination.WriteExternal(buffer.Aux.Slice(run.AuxStart + run.AuxLength, run.TargetLength), unit);
        unit.WriteByte((byte)')');
        state.LineHasContent = true;
    }

    private static bool IsObject(InlineKind kind) => kind is InlineKind.Image or InlineKind.Math or InlineKind.Tag;

    // An HTML tag is written as it is. It counts as markup next to emphasis, so that a marker never touches it.
    private static void WriteTag(in Run run, ref State state, UnitBuffer unit)
    {
        WriteDeferred(ref state, unit);
        unit.Write((HtmlTag)run.AuxStart switch
        {
            HtmlTag.SuperscriptStart => "<sup>"u8,
            HtmlTag.SuperscriptEnd => "</sup>"u8,
            HtmlTag.SubscriptStart => "<sub>"u8,
            _ => "</sub>"u8,
        });
        state.LineHasContent = true;
    }

    // An equation: $latex$, with each bare '$' escaped (MD-MTH-04). The earlier block of a table cell may have left a '$' that opens, and the '$' of a span cannot
    // be escaped, so the cell gets the LaTeX as text (MD-MTH-06).
    private void WriteMath(in Run run, InlineBuffer buffer, InlineContext context, ref State state, UnitBuffer unit)
    {
        WriteDeferred(ref state, unit);
        ReadOnlySpan<byte> latex = buffer.Aux.Slice(run.AuxStart, run.AuxLength);
        if (context == InlineContext.Cell && (state.CellCarry & Delims.Dollar) != Delims.None)
        {
            var noAnchors = new AnchorCursor(default, default);
            MarkdownEscaper.Escape(latex, context, new EscapeOptions(AtLineStart: false, Styled: false, TrailingActive: true, TrailingNonSpace: false, InLabel: _openRun >= 0), unit, ref noAnchors, 0, ref state.CellCarry);
        }
        else
        {
            // A digit before the opening '$' keeps the parser from reading a span, so a space separates them. The text after the span does the same (MD-MTH-01).
            if (unit.Length > _pieceStart ? char.IsAsciiDigit((char)unit.Written[^1]) : _afterDigit)
            {
                unit.WriteByte((byte)' ');
            }

            unit.WriteByte((byte)'$');
            WriteLatex(latex, context == InlineContext.Cell, unit);
            unit.WriteByte((byte)'$');
            _markerChar = (byte)'$';
            _markerEnd = unit.Length;
        }

        state.LineHasContent = true;
    }

    /// <summary>Writes the LaTeX of a display equation as the lines of a <c>$$</c> block. The LaTeX is not escaped as Markdown (MD-MTH-02).</summary>
    public static void WriteMathBlock(InlineBuffer buffer, UnitBuffer unit)
    {
        InlineItem item = buffer.Items[0];
        unit.Write("$$\n"u8);
        WriteLatex(buffer.Aux.Slice(item.AuxStart, item.AuxLength), inCell: false, unit);
        unit.Write("\n$$"u8);
    }

    // The LaTeX between the dollar signs: a '$' that an even number of backslashes precedes is escaped, and so is a '|' in a table cell. A line end is a space.
    private static void WriteLatex(ReadOnlySpan<byte> latex, bool inCell, UnitBuffer unit)
    {
        int backslashes = 0;
        foreach (byte b in latex)
        {
            if (backslashes % 2 == 0 && (b == (byte)'$' || (b == (byte)'|' && inCell)))
            {
                unit.WriteByte((byte)'\\');
            }

            unit.WriteByte(b is (byte)'\n' or (byte)'\r' ? (byte)' ' : b);
            backslashes = b == (byte)'\\' ? backslashes + 1 : 0;
        }
    }

    private void WriteCheckbox(int index, int count, ReadOnlySpan<byte> text, ref State state, UnitBuffer unit)
    {
        WriteDeferred(ref state, unit);
        unit.Write((_runs[index].Flags & InlineFlags.Checked) != InlineFlags.None ? "[x]"u8 : "[ ]"u8);
        state.LineHasContent = true;

        // The box stands apart from the caption that follows it, unless the caption starts with white space.
        if (index + 1 < count && !StartsWithWhiteSpace(_runs[index + 1], text))
        {
            unit.WriteByte((byte)' ');
        }
    }

    private static bool StartsWithWhiteSpace(in Run run, ReadOnlySpan<byte> text)
    {
        if (run.Kind == InlineKind.HardBreak)
        {
            return true;
        }

        return run.Kind == InlineKind.Text && IndexOfNonWhiteSpace(text.Slice(run.Start, run.Length)) > 0;
    }

    // The destination as the text of a link without text: control characters become spaces.
    private ReadOnlySpan<byte> UrlAsText(ReadOnlySpan<byte> destination)
    {
        if (_urlText.Length < destination.Length * 3)
        {
            PooledArray.Grow(ref _urlText, destination.Length * 3, 0);
        }

        int length = 0;
        int position = 0;
        while (position < destination.Length)
        {
            OperationStatus status = Rune.DecodeFromUtf8(destination[position..], out Rune rune, out int consumed);
            position += consumed;
            if (status != OperationStatus.Done)
            {
                _urlText[length++] = 0xEF;
                _urlText[length++] = 0xBF;
                _urlText[length++] = 0xBD;
            }
            else if (Rune.IsControl(rune))
            {
                _urlText[length++] = (byte)' ';
            }
            else
            {
                length += rune.EncodeToUtf8(_urlText.AsSpan(length));
            }
        }

        return _urlText.AsSpan(0, length);
    }

    private static void WriteDeferred(ref State state, UnitBuffer unit)
    {
        if (state.PendingBreak)
        {
            unit.Write(state.BreakAsHtml ? "<br>"u8 : "\\\n"u8);
            if (!state.BreakAsHtml)
            {
                unit.WriteSpaces(state.ContinuationIndent);
                if (state.QuoteLines)
                {
                    unit.Write("> "u8);
                }
            }

            state.PendingBreak = false;
            state.PendingSpace = false;
            state.LineHasContent = false;
        }
        else if (state.PendingSpace)
        {
            unit.WriteByte((byte)' ');
            state.PendingSpace = false;
        }
    }

    private int Normalize(InlineBuffer buffer, int itemCount)
    {
        int needed = itemCount + 1;
        if (_runs.Length < needed)
        {
            PooledArray.Grow(ref _runs, needed, 0);
        }

        ReadOnlySpan<InlineItem> items = buffer.Items;
        ReadOnlySpan<byte> text = buffer.Text;
        int count = 0;
        if (buffer.HasContinuedLink)
        {
            _runs[count++] = new Run { Kind = InlineKind.LinkStart, Continued = true, Flags = buffer.ContinuedFlags };
        }

        for (int i = 0; i < itemCount; i++)
        {
            if (items[i].Kind == InlineKind.Text)
            {
                AddTextItem(ref count, items[i], i, text);
            }
            else
            {
                _runs[count++] = MarkerRun(items[i], i);
            }
        }

        count = MoveLinkEdgeWhiteSpaceOut(count, text);
        AssignAhead(buffer, count);
        return count;
    }

    // White space at the edge of link text moves outside the brackets: [link ](url) becomes [link](url) (MD-LNK-01). A link whose text is only white space is left alone
    // (MD-LNK-03). The white space of the start edge goes before the bracket and the white space of the end edge after the destination, as one chunk each.
    // A run that was only white space is dropped. Returns the new number of runs.
    private int MoveLinkEdgeWhiteSpaceOut(int count, ReadOnlySpan<byte> text)
    {
        bool moved = false;
        for (int s = 0; s < count; s++)
        {
            if (_runs[s].Kind != InlineKind.LinkStart)
            {
                continue;
            }

            int end = count;
            bool hasText = false;
            for (int j = s + 1; j < count && end == count; j++)
            {
                switch (_runs[j].Kind)
                {
                    case InlineKind.LinkEnd:
                        end = j;
                        break;
                    case InlineKind.Text when !_runs[j].WhiteSpaceOnly:
                    case InlineKind.Image or InlineKind.Math or InlineKind.Checkbox:
                        hasText = true;
                        break;
                    default:
                        break;
                }
            }

            if (hasText)
            {
                moved |= TrimLinkStart(s, end, text);
                moved |= TrimLinkEnd(s, end, text);
                moved |= TrimFollowingWhiteSpace(s, end, count, text);
            }

            // A link start inside link text starts no second link (MD-LNK-03).
            s = end;
        }

        if (!moved)
        {
            return count;
        }

        int kept = 0;
        for (int i = 0; i < count; i++)
        {
            if (!_runs[i].Removed)
            {
                _runs[kept++] = _runs[i];
            }
        }

        return kept;
    }

    private bool TrimLinkStart(int start, int end, ReadOnlySpan<byte> text)
    {
        bool moved = false;
        for (int j = start + 1; j < end; j++)
        {
            ref Run run = ref _runs[j];
            if (run.Kind == InlineKind.NoteRef)
            {
                continue;
            }

            if (run.Kind != InlineKind.Text)
            {
                break;
            }

            int width = IndexOfNonWhiteSpace(text.Slice(run.Start, run.Length));
            if (width == 0)
            {
                break;
            }

            if (_runs[start].BeforeLength == 0)
            {
                _runs[start].BeforeStart = run.Start;
                _runs[start].BeforeLength = width;
            }

            run.Start += width;
            run.Length -= width;
            moved = true;
            if (run.Length > 0)
            {
                break;
            }

            run.Removed = true;
        }

        return moved;
    }

    // The white space that moved after the link already separates it from the text that follows, which then needs none of its own.
    private bool TrimFollowingWhiteSpace(int start, int end, int count, ReadOnlySpan<byte> text)
    {
        if (_runs[start].AfterLength == 0 || end + 1 >= count || _runs[end + 1].Kind != InlineKind.Text)
        {
            return false;
        }

        ref Run run = ref _runs[end + 1];
        int width = IndexOfNonWhiteSpace(text.Slice(run.Start, run.Length));
        if (width == 0)
        {
            return false;
        }

        run.Start += width;
        run.Length -= width;
        run.Removed = run.Length == 0;
        return true;
    }

    private bool TrimLinkEnd(int start, int end, ReadOnlySpan<byte> text)
    {
        bool moved = false;
        for (int j = end - 1; j > start; j--)
        {
            ref Run run = ref _runs[j];
            if (run.Kind == InlineKind.NoteRef || run.Removed)
            {
                continue;
            }

            if (run.Kind != InlineKind.Text)
            {
                break;
            }

            ReadOnlySpan<byte> content = text.Slice(run.Start, run.Length);
            int keep = LastIndexOfNonWhiteSpaceEnd(content);
            if (keep == content.Length)
            {
                break;
            }

            if (_runs[start].AfterLength == 0)
            {
                _runs[start].AfterStart = run.Start + keep;
                _runs[start].AfterLength = content.Length - keep;
            }

            run.Length = keep;
            moved = true;
            if (run.Length > 0)
            {
                break;
            }

            run.Removed = true;
        }

        return moved;
    }

    // Fills Run.Ahead: the partners that the runs after each run supply to a delimiter in it (MD-ESC-03, a port of delims_ahead in anydoc).
    // A piece that is not the last cannot see the rest of the paragraph, so every run assumes every partner. Link text is searched on its
    // own, except that a backtick pairs across the link boundary, because a code span can cross it.
    private void AssignAhead(InlineBuffer buffer, int count)
    {
        if (!_isLastPiece)
        {
            for (int i = 0; i < count; i++)
            {
                _runs[i].Ahead = Delims.Partners;
            }

            return;
        }

        var scan = new AheadScan();
        for (int i = count - 1; i >= 0; i--)
        {
            ref Run run = ref _runs[i];
            switch (run.Kind)
            {
                case InlineKind.LinkEnd:
                    scan.EnterLink();
                    run.Ahead = Delims.None;
                    break;
                case InlineKind.LinkStart:
                    // A backtick or '$' in the link text or in the destination pairs with one outside the link: a code span and inline math can cross it.
                    scan.LeaveLink(DestinationSupplies(buffer, run));
                    run.Ahead = Delims.None;
                    break;
                case InlineKind.Text or InlineKind.Image or InlineKind.Math:
                    run.Ahead = scan.Add(Supplies(buffer, run));
                    break;
                default:
                    // A hard break, a check box and a note reference supply no partner.
                    run.Ahead = scan.Add(Delims.None);
                    break;
            }
        }
    }

    // What one run supplies to the delimiters before it.
    private static Delims Supplies(InlineBuffer buffer, in Run run)
    {
        if (run.Kind == InlineKind.Math)
        {
            return Delims.Dollar;
        }

        if (run.Kind == InlineKind.Image)
        {
            // An image keeps its alt text and then its target in the auxiliary area. A backtick of the alt text pairs with a code span. A backtick
            // or '$' of the target pairs as it does in a link destination, because a code span and inline math cross the image boundary too.
            ReadOnlySpan<byte> target = buffer.Aux.Slice(run.AuxStart + run.AuxLength, run.TargetLength);
            bool backtick = buffer.Aux.Slice(run.AuxStart, run.AuxLength).Contains((byte)'`') || target.Contains((byte)'`');
            return (backtick ? Delims.Backtick : Delims.None) | (target.Contains((byte)'$') ? Delims.Dollar : Delims.None);
        }

        ReadOnlySpan<byte> text = buffer.Text.Slice(run.Start, run.Length);
        if (run.Style != EmphasisStyle.None)
        {
            return PartnerSearch.StyledClosers(text, run.Style);
        }

        if (!PartnerSearch.HasDelimiter(text))
        {
            return Delims.None;
        }

        Span<int> offsets = stackalloc int[64];
        int count = 0;
        foreach (AnchorMark mark in buffer.Anchors)
        {
            if (mark.ItemIndex > run.FirstItem && mark.ItemIndex < run.EndItem && count < offsets.Length)
            {
                offsets[count++] = Math.Max(mark.Offset - run.Start, 0);
            }
        }

        return PartnerSearch.Closers(text, offsets[..count]);
    }

    // The delimiters of a link destination that can pair with one outside the link. An internal link has a fragment that is percent-encoded.
    private static Delims DestinationSupplies(InlineBuffer buffer, in Run linkStart)
    {
        if ((linkStart.Flags & InlineFlags.InternalLink) != InlineFlags.None)
        {
            return Delims.None;
        }

        ReadOnlySpan<byte> destination = linkStart.Continued ? buffer.ContinuedDestination : buffer.Aux.Slice(linkStart.AuxStart, linkStart.AuxLength);
        return (destination.Contains((byte)'`') ? Delims.Backtick : Delims.None) | (destination.Contains((byte)'$') ? Delims.Dollar : Delims.None);
    }

    private static Run MarkerRun(in InlineItem item, int index) => new()
    {
        Kind = item.Kind,
        FirstItem = index,
        EndItem = index + 1,
        AuxStart = item.AuxStart,
        AuxLength = item.AuxLength,
        TargetLength = item.Kind == InlineKind.Image ? item.Length : 0,
        Flags = item.Flags,
    };

    // Adds a text item to the runs, merging it with the runs before it where the rules of MD-INL-03 say so.
    private void AddTextItem(ref int count, in InlineItem item, int index, ReadOnlySpan<byte> text)
    {
        bool whiteSpaceOnly = IsAllWhiteSpace(text.Slice(item.Start, item.Length));
        EmphasisStyle style = whiteSpaceOnly ? EmphasisStyle.None : (_forceBold ? item.Style | EmphasisStyle.Bold : item.Style) & EmphasisMask;
        if (count > 0 && _runs[count - 1].Kind == InlineKind.Text && _runs[count - 1].Style == style)
        {
            _runs[count - 1].Length += item.Length;
            _runs[count - 1].EndItem = index + 1;
            _runs[count - 1].WhiteSpaceOnly &= whiteSpaceOnly;
            return;
        }

        // [styled S][white space][styled S] is one run of style S.
        if (style != EmphasisStyle.None
            && count >= 2
            && _runs[count - 1].Kind == InlineKind.Text
            && _runs[count - 1].Style == EmphasisStyle.None
            && _runs[count - 1].WhiteSpaceOnly
            && _runs[count - 2].Kind == InlineKind.Text
            && _runs[count - 2].Style == style)
        {
            _runs[count - 2].Length += _runs[count - 1].Length + item.Length;
            _runs[count - 2].EndItem = index + 1;
            count--;
            return;
        }

        _runs[count++] = new Run { Kind = InlineKind.Text, Start = item.Start, Length = item.Length, Style = style, WhiteSpaceOnly = whiteSpaceOnly, FirstItem = index, EndItem = index + 1 };
    }

    // The reverse pass of AssignAhead: the partners that the runs after the current position supply, outside links and inside the link text that is open.
    [StructLayout(LayoutKind.Auto)]
    private struct AheadScan
    {
        // The partners that pair across a link boundary: a code span and inline math are not closed by the brackets of a link.
        private const Delims CrossesLinks = Delims.Backtick | Delims.Dollar;

        private Delims _outside;
        private Delims _inside;
        private Delims _outsideAtLinkEnd;
        private Delims _linkCrossing;
        private bool _inLink;

        public void EnterLink()
        {
            if (!_inLink)
            {
                _inLink = true;
                _outsideAtLinkEnd = _outside;
                _inside = Delims.None;
                _linkCrossing = Delims.None;
            }
        }

        public void LeaveLink(Delims destination)
        {
            _outside |= (_inLink ? _linkCrossing : Delims.None) | (destination & CrossesLinks);
            _inLink = false;
        }

        // Returns the partners ahead of a run that supplies the given delimiters, and adds them for the runs before it.
        public Delims Add(Delims supplied)
        {
            if (_inLink)
            {
                Delims ahead = _inside | (_outsideAtLinkEnd & CrossesLinks);
                _inside |= supplied;
                _linkCrossing |= supplied & CrossesLinks;
                return ahead;
            }

            Delims outside = _outside;
            _outside |= supplied;
            return outside;
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Trailing(
        bool Active,
        bool NonSpace,
        bool TextContinues = false,
        bool Joins = false,
        EmphasisStyle NextStyle = EmphasisStyle.None,
        bool NextTextStartsWithBoundary = true,
        bool EndsWithBoundary = true,
        bool EndsLine = false,
        Delims Ahead = Delims.None,
        bool NextStartsWithSpace = false);

    [StructLayout(LayoutKind.Auto)]
    private struct Run
    {
        public InlineKind Kind;
        public int Start;
        public int Length;
        public EmphasisStyle Style;
        public bool WhiteSpaceOnly;
        public int FirstItem;
        public int EndItem;
        public int AuxStart;
        public int AuxLength;
        public int TargetLength;
        public InlineFlags Flags;
        public bool Continued;

        // The repairs of the emphasis of this run that were taken (MD-INL-10): 0 none, 1 edge punctuation moves out of the markers, 2 only the strike stays, 3 no emphasis.
        public byte Repair;
        public bool ForcePeel;
        public bool Failed;
        public bool Vanished;

        // The run was only white space that moved out of link text, and is dropped (MD-LNK-01).
        public bool Removed;

        // On a link start: the white space at the start edge of the link text, written before the bracket, and the white space at its end edge, written after the destination (MD-LNK-01).
        public int BeforeStart;
        public int BeforeLength;
        public int AfterStart;
        public int AfterLength;

        // The partners that the runs after this one supply (MD-ESC-03).
        public Delims Ahead;
    }
}

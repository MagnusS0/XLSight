using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Markdown;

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
/// </remarks>
internal sealed class InlineRenderer : IDisposable
{
    private const RunToggles EmphasisMask = RunToggles.Bold | RunToggles.Italic | RunToggles.Strike;

    private Run[] _runs = ArrayPool<Run>.Shared.Rent(256);
    private byte[] _urlText = ArrayPool<byte>.Shared.Rent(256);

    // The index of the run that opened the link text being rendered, or -1 outside link text.
    private int _openRun = -1;

    // Whether the piece that is rendered has all its text in bold.
    private bool _forceBold;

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
    }

    private enum RunKind : byte
    {
        Text,
        Break,
        LinkStart,
        LinkEnd,
        Checkbox,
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
        int count = Normalize(buffer, itemCount);
        var anchors = new AnchorCursor(buffer.Anchors, buffer.Aux);
        _openRun = -1;
        for (int i = 0; i < count; i++)
        {
            anchors.WriteBeforeItem(_runs[i].FirstItem, unit);
            i = RenderRun(i, count, buffer, context, ref state, unit, ref anchors);
        }

        if (_openRun >= 0)
        {
            WriteLinkTail(buffer, _runs[_openRun], unit);
        }

        if (isLastPiece)
        {
            anchors.WriteAll(unit);
        }
        else
        {
            anchors.WriteBeforeItem(itemCount - 1, unit);
        }
    }

    // Renders the run at index. Returns the index of the last run that it consumed, which is later than index when a link without text is skipped.
    private int RenderRun(int index, int count, InlineBuffer buffer, InlineContext context, ref State state, UnitBuffer unit, ref AnchorCursor anchors)
    {
        Run run = _runs[index];
        switch (run.Kind)
        {
            case RunKind.Break:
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
            case RunKind.Checkbox:
                WriteCheckbox(index, count, buffer.Text, ref state, unit);
                return index;
            case RunKind.LinkStart:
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
            case RunKind.LinkEnd:
                if (_openRun >= 0)
                {
                    WriteLinkTail(buffer, _runs[_openRun], unit);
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
        RunKind next = index + 1 < count ? _runs[index + 1].Kind : RunKind.Text;
        bool hasNext = index + 1 < count;
        bool nextIsStyled = hasNext && (next == RunKind.LinkStart || (next == RunKind.Text && _runs[index + 1].Style != RunToggles.None));
        bool nextIsBreak = hasNext && next == RunKind.Break && context != InlineContext.Heading;
        bool nextIsMarkup = hasNext && (next == RunKind.Checkbox || (_openRun >= 0 && next == RunKind.LinkEnd));
        anchors.SetRunEnd(run.EndItem);
        RenderText(text, run, context, new Trailing(nextIsStyled, nextIsBreak || nextIsMarkup), _openRun >= 0, ref state, unit, ref anchors);
    }

    /// <summary>Returns the pooled arrays.</summary>
    public void Dispose()
    {
        Run[] runs = _runs;
        byte[] urlText = _urlText;
        _runs = [];
        _urlText = [];
        if (runs.Length > 0)
        {
            ArrayPool<Run>.Shared.Return(runs);
        }

        if (urlText.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(urlText);
        }
    }

    private static void RenderText(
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

        WriteDeferred(ref state, unit);
        if (run.Style == RunToggles.None)
        {
            bool hasContent = !IsAllWhiteSpace(text);
            var options = new EscapeOptions(AtLineStart: !state.LineHasContent, Styled: false, TrailingActive: trailing.Active, TrailingNonSpace: trailing.NonSpace, InLabel: inLabel);
            MarkdownEscaper.Escape(text, context, options, unit, ref anchors, offset);
            state.LineHasContent |= hasContent;
            return;
        }

        // Edge white space of a styled run moves outside the markers (MD-INL-04).
        int coreStart = IndexOfNonWhiteSpace(text);
        int coreEnd = LastIndexOfNonWhiteSpaceEnd(text);
        unit.Write(text[..coreStart]);
        anchors.WriteInsideUpTo(offset + coreStart, unit);
        ReadOnlySpan<byte> core = text[coreStart..coreEnd];
        WriteMarkers(run.Style, closing: false, unit);
        MarkdownEscaper.Escape(core, context, new EscapeOptions(AtLineStart: false, Styled: true, TrailingActive: false, TrailingNonSpace: false, InLabel: inLabel), unit, ref anchors, offset + coreStart);
        WriteMarkers(run.Style, closing: true, unit);
        unit.Write(text[coreEnd..]);
        state.LineHasContent = true;
    }

    // Writes the opening bracket of link text, or the whole link when its text is empty. Returns
    // false when the link writes no label: skipTo is then the index of the last run that belongs to it.
    private bool TryWriteLinkStart(InlineBuffer buffer, int index, int count, InlineContext context, ref State state, UnitBuffer unit, out int skipTo)
    {
        Run start = _runs[index];
        bool isEmpty = true;
        int end = -1;
        for (int j = index + 1; j < count; j++)
        {
            Run next = _runs[j];
            if (next.Kind == RunKind.LinkEnd)
            {
                end = j;
                break;
            }

            if (!(next.Kind == RunKind.Break || (next.Kind == RunKind.Text && next.WhiteSpaceOnly)))
            {
                isEmpty = false;
                break;
            }
        }

        if (!isEmpty)
        {
            WriteDeferred(ref state, unit);
            unit.WriteByte((byte)'[');
            state.LineHasContent = true;
            skipTo = index;
            return true;
        }

        skipTo = end >= 0 ? end : count - 1;
        if (start.Continued || end < 0 || (start.Flags & (InlineFlags.InternalLink | InlineFlags.FromField)) != InlineFlags.None)
        {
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
        return false;
    }

    private static void WriteLinkTail(InlineBuffer buffer, in Run start, UnitBuffer unit)
    {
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
        if (run.Kind == RunKind.Break)
        {
            return true;
        }

        return run.Kind == RunKind.Text && IndexOfNonWhiteSpace(text.Slice(run.Start, run.Length)) > 0;
    }

    // The destination as the text of a link without text: control characters become spaces.
    private ReadOnlySpan<byte> UrlAsText(ReadOnlySpan<byte> destination)
    {
        if (_urlText.Length < destination.Length * 3)
        {
            ArrayPool<byte>.Shared.Return(_urlText);
            _urlText = ArrayPool<byte>.Shared.Rent(destination.Length * 3);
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

    // Writes the hard break or the space that waited for content.
    private static void WriteDeferred(ref State state, UnitBuffer unit)
    {
        if (state.PendingBreak)
        {
            unit.Write(state.BreakAsHtml ? "<br>"u8 : "\\\n"u8);
            if (!state.BreakAsHtml)
            {
                unit.WriteSpaces(state.ContinuationIndent);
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

    private static void WriteMarkers(RunToggles style, bool closing, UnitBuffer unit)
    {
        // Open with strike, bold, italic. Close in the reverse order.
        if (closing)
        {
            if ((style & RunToggles.Italic) != RunToggles.None)
            {
                unit.WriteByte((byte)'*');
            }

            if ((style & RunToggles.Bold) != RunToggles.None)
            {
                unit.Write("**"u8);
            }

            if ((style & RunToggles.Strike) != RunToggles.None)
            {
                unit.Write("~~"u8);
            }

            return;
        }

        if ((style & RunToggles.Strike) != RunToggles.None)
        {
            unit.Write("~~"u8);
        }

        if ((style & RunToggles.Bold) != RunToggles.None)
        {
            unit.Write("**"u8);
        }

        if ((style & RunToggles.Italic) != RunToggles.None)
        {
            unit.WriteByte((byte)'*');
        }
    }

    // Merges the first itemCount items into runs. Returns the number of runs.
    private int Normalize(InlineBuffer buffer, int itemCount)
    {
        int needed = itemCount + 1;
        if (_runs.Length < needed)
        {
            ArrayPool<Run>.Shared.Return(_runs);
            _runs = ArrayPool<Run>.Shared.Rent(needed);
        }

        ReadOnlySpan<InlineItem> items = buffer.Items;
        ReadOnlySpan<byte> text = buffer.Text;
        int count = 0;
        if (buffer.HasContinuedLink)
        {
            _runs[count++] = new Run { Kind = RunKind.LinkStart, Continued = true, Flags = buffer.ContinuedFlags };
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

        return count;
    }

    private static Run MarkerRun(in InlineItem item, int index) => new()
    {
        Kind = item.Kind switch
        {
            InlineKind.HardBreak => RunKind.Break,
            InlineKind.LinkStart => RunKind.LinkStart,
            InlineKind.LinkEnd => RunKind.LinkEnd,
            _ => RunKind.Checkbox,
        },
        FirstItem = index,
        EndItem = index + 1,
        AuxStart = item.AuxStart,
        AuxLength = item.AuxLength,
        Flags = item.Flags,
    };

    // Adds a text item to the runs, merging it with the runs before it where the rules of MD-INL-03 say so.
    private void AddTextItem(ref int count, in InlineItem item, int index, ReadOnlySpan<byte> text)
    {
        bool whiteSpaceOnly = IsAllWhiteSpace(text.Slice(item.Start, item.Length));
        RunToggles style = whiteSpaceOnly ? RunToggles.None : (_forceBold ? item.Style | RunToggles.Bold : item.Style) & EmphasisMask;
        if (count > 0 && _runs[count - 1].Kind == RunKind.Text && _runs[count - 1].Style == style)
        {
            _runs[count - 1].Length += item.Length;
            _runs[count - 1].EndItem = index + 1;
            _runs[count - 1].WhiteSpaceOnly &= whiteSpaceOnly;
            return;
        }

        // [styled S][white space][styled S] is one run of style S.
        if (style != RunToggles.None
            && count >= 2
            && _runs[count - 1].Kind == RunKind.Text
            && _runs[count - 1].Style == RunToggles.None
            && _runs[count - 1].WhiteSpaceOnly
            && _runs[count - 2].Kind == RunKind.Text
            && _runs[count - 2].Style == style)
        {
            _runs[count - 2].Length += _runs[count - 1].Length + item.Length;
            _runs[count - 2].EndItem = index + 1;
            count--;
            return;
        }

        _runs[count++] = new Run { Kind = RunKind.Text, Start = item.Start, Length = item.Length, Style = style, WhiteSpaceOnly = whiteSpaceOnly, FirstItem = index, EndItem = index + 1 };
    }

    private static bool IsAllWhiteSpace(ReadOnlySpan<byte> text) => IndexOfNonWhiteSpace(text) == text.Length;

    private static ReadOnlySpan<byte> TrimStartWhiteSpace(ReadOnlySpan<byte> text) => text[IndexOfNonWhiteSpace(text)..];

    private static int IndexOfNonWhiteSpace(ReadOnlySpan<byte> text)
    {
        int position = 0;
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            position += consumed;
        }

        return position;
    }

    private static int LastIndexOfNonWhiteSpaceEnd(ReadOnlySpan<byte> text)
    {
        int end = text.Length;
        while (end > 0)
        {
            Rune.DecodeLastFromUtf8(text[..end], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            end -= consumed;
        }

        return end;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Trailing(bool Active, bool NonSpace);

    [StructLayout(LayoutKind.Auto)]
    private struct Run
    {
        public RunKind Kind;
        public int Start;
        public int Length;
        public RunToggles Style;
        public bool WhiteSpaceOnly;
        public int FirstItem;
        public int EndItem;
        public int AuxStart;
        public int AuxLength;
        public InlineFlags Flags;
        public bool Continued;
    }
}

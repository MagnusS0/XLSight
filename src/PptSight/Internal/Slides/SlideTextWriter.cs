using Sight.Common.Equations;
using Sight.Common.Markdown;
using Sight.Common.Tables;
using Sight.Common.Text;

namespace PptSight.Internal.Slides;

/// <summary>
/// Collects the runs of one paragraph in the paragraph buffer and gives the paragraph to the block writer, or to the table writer while a table cell
/// is open (PS-TXT-01 to PS-TXT-07, PS-TBL-01). It also writes the lines that have no runs: the alt text of a shape, an image and a media link.
/// It owns the buffer, not the block writer, the table writer or the output gate.
/// </summary>
/// <remarks>
/// A paragraph that fills the buffer leaves it in pieces that the block writer joins into one block, so the output does not depend
/// on the size of the buffer. When the output gate refuses a unit, <see cref="Stopped"/> is set and every later call does nothing.
/// </remarks>
internal sealed class SlideTextWriter : IDisposable
{
    // The largest number that Markdown numbering writes.
    private const int MaxMarkdownNumber = 999_999_999;

    private static readonly ParagraphInfo s_plain = new(HeadingLevel: 0);

    private readonly MarkdownBlockWriter _writer;
    private readonly TableWriter _tables;
    private readonly InlineBuffer _buffer;
    private readonly InlineBuffer _sectionBuffer = new(64, InlineBuffer.MinItemCapacity);
    private readonly ListItemMarker _marker = new();
    private ParagraphInfo _paragraph = s_plain;
    private RunFlags _script;
    private bool _hasText;
    private bool _stopped;
    private bool _sectionPending;
    private bool _sectionIsComments;
    private bool _sectionPrefixed;
    private int _tableDepth;
    private readonly OutputGate _gate;

    // The equations of the open paragraph (PS-MTH-02). The LaTeX of the first one is kept, because a paragraph with that one equation and nothing else
    // is written as a display block, and that is known only at the end of the paragraph.
    private byte[]? _firstMath;
    private int _firstMathLength;
    private int _mathCount;
    private bool _onlyMath;
    private bool _lastWasMath;
    private bool _pieceWritten;

    public SlideTextWriter(MarkdownBlockWriter writer, OutputGate gate, TableWriter tables, int bufferBytes, int bufferItems)
    {
        _writer = writer;
        _gate = gate;
        _tables = tables;
        _buffer = new InlineBuffer(bufferBytes, bufferItems);
    }

    public bool Stopped
    {
        get => _stopped || _tables.Stopped;
        private set => _stopped = value;
    }

    /// <summary>Ends the open list. The next list item starts a list of its own, because a heading or a notice comes between.</summary>
    public void BreakList() => _writer.BreakList();

    /// <summary>
    /// Starts the notes of a slide. The <c>## Notes</c> heading is written with the first paragraph, picture or table that has content, so notes
    /// without content write nothing (PS-NOT-01).
    /// </summary>
    public void BeginNotes() => _sectionPending = true;

    /// <summary>Ends the notes of a slide.</summary>
    public void EndNotes()
    {
        _sectionPending = false;
        if (_sectionPrefixed)
        {
            _sectionPrefixed = false;
            _gate.EndLinePrefix();
        }

        _tableDepth = 0;
    }

    /// <summary>
    /// Starts the comments of a slide. The <c>## Comments</c> heading is written with the first item or line, so comments without an item write nothing (PS-CMT-01).
    /// </summary>
    public void BeginComments()
    {
        _sectionPending = true;
        _sectionIsComments = true;
    }

    /// <summary>Ends the comments of a slide.</summary>
    public void EndComments()
    {
        _sectionPending = false;
        _sectionIsComments = false;
    }

    /// <summary>Ends a shape, which is a story of its own: its lists do not continue in the next shape (PS-LST-05).</summary>
    public void EndShape()
    {
        if (!Stopped)
        {
            _writer.BreakListAtStory();
        }
    }

    public void BeginParagraph(in ParagraphList list)
    {
        ResetParagraph();
        _paragraph = list.Style.IsListItem ? new ParagraphInfo(HeadingLevel: 0, FillMarker(in list)) : s_plain;
    }

    public void EndParagraph()
    {
        if (Stopped)
        {
            return;
        }

        // The writer would give a list item without text a bare marker. A paragraph without text writes nothing (PS-EXC-07).
        if (!_hasText && _paragraph.IsListItem)
        {
            return;
        }

        if (_hasText && !EnsureSection())
        {
            return;
        }

        CloseScript();
        ParagraphInfo info = _paragraph;
        if (IsDisplayEquation())
        {
            // The equation is the only content: a block of its own, and no list item (PS-MTH-02).
            _buffer.Clear();
            _buffer.AppendMath(_firstMath.AsSpan(0, _firstMathLength));
            info = new ParagraphInfo(HeadingLevel: 0, Block: BlockStyle.Math);
        }

        bool written = _tables.RoutesToCell ? _tables.WriteParagraphEnd(_buffer, info) : _writer.WriteParagraphEnd(_buffer, info);
        if (!written)
        {
            Stopped = true;
        }
    }

    /// <summary>Writes text that has no runs as a paragraph of its own: the alt text of a shape (PS-EXC-14).</summary>
    public void WritePlain(ReadOnlySpan<byte> text)
    {
        if (Stopped || text.IsEmpty)
        {
            return;
        }

        StartPlain();
        Text(text, RunFlags.None);
        EndParagraph();
    }

    /// <summary>Writes a picture as a paragraph of its own (PS-IMG-01).</summary>
    public void WriteImage(ReadOnlySpan<byte> alt, ReadOnlySpan<byte> destination)
    {
        if (Stopped)
        {
            return;
        }

        StartPlain();
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_buffer.AppendImage(alt, destination))
            {
                _hasText = true;
                EndParagraph();
                return;
            }

            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    /// <summary>Writes a link to a media file as a paragraph of its own (PS-IMG-05).</summary>
    public void WriteMediaLink(ReadOnlySpan<byte> text, ReadOnlySpan<byte> destination)
    {
        if (Stopped || text.IsEmpty)
        {
            return;
        }

        StartPlain();
        BeginLink(destination, LinkKind.External);
        Text(text, RunFlags.None);
        EndLink();
        EndParagraph();
    }

    /// <summary>Writes the click link of a shape as a line of its own (PS-EXC-18).</summary>
    public void WriteLinkLine(ReadOnlySpan<byte> destination, LinkKind kind)
    {
        if (Stopped)
        {
            return;
        }

        StartPlain();
        BeginLink(destination, kind);
        Text("Link"u8, RunFlags.None);
        EndLink();
        EndParagraph();
    }

    /// <summary>Writes a statement of PptSight as a line of its own, set off by a blank line (PS-CHT-01).</summary>
    public void WriteStatement(ReadOnlySpan<byte> line)
    {
        if (Stopped || !EnsureSection())
        {
            return;
        }

        if (!_writer.WriteMarkerLine(line))
        {
            Stopped = true;
        }
    }

    /// <summary>Writes an equation of the open paragraph at its position (PS-MTH-01).</summary>
    /// <param name="latex">The LaTeX, at most 8 KiB.</param>
    public void WriteEquation(ReadOnlySpan<byte> latex)
    {
        if (Stopped || latex.IsEmpty)
        {
            return;
        }

        CloseScript();
        if (_lastWasMath)
        {
            // Two spans in a row would run together as `$a$$b$`.
            Text(" "u8, RunFlags.None);
        }

        while (!_buffer.AppendMath(latex))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }

        _hasText = true;
        if (++_mathCount == 1)
        {
            _firstMath ??= new byte[OmmlLatexWriter.MaxLatexBytes];
            latex.CopyTo(_firstMath);
            _firstMathLength = latex.Length;
        }

        _lastWasMath = true;
    }

    public void BeginTable()
    {
        if (_sectionPending && !_sectionIsComments && _tableDepth == 0)
        {
            // Whether the table writes anything is known only when it ends. The heading goes to the gate as a prefix of the first unit that the table writes, so a table
            // that writes nothing leaves no heading (PS-NOT-01).
            _gate.BeginLinePrefix("## Notes\n\n"u8, indent: 0, countsAsBlock: true);
            _sectionPending = false;
            _sectionPrefixed = true;
        }
        else if (!EnsureSection())
        {
            return;
        }

        _tableDepth++;
        _tables.BeginTable();
    }

    public void SetGrid(int columns) => _tables.SetGrid(columns);

    public void BeginRow(bool isHeader)
    {
        _tables.BeginRow();
        if (isHeader)
        {
            _tables.MarkRowHeader();
        }
    }

    public bool BeginCell(bool continuesRight, bool continuesDown)
    {
        _tables.BeginCell();
        if (continuesRight)
        {
            _tables.SetCellHorizontalMerge(restart: false);
        }

        if (continuesDown)
        {
            _tables.SetCellVerticalMerge(restart: false);
        }

        return _tables.BeginCellContent();
    }

    public void EndCell() => _tables.EndCell();

    public void EndRow() => _tables.EndRow();

    public void EndTable()
    {
        _tables.EndTable();
        if (_tableDepth > 0 && --_tableDepth == 0 && _sectionPrefixed)
        {
            _sectionPrefixed = false;

            // The prefix is still unwritten when the table wrote nothing. The notes then wait for their first content again.
            _sectionPending = _gate.EndLinePrefix();
        }
    }

    // The tags of a script are written around the text of the runs that have it, so that adjacent runs with the same baseline share one pair.
    // A run that carries a script and no text writes no tag, because the tag opens with the first text.
    public void Text(ReadOnlySpan<byte> text, RunFlags flags)
    {
        if (Stopped || text.IsEmpty)
        {
            return;
        }

        if (Utf8WhiteSpace.HasNonWhiteSpace(text))
        {
            _hasText = true;
            _onlyMath = false;
        }

        _lastWasMath = false;
        SetScript(flags & (RunFlags.Superscript | RunFlags.Subscript));
        var style = (EmphasisStyle)(flags & (RunFlags.Bold | RunFlags.Italic | RunFlags.Strike));
        while (!text.IsEmpty)
        {
            int stored = _buffer.AppendText(text, style, out bool itemCapReached);
            text = text[stored..];
            if (!text.IsEmpty && !Overflow(itemCapReached))
            {
                return;
            }
        }
    }

    public void LineBreak()
    {
        if (Stopped)
        {
            return;
        }

        CloseScript();
        _onlyMath = false;
        _lastWasMath = false;
        while (!_buffer.AppendBreak())
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    public void BeginLink(ReadOnlySpan<byte> destination, LinkKind kind)
    {
        if (Stopped || _buffer.LinkOpen || destination.Length > InlineBuffer.MaxDestinationBytes)
        {
            return;
        }

        CloseScript();
        _onlyMath = false;
        _lastWasMath = false;
        InlineFlags flags = kind == LinkKind.SlideJump ? InlineFlags.InternalLink : InlineFlags.None;
        while (!_buffer.AppendLinkStart(destination, flags))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    public void EndLink()
    {
        if (Stopped)
        {
            return;
        }

        CloseScript();
        while (!_buffer.AppendLinkEnd())
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    public void Dispose()
    {
        _buffer.Dispose();
        _sectionBuffer.Dispose();
    }

    // Writes the heading of the notes before the first content of the notes. Returns false when the gate refused the heading.
    private bool EnsureSection()
    {
        if (!_sectionPending)
        {
            return true;
        }

        _sectionPending = false;
        _sectionBuffer.Clear();
        _sectionBuffer.AppendText(_sectionIsComments ? "Comments"u8 : "Notes"u8, EmphasisStyle.None, out _);
        _gate.HoldNextUnitWithFollowing();
        if (_writer.WriteParagraphEnd(_sectionBuffer, new ParagraphInfo(HeadingLevel: 2)))
        {
            return true;
        }

        Stopped = true;
        return false;
    }

    private void StartPlain()
    {
        ResetParagraph();
        _paragraph = s_plain;
    }

    private void ResetParagraph()
    {
        _buffer.Clear();
        _script = RunFlags.None;
        _hasText = false;
        _mathCount = 0;
        _onlyMath = true;
        _lastWasMath = false;
        _pieceWritten = false;
    }

    // Every automatic number is a Markdown number, whatever its scheme (PS-LST-03).
    private ListItemMarker FillMarker(in ParagraphList list)
    {
        _marker.NumId = list.ListId;
        _marker.Level = list.Level;
        _marker.LabelLength = 0;
        bool numbered = list.Style.Kind == BulletKind.Number;
        _marker.Kind = numbered ? MarkerKind.Number : MarkerKind.Bullet;
        _marker.Number = numbered ? Math.Min(list.Number, MaxMarkdownNumber) : 0;
        return _marker;
    }

    // A paragraph with one equation and no other content, outside a list and a table cell, is a display block.
    private bool IsDisplayEquation() =>
        _onlyMath && _mathCount == 1 && !_pieceWritten && !_paragraph.IsListItem && !_tables.RoutesToCell;

    private void CloseScript() => SetScript(RunFlags.None);

    private void SetScript(RunFlags script)
    {
        if (script == _script)
        {
            return;
        }

        if (_script != RunFlags.None)
        {
            AppendTag(_script == RunFlags.Superscript ? HtmlTag.SuperscriptEnd : HtmlTag.SubscriptEnd);
        }

        _script = script;
        if (script != RunFlags.None)
        {
            AppendTag(script == RunFlags.Superscript ? HtmlTag.SuperscriptStart : HtmlTag.SubscriptStart);
        }
    }

    private void AppendTag(HtmlTag tag)
    {
        while (!Stopped && !_buffer.AppendTag(tag))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    // Writes the part of the paragraph that is complete and makes room in the buffer.
    private bool Overflow(bool itemCapReached)
    {
        if (!EnsureSection())
        {
            return false;
        }

        _pieceWritten = true;
        bool written = _tables.RoutesToCell
            ? _tables.WriteOverflowPiece(_buffer, _paragraph, itemCapReached, endsBlock: false)
            : _writer.WriteOverflowPiece(_buffer, _paragraph, itemCapReached);
        if (written)
        {
            return true;
        }

        Stopped = true;
        return false;
    }
}

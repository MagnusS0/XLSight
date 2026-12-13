using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Conversion;

// Paragraph start and end, and the accepted view of deleted paragraph marks (MD-SPC-04).
internal sealed partial class BodyReader
{
    private readonly PendingAnchors _pendingAnchors = new();

    // The last serial number given to a paragraph. It only grows, so that a field knows in which paragraph it began.
    private int _serialCounter;

    // A paragraph with a deleted mark waits in the paragraph buffer for the next paragraph of its container.
    private bool _heldParagraphs;
    private int _heldDepth;
    private int _heldHeadingLevel;

    // The current paragraph continues the content of held paragraphs, which are in the buffer before its own text.
    private bool _mergesEarlierParagraphs;

    // A check box of a block-level content control that waits for the first paragraph of the control.
    private int _pendingCheckbox = -1;

    private void BeginParagraph()
    {
        _para.Begin(++_serialCounter);
        if (_probe && _noteRole == NoteRole.Classify && _root == StoryRoot.Comments)
        {
            ProbeCommentParagraph();
        }

        // The text of a held paragraph stays. The paragraph that follows it takes its place (MD-SPC-04).
        _mergesEarlierParagraphs = _heldParagraphs;
        _heldParagraphs = false;
        if (!_mergesEarlierParagraphs)
        {
            _buffer.Clear();
        }

        if (!_pendingAnchors.IsEmpty)
        {
            _pendingAnchors.MoveTo(_buffer);
        }

        // The paragraph writes the check box when it is resolved, after its properties.
        _para.PendingCheckbox = (sbyte)_pendingCheckbox;
        _pendingCheckbox = -1;
    }

    private void FinishParagraph()
    {
        EnsureParagraph();
        if (_checkboxDepth > 0)
        {
            ResolveCheckboxGlyph();
        }

        // A link of a field result ends with the paragraph. The result goes on in the next paragraph as plain text.
        if (_fieldLinkOpen)
        {
            CloseLink();
            _fieldLinkOpen = false;
            _fields.ClearLinkMarks();
        }

        ClosePlaceholderMarker();
        _fields.Abandon(_para.Serial);

        if (_para.MarkDeleted && !Stopped)
        {
            _heldParagraphs = true;
            _heldDepth = _reader.Depth;
            _heldHeadingLevel = _para.HeadingLevel;
            _heldNumId = _para.DirectNumId;
            _heldLevel = _para.DirectLevel;
            _heldStyle = _para.Style;
            return;
        }

        _mergesEarlierParagraphs = false;
        WriteBufferedParagraph();
    }

    // Writes the paragraph that held paragraphs wait for when no paragraph follows them.
    private void FlushHeldParagraphs()
    {
        if (!_heldParagraphs)
        {
            return;
        }

        _heldParagraphs = false;
        _mergesEarlierParagraphs = false;
        if (!Stopped)
        {
            ResolveHeldNumbering();
            WriteBufferedParagraph();
        }
    }

    private void WriteBufferedParagraph()
    {
        if (_probe)
        {
            ProbeBuffer();
            return;
        }

        if (_para.LabelItem >= 0 && !WritesMoreThanLabel(_buffer, in _para))
        {
            // The label stands before a link that writes nothing, and the heading writes nothing else, so it writes no label (MD-BLK-04).
            _buffer.MoveAnchorsTo(_pendingAnchors);
            _buffer.Clear();
        }

        if (_buffer.AnchorCount > 0 && !_buffer.HasVisibleContent())
        {
            // An anchor of a paragraph with no visible content waits for the next paragraph (MD-LNK-04).
            _buffer.MoveAnchorsTo(_pendingAnchors);
        }

        if (_para.SplitDone && !_buffer.HasVisibleContent())
        {
            // A story split the paragraph and no text of its own is left: it writes nothing, not even an empty list item (MD-SPC-01).
            return;
        }

        bool inCell = _tables.RoutesToCell;

        // An empty list item keeps its marker (MD-LST-10). A cell writes no marker for it.
        if (_buffer.ItemCount == 0 && (ParagraphMarker is null || inCell) && BlockStyleOf(in _para) != BlockStyle.Code)
        {
            EndRunAtEmptyParagraph();
            return;
        }

        // Text that is only white space writes nothing, so it does not start a block and does not split the anchor paragraph of a story.
        if (_buffer.HasVisibleContent() || (ParagraphMarker is not null && !inCell))
        {
            EnsureAnchorsWritten();
        }
        else
        {
            EndRunAtEmptyParagraph();
        }

        ParagraphInfo info = InfoOf(in _para);
        if (!(inCell ? _tables.WriteParagraphEnd(_buffer, info) : _writer.WriteParagraphEnd(_buffer, info)))
        {
            Stopped = true;
        }
    }

    // What the writer needs to know about the paragraph that it is about to write. A paragraph that a story split writes its later pieces
    // as a plain paragraph, except that the block style stays (MD-BLK-11).
    private ParagraphInfo InfoOf(in ParagraphContext paragraph)
    {
        BlockStyle block = BlockStyleOf(in paragraph);
        if (paragraph.KindSpent)
        {
            return new ParagraphInfo(0, Block: block);
        }

        ListItemMarker? marker = paragraph.MarkerSlot < 0 ? null : _markers![paragraph.MarkerSlot];
        return new ParagraphInfo(paragraph.HeadingLevel, marker, block);
    }

    // The heading level and the numbering come before the style name: a heading is a heading, and a list item is a list item (MD-BLK-11).
    private BlockStyle BlockStyleOf(in ParagraphContext paragraph)
    {
        if (paragraph.HeadingLevel > 0 || paragraph.MarkerSlot >= 0)
        {
            return BlockStyle.None;
        }

        return _styles.BlockClass(paragraph.Style) switch
        {
            StyleClass.Quote => BlockStyle.Quote,
            StyleClass.Code => BlockStyle.Code,
            _ => BlockStyle.None,
        };
    }

    // A paragraph with no output ends the quote unless it is a quote paragraph itself.
    // The paragraph of a text box that has not written its anchor yet is no break in the quote of the anchor paragraph.
    private void EndRunAtEmptyParagraph()
    {
        if (_storyTop > 0 && !_stories![_storyTop - 1].SplitDone)
        {
            return;
        }

        if (BlockStyleOf(in _para) == BlockStyle.None)
        {
            _writer.EndStyledRun();
        }
    }

    // Makes room in the buffer. Pieces of a long paragraph form one block, but a chain of merged paragraphs
    // that fills the buffer is written as a block of its own, and the chain goes on in a new block (MD-SPC-04).
    private bool Overflow(bool itemCapReached)
    {
        // The marker of an open check box leaves the buffer with this piece, so its glyph can no longer change it (MD-SPC-03).
        _checkboxItem = -1;

        // A label that leaves with this piece is written, and the items that stay move to new indexes.
        _para.LabelItem = -1;
        if (_probe)
        {
            ProbeBuffer();
            return true;
        }

        EnsureAnchorsWritten();
        if (!_para.NumberingResolved && _buffer.HasVisibleContent())
        {
            // The piece writes shown content, such as the text of held paragraphs, so it needs the block style and the marker.
            // White space and breaks alone leave the numbering pending.
            EnsureParagraph();
        }

        bool endsBlock = _mergesEarlierParagraphs;
        _mergesEarlierParagraphs = false;

        ParagraphInfo info = InfoOf(in _para);
        if (_tables.RoutesToCell
            ? _tables.WriteOverflowPiece(_buffer, info, itemCapReached, endsBlock)
            : _writer.WriteOverflowPiece(_buffer, info, itemCapReached, endsBlock))
        {
            return true;
        }

        Stopped = true;
        return false;
    }
}

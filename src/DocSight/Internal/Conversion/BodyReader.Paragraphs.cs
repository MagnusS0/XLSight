using System.Globalization;
using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Conversion;

// Paragraph start and end, and the accepted view of deleted paragraph marks (MD-SPC-04).
internal sealed partial class BodyReader
{
    private readonly PendingAnchors _pendingAnchors = new();
    private readonly List<string>? _chainFeatures;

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
        if (_recorder is not null)
        {
            FlushGlue();
        }

        _para.Begin(++_serialCounter);
        _tocOurs?.Clear();
        _tocAnydoc?.Clear();
        _insertions?.Clear();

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

        if (_pendingCheckbox >= 0)
        {
            EmitCheckbox(_pendingCheckbox == 1);
            _pendingCheckbox = -1;
        }
    }

    private void FinishParagraph()
    {
        EnsureParagraph();

        // A link of a field result ends with the paragraph. The result goes on in the next paragraph as plain text.
        if (_fieldLinkOpen)
        {
            CloseLink();
            _fieldLinkOpen = false;
            _fields.ClearLinkMarks();
        }

        _fields.Abandon(_para.Serial);

        if (_recorder is not null)
        {
            RecordParagraphDeviations();
        }

        if (_para.MarkDeleted && !Stopped)
        {
            _heldParagraphs = true;
            _heldDepth = _reader.Depth;
            _heldHeadingLevel = _para.HeadingLevel;
            _heldNumId = _para.DirectNumId;
            _heldLevel = _para.DirectLevel;
            _heldStyle = _para.Style;
            RecordChainMember();
            return;
        }

        RecordChainMember();
        _mergesEarlierParagraphs = false;
        WriteBufferedParagraph(_para.HeadingLevel);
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
            WriteBufferedParagraph(_heldHeadingLevel);
        }
    }

    private void WriteBufferedParagraph(int headingLevel)
    {
        if (_probe)
        {
            _buffer.Clear();
            return;
        }

        ReportMergedParagraphs(headingLevel);
        if (_buffer.AnchorCount > 0 && !_buffer.HasVisibleContent())
        {
            // An anchor of a paragraph with no visible content waits for the next paragraph (MD-LNK-04).
            _buffer.MoveAnchorsTo(_pendingAnchors);
        }

        if (_para.SplitDone && !_buffer.HasVisibleContent())
        {
            // A story split the paragraph and no text of its own is left: it writes nothing, not even an empty list item (MD-SPC-01).
            ReportItemWithoutText();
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

        if (_wrappedRows > 0 && _recorder is not null && _para.Visible)
        {
            _recorder.Added("MD-SPC-02", _buffer.Text);
        }

        ParagraphInfo info = InfoOf(in _para);
        if (!(inCell ? _tables.WriteParagraphEnd(_buffer, info) : _writer.WriteParagraphEnd(_buffer, info)))
        {
            Stopped = true;
        }
    }

    // Recorder only: a link of a merge chain named its bookmark when its paragraph was not code, and the chain ended in a code paragraph, which writes
    // no link. The anchor is written and nothing links to it (MD-LNK-04), so the sidecar says that DocSight has that many anchors more.
    private void ReportLinksOfCodeBlock(BlockStyle block)
    {
        if (_linksCounted > 0 && block == BlockStyle.Code)
        {
            _recorder?.Structure("MD-LNK-04", "anchors", _linksCounted);
        }

        _linksCounted = 0;
    }

    // What the writer needs to know about the paragraph that it is about to write. A paragraph that a story split writes its later pieces
    // as a plain paragraph, except that the block style stays (MD-BLK-11).
    private ParagraphInfo InfoOf(in ParagraphContext paragraph)
    {
        BlockStyle block = BlockStyleOf(in paragraph);
        bool notAnydocBlock = block != BlockStyle.None && _recorder is not null && paragraph.Style < 0;
        ReportLinksOfCodeBlock(block);
        if (paragraph.KindSpent)
        {
            return new ParagraphInfo(0, Block: block, NotAnydocBlock: notAnydocBlock);
        }

        ListItemMarker? marker = paragraph.MarkerSlot < 0 ? null : _markers![paragraph.MarkerSlot];
        return new ParagraphInfo(
            paragraph.HeadingLevel,
            marker,
            NotAnydocItem: marker is not null && _recorder is not null && !paragraph.AnydocItem,
            Block: block,
            NotAnydocBlock: notAnydocBlock);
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

    // A paragraph with no output ends the quote unless it is a quote paragraph itself. anydoc reads a paragraph that only the default style makes a quote as plain.
    // The paragraph of a text box that has not written its anchor yet is no break in the quote of the anchor paragraph: anydoc reads the box as a container of its own.
    private void EndRunAtEmptyParagraph()
    {
        if (_storyTop > 0 && !_stories![_storyTop - 1].SplitDone)
        {
            return;
        }

        BlockStyle block = BlockStyleOf(in _para);
        if (block == BlockStyle.None)
        {
            _writer.EndStyledRun();
        }
        else if (block == BlockStyle.Quote && _recorder is not null && _para.Style < 0)
        {
            _writer.NoteAnydocQuoteBreak();
        }
    }

    // Makes room in the buffer. Pieces of a long paragraph form one block, but a chain of merged paragraphs
    // that fills the buffer is written as a block of its own, and the chain goes on in a new block (MD-SPC-04).
    private bool Overflow(bool itemCapReached)
    {
        if (_probe)
        {
            _buffer.Clear();
            return true;
        }

        _insertions?.Clear();
        EnsureAnchorsWritten();
        bool endsBlock = _mergesEarlierParagraphs;
        if (endsBlock)
        {
            _mergesEarlierParagraphs = false;
            ReportMergedParagraphs(_para.HeadingLevel);
        }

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

    // The paragraph is a list item that anydoc does not read as one. Only the diagnostics path asks.
    private bool IsDefaultStyleItem => _recorder is not null && ParagraphMarker is not null && !_para.AnydocItem;

    private void RecordParagraphDeviations()
    {
        DeviationRecorder recorder = _recorder!;
        FlushGlue();
        if (!_para.Visible && _para.TocDropped)
        {
            // An entry that is only a page number vanishes, with the paragraph that anydoc writes for it (MD-SPC-07).
            recorder.Dropped("MD-SPC-07", Encoding.UTF8.GetBytes(_tocAnydoc!.ToString()));
        }

        // A paragraph in a table or in a note is not a block of anydoc's output, so its loss does not change a block count.
        bool inTable = _tables.Depth > 0 || _root != StoryRoot.Document;
        recorder.EndParagraph(_para.Visible, inTable ? null : FeatureOf(_para.HeadingLevel));
        ReportMarkerDeviation();
        if (!_para.Visible)
        {
            return;
        }

        ReportStoryDeviations(recorder, inTable);
        if (_para.TocDropped)
        {
            // The entry below names the whole paragraph, characters that DocSight adds included.
            _insertions!.Clear();
        }
        else
        {
            _insertions!.Report(_buffer.Text, recorder);
        }

        if (_para.BreakSplits > 0 && !inTable && _para.HeadingLevel == 0 && ParagraphMarker is null)
        {
            recorder.Structure("MD-BLK-08", "paragraphs", -_para.BreakSplits);
        }

        if (!inTable)
        {
            RecordDefaultStyleDeviations(recorder);
        }

        int style = _styles.EffectiveParagraphStyle(_para.Style);
        if (!inTable && style >= 0 && _styles[style].HeadingFromName && _para.DirectOutlineLevel >= 0 && _para.DirectOutlineLevel != _styles[style].HeadingLevel)
        {
            // anydoc lets a direct outlineLvl override a built-in heading style; DocSight does not (MD-BLK-01).
            string ours = FeatureOf(_para.HeadingLevel);
            string theirs = FeatureOf(_para.DirectOutlineLevel);
            if (!string.Equals(ours, theirs, StringComparison.Ordinal))
            {
                recorder.Structure("MD-BLK-01", ours, 1);
                recorder.Structure("MD-BLK-01", theirs, -1);
            }
        }

        RecordTocEntryHeading(recorder, inTable, style);

        if (_para.TocDropped)
        {
            // The page number of a table of contents entry is words that anydoc writes (MD-SPC-07).
            recorder.Replaced("MD-SPC-07", _tocAnydoc!.ToString().Trim(), _tocOurs!.ToString().Trim());
        }
    }

    // anydoc applies no default paragraph style, so what only that style gives a paragraph is missing in anydoc (MD-BLK-13).
    private void RecordDefaultStyleDeviations(DeviationRecorder recorder)
    {
        if (IsDefaultStyleItem)
        {
            // A list item that only the default style numbers is a paragraph there. The item counts of MD-LST-05 follow from the items
            // that anydoc finds, and a literal marker label is reported with the item.
            recorder.Structure("MD-BLK-13", "paragraphs", -1);
        }

        if (_para.Style < 0 && _para.DirectOutlineLevel < 0 && _para.HeadingLevel > 0)
        {
            // A heading from the default style is a paragraph there.
            recorder.Structure("MD-BLK-13", FeatureOf(_para.HeadingLevel), 1);
            recorder.Structure("MD-BLK-13", "paragraphs", -1);
        }
    }

    // anydoc reads the heading level of a table of contents entry from its style chain or a direct outlineLvl. DocSight writes body text (MD-BLK-01).
    private void RecordTocEntryHeading(DeviationRecorder recorder, bool inTable, int style)
    {
        if (inTable || style < 0 || !_styles[style].IsTocEntry)
        {
            return;
        }

        int anydocLevel = _para.DirectOutlineLevel >= 0 ? _para.DirectOutlineLevel : _styles[style].AnydocHeadingLevel;
        if (anydocLevel > 0)
        {
            recorder.Structure("MD-BLK-01", "paragraphs", 1);
            recorder.Structure("MD-BLK-01", FeatureOf(anydocLevel), -1);
        }
    }

    // anydoc writes each paragraph of a merged chain as a block. The sidecar says which blocks DocSight does not write (MD-SPC-04).
    private void RecordChainMember()
    {
        if (_chainFeatures is not null && _recorder is not null && _para.Visible && _tables.Depth == 0 && _root == StoryRoot.Document)
        {
            _chainFeatures.Add(FeatureOf(_para.HeadingLevel));
        }
    }

    private void ReportMergedParagraphs(int headingLevel)
    {
        if (_chainFeatures is null || _chainFeatures.Count == 0)
        {
            return;
        }

        var balance = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string feature in _chainFeatures)
        {
            balance[feature] = balance.GetValueOrDefault(feature) + 1;
        }

        string written = FeatureOf(headingLevel);
        balance[written] = balance.GetValueOrDefault(written) - 1;
        foreach ((string feature, int surplus) in balance)
        {
            if (surplus != 0)
            {
                _recorder!.Structure("MD-SPC-04", feature, -surplus);
            }
        }

        _chainFeatures.Clear();
    }

    private static string FeatureOf(int headingLevel) =>
        headingLevel == 0 ? "paragraphs" : string.Create(CultureInfo.InvariantCulture, $"h{Math.Min(headingLevel, 6)}");
}

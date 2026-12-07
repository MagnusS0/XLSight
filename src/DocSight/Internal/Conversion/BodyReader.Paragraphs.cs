using System.Globalization;
using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Markdown;

namespace DocSight.Internal.Conversion;

// Paragraph start and end, and the accepted view of deleted paragraph marks (MD-SPC-04).
internal sealed partial class BodyReader
{
    private readonly PendingAnchors _pendingAnchors = new();
    private readonly List<string>? _chainFeatures;

    // A serial number for each paragraph, so that a field knows in which paragraph it began.
    private int _paragraphSerial;

    // The paragraph mark of the current paragraph has a tracked deletion.
    private bool _markDeleted;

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
        _paragraphSerial++;
        _paragraphStyle = -1;
        _directOutlineLevel = -1;
        _paragraphResolved = false;
        _directNumId = -1;
        _directLevel = -1;
        _paragraphMarker = null;
        _headingLabel = null;
        _numberingResolved = false;
        _paragraphVisible = false;
        _markDeleted = false;
        _tocDropped = false;
        _tocOurs?.Clear();
        _tocAnydoc?.Clear();
        _insertions?.Clear();
        _breakRun = 0;
        _textBeforeBreaks = false;
        _breakSplits = 0;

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

        _fields.Abandon(_paragraphSerial);

        if (_recorder is not null)
        {
            RecordParagraphDeviations();
        }

        if (_markDeleted && !Stopped)
        {
            _heldParagraphs = true;
            _heldDepth = _reader.Depth;
            _heldHeadingLevel = _headingLevel;
            _heldNumId = _directNumId;
            _heldLevel = _directLevel;
            _heldStyle = _paragraphStyle;
            RecordChainMember();
            return;
        }

        RecordChainMember();
        _mergesEarlierParagraphs = false;
        WriteBufferedParagraph(_headingLevel);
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
        ReportMergedParagraphs(headingLevel);
        if (_buffer.AnchorCount > 0 && !_buffer.HasVisibleContent())
        {
            // An anchor of a paragraph with no visible content waits for the next paragraph (MD-LNK-04).
            _buffer.MoveAnchorsTo(_pendingAnchors);
        }

        bool inCell = _tables.RoutesToCell;

        // An empty list item keeps its marker (MD-LST-10). A cell writes no marker for it.
        if (_buffer.ItemCount == 0 && (_paragraphMarker is null || inCell))
        {
            return;
        }

        if (_wrappedRows > 0 && _recorder is not null && _paragraphVisible)
        {
            _recorder.Added("MD-SPC-02", _buffer.Text);
        }

        var info = new ParagraphInfo(headingLevel, _paragraphMarker);
        if (!(inCell ? _tables.WriteParagraphEnd(_buffer, info) : _writer.WriteParagraphEnd(_buffer, info)))
        {
            Stopped = true;
        }
    }

    // Makes room in the buffer. Pieces of a long paragraph form one block, but a chain of merged paragraphs
    // that fills the buffer is written as a block of its own, and the chain goes on in a new block (MD-SPC-04).
    private bool Overflow(bool itemCapReached)
    {
        _insertions?.Clear();
        bool endsBlock = _mergesEarlierParagraphs;
        if (endsBlock)
        {
            _mergesEarlierParagraphs = false;
            ReportMergedParagraphs(_headingLevel);
        }

        var info = new ParagraphInfo(_headingLevel, _paragraphMarker);
        if (_tables.RoutesToCell
            ? _tables.WriteOverflowPiece(_buffer, info, itemCapReached, endsBlock)
            : _writer.WriteOverflowPiece(_buffer, info, itemCapReached, endsBlock))
        {
            return true;
        }

        Stopped = true;
        return false;
    }

    private void RecordParagraphDeviations()
    {
        DeviationRecorder recorder = _recorder!;
        if (!_paragraphVisible && _tocDropped)
        {
            // An entry that is only a page number vanishes, with the paragraph that anydoc writes for it (MD-SPC-07).
            recorder.Dropped("MD-SPC-07", Encoding.UTF8.GetBytes(_tocAnydoc!.ToString()));
        }

        // A paragraph in a table is not a paragraph in anydoc's output, so its loss does not change a block count.
        bool inTable = _tables.Depth > 0;
        recorder.EndParagraph(_paragraphVisible, inTable ? null : FeatureOf(_headingLevel));
        ReportMarkerDeviation();
        if (!_paragraphVisible)
        {
            return;
        }

        if (_tocDropped)
        {
            // The entry below names the whole paragraph, characters that DocSight adds included.
            _insertions!.Clear();
        }
        else
        {
            _insertions!.Report(_buffer.Text, recorder);
        }

        if (_breakSplits > 0 && !inTable && _headingLevel == 0 && _paragraphMarker is null)
        {
            recorder.Structure("MD-BLK-08", "paragraphs", -_breakSplits);
        }

        if (!inTable && _paragraphStyle < 0 && _directOutlineLevel < 0 && _headingLevel > 0)
        {
            // anydoc applies no style to a paragraph without pStyle, so a heading from the default style is a paragraph there (MD-BLK-13).
            recorder.Structure("MD-BLK-13", FeatureOf(_headingLevel), 1);
            recorder.Structure("MD-BLK-13", "paragraphs", -1);
        }

        int style = _styles.EffectiveParagraphStyle(_paragraphStyle);
        if (!inTable && style >= 0 && _styles[style].HeadingFromName && _directOutlineLevel >= 0 && _directOutlineLevel != _styles[style].HeadingLevel)
        {
            // anydoc lets a direct outlineLvl override a built-in heading style; DocSight does not (MD-BLK-01).
            string ours = FeatureOf(_headingLevel);
            string theirs = FeatureOf(_directOutlineLevel);
            if (!string.Equals(ours, theirs, StringComparison.Ordinal))
            {
                recorder.Structure("MD-BLK-01", ours, 1);
                recorder.Structure("MD-BLK-01", theirs, -1);
            }
        }

        RecordTocEntryHeading(recorder, inTable, style);

        if (_tocDropped)
        {
            // The page number of a table of contents entry is words that anydoc writes (MD-SPC-07).
            recorder.Replaced("MD-SPC-07", _tocAnydoc!.ToString().Trim(), _tocOurs!.ToString().Trim());
        }
    }

    // anydoc reads the heading level of a table of contents entry from its style chain or a direct outlineLvl. DocSight writes body text (MD-BLK-01).
    private void RecordTocEntryHeading(DeviationRecorder recorder, bool inTable, int style)
    {
        if (inTable || style < 0 || !_styles[style].IsTocEntry)
        {
            return;
        }

        int anydocLevel = _directOutlineLevel >= 0 ? _directOutlineLevel : _styles[style].AnydocHeadingLevel;
        if (anydocLevel > 0)
        {
            recorder.Structure("MD-BLK-01", "paragraphs", 1);
            recorder.Structure("MD-BLK-01", FeatureOf(anydocLevel), -1);
        }
    }

    // anydoc writes each paragraph of a merged chain as a block. The sidecar says which blocks DocSight does not write (MD-SPC-04).
    private void RecordChainMember()
    {
        if (_chainFeatures is not null && _paragraphVisible && _tables.Depth == 0)
        {
            _chainFeatures.Add(FeatureOf(_headingLevel));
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

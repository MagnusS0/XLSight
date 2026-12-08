using System.Diagnostics;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;

namespace DocSight.Internal.Conversion;

// Stories: content that is read inside a paragraph and writes blocks of its own, such as a text box. The paragraph that holds
// the story is the anchor paragraph. The anchor text read so far waits in a stash. It is written, as a block of its own, when the story
// is about to write its first block, so a story that writes nothing does not split its anchor paragraph (MD-SPC-01).
internal sealed partial class BodyReader
{
    // An anchor paragraph that has at most this much text, items and link data when its story starts waits in the stash.
    // A larger anchor is written at the start of the story. Both limits count what the paragraph read, never the size of the paragraph buffer.
    internal const int DeferredAnchorBytes = 4096;
    private const int DeferredAnchorItems = 128;
    private const int DeferredAnchorAuxBytes = 8192;
    private const int StashItems = 256;

    // The open stories, created on first use. The anchor paragraph of frame i is in story i, and the content of frame i is story i + 1.
    private StoryFrame[]? _stories;

    // The number of open stories. It is also the story that is read: 0 is the body. A story selects the marker slot and the recorder scratch.
    private int _storyTop;

    // The number of open stories that are not shown.
    private int _hiddenStories;

    // The anchor text of frame i, created on first use.
    private InlineBuffer?[]? _stashes;

    // The recorder scratch of each story, created on first use. Only a conversion with a recorder has it.
    private RecorderScratch?[]? _scratches;

    // One bit for each story: the drawing that is open in that story holds a text box. A drawing clears its bit when it starts. The reader checks it
    // when the drawing ends, to leave out the picture of a drawing that holds a text box (MD-SPC-11).
    private int _sawTextBox;

    /// <summary>Gets a value indicating whether the drawing that is open in the current story holds a text box.</summary>
    internal bool SawTextBox => (_sawTextBox & (1 << _storyTop)) != 0;

    /// <summary>Gets the number of open stories. The body is not counted.</summary>
    internal int StoryDepth => _storyTop;

    private void ResetStories()
    {
        _storyTop = 0;
        _hiddenStories = 0;
        _sawTextBox = 0;
        if (_scratches is not null)
        {
            UseScratch(BodyStory);
        }
    }

    private void DisposeStashes()
    {
        if (_stashes is null)
        {
            return;
        }

        foreach (InlineBuffer? stash in _stashes)
        {
            stash?.Dispose();
        }

        _stashes = null;
    }

    // Points the recorder scratch fields at the set of a story.
    private void UseScratch(int story)
    {
        RecorderScratch scratch = _scratches![story] ??= new RecorderScratch();
        _insertions = scratch.Insertions;
        _checkboxGlyph = scratch.CheckboxGlyph;
        _snippet = scratch.Snippet;
    }

    // Tests whether the story of a drawing is shown, from the state of the anchor paragraph and run (2.4 of the design). This is not
    // Accepts: a field instruction, a page number of a table of contents, a table of contents and a check box control do not hide a story.
    // Evaluating it resolves the anchor paragraph, so the anchor steps its list counter before the paragraphs of the story do.
    private bool AnchorShown(out string? rule)
    {
        EnsureRun();
        if (_hiddenStories > 0)
        {
            rule = SuppressedRule();
            return false;
        }

        if (_run.Value.IsHidden)
        {
            rule = "MD-DOC-05";
            return false;
        }

        if (_deletedRows > 0)
        {
            rule = "MD-SPC-04";
            return false;
        }

        rule = null;
        return true;
    }

    // How a paragraph that has a story differs from anydoc.
    private void ReportStoryDeviations(DeviationRecorder recorder, bool inTable)
    {
        if (_para.EmptyBoxSplit && !inTable && _buffer.HasVisibleContent())
        {
            // The text before an empty text box is already a block, so the text after it is one more block than in anydoc (MD-SPC-01).
            recorder.Structure("MD-SPC-01", "paragraphs", 1);
        }
    }

    // anydoc writes a list item that holds the blocks of the story. DocSight writes the blocks and no item (MD-LST-10).
    private void ReportItemWithoutText()
    {
        ListItemMarker? marker = ParagraphMarker;
        if (_recorder is null || marker is null || !_para.AnydocItem || _para.KindSpent || _tables.RoutesToCell)
        {
            return;
        }

        _recorder.Structure("MD-LST-10", marker.IsOrdered ? "list_items_ordered" : "list_items_unordered", -1);
    }

    // The rule that hides the outermost story that is not shown.
    private string SuppressedRule()
    {
        for (int i = 0; i < _storyTop; i++)
        {
            if (_stories![i].State == StoryState.Suppressed)
            {
                return _stories[i].SuppressRule!;
            }
        }

        return string.Empty;
    }

    // Starts a story at the current element, which becomes a container of blocks.
    private Mode EnterStory()
    {
        int depth = _reader.Depth;
        bool shown = AnchorShown(out string? rule);
        BeginAttachedBlocks(shown, rule, depth);
        _depthFlags[depth] |= FlagContainer | FlagStory;
        return Mode.Blocks;
    }

    // Pushes a story frame for blocks that are written in the middle of the open paragraph. The caller has decided whether the blocks are shown
    // (a drawing: AnchorShown; an equation: IsShown) and passes the result with the rule that hides them. The story reads in a state of its own:
    // see the table of story state in the design (2.3). Returns the index of the frame for EndAttachedBlocks.
    private int BeginAttachedBlocks(bool shown, string? rule, int depth = -1)
    {
        if (_storyTop == MaxStoryDepth)
        {
            throw new DocSightException(DocSightErrorKind.LimitExceeded, "Stories nest deeper than the story limit.");
        }

        Debug.Assert(!_heldParagraphs, "A paragraph is open at the start of a story, so no paragraph is held.");

        // The blocks of the story come between the text before the story and the text after it, so a placeholder pair cannot span the story.
        // The text after the story opens a new pair.
        ClosePlaceholderMarker();
        _stories ??= new StoryFrame[MaxStoryDepth];
        ref StoryFrame frame = ref _stories[_storyTop];
        frame = new StoryFrame
        {
            Depth = depth,
            State = shown ? StoryState.Shown : StoryState.Suppressed,
            SuppressRule = rule,
            Paragraph = _para,
            Run = _run,
            Fields = _fields.PushStory(),
            CheckboxDepth = _checkboxDepth,
            RubyBaseDepth = _rubyBaseDepth,
            FieldLinkOpen = _fieldLinkOpen,
        };
        ClearStoryBarrierState();

        bool deferred = CanDeferAnchor();
        int index = _storyTop++;
        if (_scratches is not null)
        {
            UseScratch(_storyTop);
        }

        if (deferred)
        {
            _stashes ??= new InlineBuffer?[MaxStoryDepth];
            InlineBuffer stash = _stashes[index] ??= new InlineBuffer(DeferredAnchorBytes, StashItems);
            _buffer.MoveTo(stash);
            frame.SplitPending = true;
        }
        else
        {
            frame.EagerSplit = true;
            SplitAnchor(ref frame, _buffer);

            // Writing the anchor of this story is not a block of the story itself.
            frame.WroteBlock = false;
        }

        if (!shown)
        {
            _hiddenStories++;
        }

        return index;
    }

    // The state that a story starts with, and that the anchor paragraph keeps in its frame (2.3 of the design).
    private void ClearStoryBarrierState()
    {
        _checkboxDepth = 0;
        _rubyBaseDepth = 0;
        _fieldLinkOpen = false;
        _pendingCheckbox = -1;
        _cellPending = false;
        _cellCovered = false;
    }

    // The anchor text may wait in the stash when the paragraph is small, and it is not the end of a chain of merged paragraphs.
    // The counts depend on the document, so the split does not depend on the size of the paragraph buffer (MD-ORD-03).
    private bool CanDeferAnchor() =>
        !_mergesEarlierParagraphs
        && _buffer.TotalTextBytes <= DeferredAnchorBytes
        && _buffer.TotalItemAppends <= DeferredAnchorItems
        && _buffer.TotalAuxBytes <= DeferredAnchorAuxBytes;

    // Ends the story at the current element. The order matters: the held paragraphs of the story are written while the paragraph of
    // the story is still the current one, so that resolving their numbering cannot change the anchor paragraph.
    private void LeaveStory(int depth)
    {
        Debug.Assert(_storyTop > 0 && _stories![_storyTop - 1].Depth == depth, "The end of a story matches its start.");
        EndAttachedBlocks(_storyTop - 1);
    }

    // Pops the frame at the given index.
    private void EndAttachedBlocks(int index)
    {
        ref StoryFrame frame = ref _stories![index];

        FlushHeldParagraphs();
        _pendingAnchors.Clear();
        _fields.PopStory(frame.Fields);
        _checkboxDepth = frame.CheckboxDepth;
        _rubyBaseDepth = frame.RubyBaseDepth;
        _fieldLinkOpen = frame.FieldLinkOpen;
        if (frame.LinkEndedBySplit)
        {
            _fieldLinkOpen = false;
            _fields.ClearLinkMarks();
        }

        _pendingCheckbox = -1;
        _cellPending = false;
        _cellCovered = false;
        _para = frame.Paragraph;
        _run = frame.Run;

        // After a split the stash is empty or holds only white space and anchors. Without a split it holds the whole anchor text.
        // A story that wrote an anchor of its own at its start left nothing in the stash, and the buffer starts empty.
        InlineBuffer? stash = _stashes?[index];
        if (stash is not null)
        {
            stash.MoveTo(_buffer);
        }
        else
        {
            _buffer.Clear();
        }

        if (frame.SplitDone && !_probe)
        {
            _writer.BreakListAtStory();
        }

        // anydoc keeps the anchor paragraph whole around a story that writes nothing, and DocSight has already written its first part.
        _para.EmptyBoxSplit |= frame.EagerSplit && !frame.WroteBlock && _para.KindSpent;

        if (frame.State == StoryState.Suppressed)
        {
            _hiddenStories--;
        }

        _storyTop--;
        if (_scratches is not null)
        {
            UseScratch(_storyTop);
        }
    }

    // Writes the anchor text of every open story that still waits, outermost first. A block is about to start in the current story.
    private void EnsureAnchorsWritten()
    {
        for (int i = 0; i < _storyTop; i++)
        {
            _stories![i].WroteBlock = true;
            if (_stories[i].SplitPending)
            {
                SplitAnchor(ref _stories[i], _stashes![i]!);
            }
        }
    }

    // Writes the anchor text of a story as a block of its own, with the kind of the anchor paragraph when the paragraph has not yet
    // started a block. Unlike an overflow piece, this writes every item and ends the block.
    private void SplitAnchor(ref StoryFrame frame, InlineBuffer source)
    {
        frame.SplitPending = false;
        frame.SplitDone = true;
        frame.Paragraph.SplitDone = true;
        bool fromBuffer = ReferenceEquals(source, _buffer);
        ParagraphInfo info = InfoOf(in frame.Paragraph);
        if (fromBuffer && _mergesEarlierParagraphs)
        {
            _mergesEarlierParagraphs = false;
            ReportMergedParagraphs(info.HeadingLevel);
        }

        if (source.HasVisibleContent())
        {
            if (source.LinkOpen)
            {
                // A link cannot span blocks, so it ends here. The text after the story is plain text.
                MarkLinkTarget(source, in frame.Paragraph);
                while (!source.AppendLinkEnd())
                {
                    Debug.Assert(fromBuffer, "The stash holds fewer items than its capacity.");
                    if (!fromBuffer || !Overflow(itemCapReached: true))
                    {
                        return;
                    }
                }

                frame.LinkEndedBySplit = true;
            }

            if (fromBuffer && _hiddenStories == 0)
            {
                // This block belongs to the story of an outer anchor, whose own text comes first.
                EnsureAnchorsWritten();
            }

            if (!(_tables.RoutesToCell ? _tables.WriteParagraphEnd(source, info) : _writer.WriteParagraphEnd(source, info)))
            {
                Stopped = true;
            }

            frame.Paragraph.KindSpent = true;
        }
        else if (fromBuffer)
        {
            // The text is read again from the buffer, which the story clears. Only the anchors survive: they go to the first block of the story.
            source.MoveAnchorsTo(_pendingAnchors);
        }

        // The blocks of the story do not continue a list around them, also when the anchor wrote nothing.
        if (!_probe)
        {
            _writer.BreakListAtStory();
        }

        _recorder?.EndSpan();
    }
}

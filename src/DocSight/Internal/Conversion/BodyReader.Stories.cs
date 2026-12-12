using System.Diagnostics;
using DocSight.Internal.Markdown;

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

    // The number of open stories. It is also the story that is read: 0 is the body. A story selects the marker slot.
    private int _storyTop;

    // The number of open stories that are not shown.
    private int _hiddenStories;

    // The anchor text of frame i, created on first use.
    private InlineBuffer?[]? _stashes;

    // One bit for each story: the drawing that is open in that story holds a text box. A drawing clears its bit when it starts. The reader checks it
    // when the drawing ends, to leave out the picture of a drawing that holds a text box (MD-SPC-11).
    private int _sawTextBox;

    /// <summary>Gets a value indicating whether the drawing that is open in the current story holds a text box.</summary>
    internal bool SawTextBox => (_sawTextBox & (1 << _storyTop)) != 0;

    private void ResetStories()
    {
        _storyTop = 0;
        _hiddenStories = 0;
        _sawTextBox = 0;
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

    // True while a visibility check resolves the style of the paragraph and the run but must not resolve the numbering, because that would step
    // the list counters. Counters step in output order: a story that comes before the text of its anchor paragraph numbers first.
    private bool _deferNumbering;

    // Tests whether the story of a drawing, a drawing part or a note reference is shown, from the state of the anchor paragraph and run.
    // The check leaves the numbering of the anchor paragraph unresolved. EnsureParagraph resolves it when the paragraph writes content, or at its end.
    private bool AnchorShown()
    {
        _deferNumbering = true;
        try
        {
            return !IsSuppressed(Suppression.Anchor);
        }
        finally
        {
            _deferNumbering = false;
        }
    }

    // Starts a story at the current element, which becomes a container of blocks.
    private Mode EnterStory()
    {
        int depth = _reader.Depth;
        BeginAttachedBlocks(AnchorShown(), depth);
        _depthFlags[depth] |= FlagContainer | FlagStory;
        return Mode.Blocks;
    }

    // Pushes a story frame for blocks that are written in the middle of the open paragraph. The caller has decided whether the blocks are shown
    // (a drawing: AnchorShown; an equation: IsShown) and passes the result. The story reads in a state of its own.
    // Returns the index of the frame for EndAttachedBlocks.
    private int BeginAttachedBlocks(bool shown, int depth = -1)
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
            Suppressed = !shown,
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

        if (deferred)
        {
            _stashes ??= new InlineBuffer?[MaxStoryDepth];
            InlineBuffer stash = _stashes[index] ??= new InlineBuffer(DeferredAnchorBytes, StashItems);
            _buffer.MoveTo(stash);
            frame.SplitPending = true;
        }
        else
        {
            SplitAnchor(ref frame, _buffer);
        }

        if (!shown)
        {
            _hiddenStories++;
        }

        return index;
    }

    // The state that a story starts with, and that the anchor paragraph keeps in its frame.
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

        if (frame.Suppressed)
        {
            _hiddenStories--;
        }

        _storyTop--;
    }

    // Writes the anchor text of every open story that still waits, outermost first. A block is about to start in the current story.
    private void EnsureAnchorsWritten()
    {
        for (int i = 0; i < _storyTop; i++)
        {
            if (_stories![i].SplitPending)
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
        if (fromBuffer)
        {
            _mergesEarlierParagraphs = false;
        }

        if (_probe)
        {
            // A probe writes no block. An empty link before the story still makes the note visible (MD-NOTE-02).
            _probeContent |= source.HasVisibleContent();
        }
        else if (WritesMoreThanLabel(source, in frame.Paragraph))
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

            if (fromBuffer && !IsSuppressed(Suppression.HiddenStory))
            {
                // This block belongs to the story of an outer anchor, whose own text comes first.
                EnsureAnchorsWritten();
            }

            if (!(_tables.RoutesToCell ? _tables.WriteParagraphEnd(source, info) : _writer.WriteParagraphEnd(source, info)))
            {
                Stopped = true;
            }

            frame.Paragraph.KindSpent = true;
            frame.Paragraph.LabelItem = -1;
        }
        else if (fromBuffer)
        {
            // The text is read again from the buffer, which the story clears. Only the anchors survive: they go to the first block of the story.
            source.MoveAnchorsTo(_pendingAnchors);
            frame.Paragraph.LabelItem = -1;
        }

        // The blocks of the story do not continue a list around them, also when the anchor wrote nothing.
        if (!_probe)
        {
            _writer.BreakListAtStory();
        }
    }
}

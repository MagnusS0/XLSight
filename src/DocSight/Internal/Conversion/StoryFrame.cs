using System.Runtime.InteropServices;

namespace DocSight.Internal.Conversion;

/// <summary>
/// What <see cref="BodyReader"/> saves when a story starts inside a paragraph, and restores when the story ends. The anchor
/// paragraph is the paragraph that holds the story, such as the paragraph with a text box in it.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal struct StoryFrame
{
    /// <summary>The element depth of the element that starts the story.</summary>
    public int Depth;

    /// <summary>Whether the story is shown.</summary>
    public StoryState State;

    /// <summary>The contract rule that hides the story, when <see cref="State"/> is <see cref="StoryState.Suppressed"/>.</summary>
    public string? SuppressRule;

    /// <summary>The text of the anchor paragraph read so far waits in the stash, and the story has not written a block yet.</summary>
    public bool SplitPending;

    /// <summary>The anchor text was too long to wait, so it was written when the story started.</summary>
    public bool EagerSplit;

    /// <summary>The story wrote a block.</summary>
    public bool WroteBlock;

    /// <summary>The story wrote a block, so the anchor paragraph was split and the Markdown list that is open must end with the story.</summary>
    public bool SplitDone;

    /// <summary>The split ended a link of the anchor paragraph, so the field that opened it has no link to close.</summary>
    public bool LinkEndedBySplit;

    /// <summary>The anchor paragraph.</summary>
    public ParagraphContext Paragraph;

    /// <summary>The run that holds the story.</summary>
    public RunContext Run;

    /// <summary>The field stack of the anchor paragraph.</summary>
    public FieldStack.Mark Fields;

    /// <summary>The depth counters of the anchor paragraph. They are zero inside the story.</summary>
    public int TocDepth, PageRefDepth, CheckboxDepth, RubyBaseDepth;

    /// <summary>A link that a field opened is open in the anchor paragraph. The story starts with no such link.</summary>
    public bool FieldLinkOpen;
}

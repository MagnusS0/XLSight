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

    /// <summary>The anchor of the story is not shown, so the story is read and none of its text is written.</summary>
    public bool Suppressed;

    /// <summary>
    /// The anchor paragraph is split: its text read so far is written, and the Markdown list that is open must end with the story. Until the
    /// split, that text waits in the stash.
    /// </summary>
    public bool SplitDone;

    /// <summary>The split ended a link of the anchor paragraph, so the field that opened it has no link to close.</summary>
    public bool LinkEndedBySplit;

    public ParagraphContext Paragraph;

    /// <summary>The run that holds the story.</summary>
    public RunContext Run;

    /// <summary>The field stack of the anchor paragraph.</summary>
    public FieldStack.Mark Fields;

    /// <summary>The depth counters of the anchor paragraph. They are zero inside the story.</summary>
    public int CheckboxDepth, RubyBaseDepth;

    /// <summary>A link that a field opened is open in the anchor paragraph. The story starts with no such link.</summary>
    public bool FieldLinkOpen;
}

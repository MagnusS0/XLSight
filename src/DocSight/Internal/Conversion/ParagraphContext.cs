using System.Runtime.InteropServices;
using DocSight.Internal.Styles;

namespace DocSight.Internal.Conversion;

/// <summary>
/// The state of the paragraph that <see cref="BodyReader"/> reads. It is one value so that a story that starts inside
/// a paragraph can save the paragraph and restore it when the story ends. A field that belongs to a paragraph
/// but is not in this struct is not saved, so every new per-paragraph field goes here.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal struct ParagraphContext
{
    /// <summary>The serial number of the paragraph, from a counter that only grows. A field uses it to find the paragraph where it began.</summary>
    public int Serial;

    /// <summary>The index of the style from <c>w:pStyle</c>, or -1.</summary>
    public int Style;

    /// <summary>The heading level that a direct <c>w:outlineLvl</c> gives, or -1.</summary>
    public int DirectOutlineLevel;

    /// <summary>The <c>numId</c> and <c>ilvl</c> of the paragraph's own <c>numPr</c>. -1 means that the paragraph does not say.</summary>
    public int DirectNumId, DirectLevel;

    /// <summary>The heading level, 0 for a body paragraph. It is valid once <see cref="Resolved"/> is set.</summary>
    public int HeadingLevel;

    /// <summary>The run properties that the paragraph style gives. They are valid once <see cref="Resolved"/> is set.</summary>
    public RunToggles Base;

    /// <summary>The style and the numbering of the paragraph are resolved.</summary>
    public bool Resolved;

    /// <summary>The numbering is resolved. It steps the list counters, so it happens once for each paragraph.</summary>
    public bool NumberingResolved;

    /// <summary>A placeholder start marker is in the paragraph buffer and its end marker is not (MD-SPC-02).</summary>
    public bool PlaceholderOpen;

    /// <summary>The paragraph mark has a tracked deletion.</summary>
    public bool MarkDeleted;

    /// <summary>The slot in the marker table of the paragraph's list marker, or -1. A heading has a label and no marker.</summary>
    public sbyte MarkerSlot;

    /// <summary>The slot in the marker table of the label that a numbered heading still has to write, or -1.</summary>
    public sbyte LabelSlot;

    /// <summary>The paragraph has already written a block with its kind (heading level or list marker), so its later pieces are ordinary paragraphs.</summary>
    public bool KindSpent;

    /// <summary>A story inside the paragraph wrote a block, so the paragraph was split. It writes nothing when it has no visible text of its own.</summary>
    public bool SplitDone;

    /// <summary>
    /// Recorder state: a story split the paragraph at the start of the story, because the anchor text was too long to wait, and then wrote
    /// no block. anydoc keeps the paragraph whole (MD-SPC-01).
    /// </summary>
    public bool EmptyBoxSplit;

    /// <summary>Recorder state: anydoc also reads the paragraph as a list item. A paragraph that only DocSight numbers, from a default style, is not one there.</summary>
    public bool AnydocItem;

    /// <summary>Recorder state: the paragraph has visible text.</summary>
    public bool Visible;

    /// <summary>Recorder state: hard breaks since the last text, whether text came before them, and the splits they cause in anydoc.</summary>
    public int BreakRun, BreakSplits;

    /// <summary>Recorder state: the letters and digits at the end of the alt text that was written last, for the entry about the space that follows it (MD-LNK-05).</summary>
    public string? AltTail;

    /// <summary>Recorder state: the word of anydoc that ends at the end of the buffer, and the words that DocSight writes instead, while the word holds a space (MD-LNK-05).</summary>
    public string? GlueGlued, GlueSpaced;

    /// <summary>Recorder state: the text at the end of the buffer was added by DocSight in place of text that anydoc drops, so it does not end the word of anydoc.</summary>
    public bool GlueAddedAtEnd;

    /// <summary>Recorder state: whether text came before the hard breaks.</summary>
    public bool TextBeforeBreaks;

    /// <summary>Recorder state: what the sidecar needs to compare the marker of the paragraph with the marker that anydoc writes.</summary>
    public MarkerReport? MarkerReport;

    /// <summary>Sets the state of a reader that has not met a paragraph.</summary>
    public void Reset()
    {
        this = default;
        Style = -1;
        DirectOutlineLevel = -1;
        DirectNumId = -1;
        DirectLevel = -1;
        MarkerSlot = -1;
        LabelSlot = -1;
    }

    /// <summary>
    /// Starts the next paragraph. The values that the paragraph resolves later (<see cref="Base"/>, <see cref="HeadingLevel"/>)
    /// and the marker report, which the paragraph end clears, stay as they are.
    /// </summary>
    /// <param name="serial">The serial number of the new paragraph.</param>
    public void Begin(int serial)
    {
        Serial = serial;
        Style = -1;
        DirectOutlineLevel = -1;
        Resolved = false;
        DirectNumId = -1;
        DirectLevel = -1;
        MarkerSlot = -1;
        LabelSlot = -1;
        NumberingResolved = false;
        Visible = false;
        MarkDeleted = false;
        PlaceholderOpen = false;
        KindSpent = false;
        SplitDone = false;
        EmptyBoxSplit = false;
        AnydocItem = false;
        BreakRun = 0;
        TextBeforeBreaks = false;
        BreakSplits = 0;
        AltTail = null;
        GlueGlued = null;
        GlueSpaced = null;
        GlueAddedAtEnd = false;
    }
}


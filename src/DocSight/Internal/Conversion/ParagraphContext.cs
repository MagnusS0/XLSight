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

    public int Style;

    /// <summary>The heading level that a direct <c>w:outlineLvl</c> gives, or -1.</summary>
    public int DirectOutlineLevel;

    /// <summary>The <c>numId</c> and <c>ilvl</c> of the paragraph's own <c>numPr</c>. -1 means that the paragraph does not say.</summary>
    public int DirectNumId, DirectLevel;

    /// <summary>The heading level, 0 for a body paragraph. It is valid once <see cref="StyleResolved"/> is set.</summary>
    public int HeadingLevel;

    /// <summary>The run properties that the paragraph style gives. They are valid once <see cref="StyleResolved"/> is set.</summary>
    public RunToggles Base;

    /// <summary>The paragraph style, the base run toggles and the heading level are resolved.</summary>
    public bool StyleResolved;

    /// <summary>
    /// The numbering and the pending check box are handled. Numbering steps the list counters, so it happens once for each paragraph.
    /// The flag is set before the numbering resolves, so that a call made while it resolves does not resolve it again.
    /// </summary>
    public bool NumberingResolved;

    /// <summary>A placeholder start marker is in the paragraph buffer and its end marker is not (MD-SPC-02).</summary>
    public bool PlaceholderOpen;

    public bool MarkDeleted;

    /// <summary>The slot in the marker table of the paragraph's list marker, or -1. A heading has a label and no marker.</summary>
    public sbyte MarkerSlot;

    /// <summary>The slot in the marker table of the label that a numbered heading still has to write, or -1.</summary>
    public sbyte LabelSlot;

    /// <summary>
    /// The paragraph buffer item that holds the heading label when the label was written before a link, or -1. The link can still turn out
    /// to write nothing, and then the label alone must not make the heading visible (MD-BLK-04).
    /// </summary>
    public int LabelItem;

    /// <summary>
    /// The state of the check box of a block-level content control that this paragraph starts: 1 checked, 0 unchecked, -1 none. The box
    /// waits until the paragraph is resolved, so that a numbered heading can write its label first (MD-SPC-03, MD-BLK-04).
    /// </summary>
    public sbyte PendingCheckbox;

    /// <summary>The paragraph has already written a block with its kind (heading level or list marker), so its later pieces are ordinary paragraphs.</summary>
    public bool KindSpent;

    /// <summary>A story inside the paragraph wrote a block, so the paragraph was split. It writes nothing when it has no visible text of its own.</summary>
    public bool SplitDone;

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
        LabelItem = -1;
        PendingCheckbox = -1;
    }

    /// <summary>
    /// Starts the next paragraph. The values that the paragraph resolves later (<see cref="Base"/>, <see cref="HeadingLevel"/>)
    /// stay as they are.
    /// </summary>
    /// <param name="serial">The serial number of the new paragraph.</param>
    public void Begin(int serial)
    {
        (RunToggles style, int heading) = (Base, HeadingLevel);
        Reset();
        (Serial, Base, HeadingLevel) = (serial, style, heading);
    }
}


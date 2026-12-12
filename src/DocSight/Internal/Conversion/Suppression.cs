namespace DocSight.Internal.Conversion;

/// <summary>
/// The reasons why content at the current position is not shown, and the named sets of reasons that each kind of content obeys.
/// </summary>
/// <remarks>
/// <para>
/// The single reasons are states of the reader. <c>BodyReader.Suppressed</c> reports which of them hold. A call site passes one of the
/// named sets and asks whether any reason in the set holds.
/// </para>
/// <para>
/// The sets differ on purpose. Run properties apply only to content that a run holds. A story keeps the field and the check box control of its
/// anchor out of its own content. The check box of a form field is itself in the top field instruction.
/// </para>
/// </remarks>
[Flags]
internal enum Suppression : byte
{
    /// <summary>No reason.</summary>
    None = 0,

    /// <summary>The reader is in a text box whose anchor is not shown, so nothing in the story is shown (MD-SPC-01).</summary>
    HiddenStory = 1,

    /// <summary>The current run is hidden (<c>w:vanish</c> or <c>w:specVanish</c>, MD-DOC-05).</summary>
    HiddenRun = 2,

    /// <summary>The reader is in a deleted table row (MD-SPC-04).</summary>
    DeletedRow = 4,

    /// <summary>The reader is in a check box content control, which writes its own state in place of its glyph (MD-SPC-03).</summary>
    Checkbox = 8,

    /// <summary>The reader is in the instruction of a field, which is not text (MD-SPC-05).</summary>
    Instruction = 16,

    /// <summary>
    /// The reader is in the instruction of a field below the innermost field. The innermost instruction holds the <c>w:ffData</c> of a form-field
    /// check box, so that instruction does not hide the box (MD-SPC-03).
    /// </summary>
    InstructionBelowTop = 32,

    /// <summary>The content of a run: text, alt text, an inline image or equation (MD-DOC-05, MD-SPC-03, MD-SPC-04, MD-SPC-05).</summary>
    Text = HiddenStory | HiddenRun | DeletedRow | Checkbox | Instruction,

    /// <summary>
    /// Content that no run holds, so the properties of a run cannot hide it: a link, a bookmark anchor, a check box content control and a
    /// block-level equation.
    /// </summary>
    Container = HiddenStory | DeletedRow | Checkbox | Instruction,

    /// <summary>
    /// The anchor of a text box story, of a chart or SmartArt part and of a note reference. A field instruction and a check box control around
    /// the anchor do not hide it (MD-SPC-01, MD-NOTE-01).
    /// </summary>
    Anchor = HiddenStory | HiddenRun | DeletedRow,

    /// <summary>A form-field check box (<c>w:ffData/w:checkBox</c>, MD-SPC-03).</summary>
    LegacyCheckbox = HiddenStory | HiddenRun | DeletedRow | Checkbox | InstructionBelowTop,
}

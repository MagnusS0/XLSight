using System.Runtime.InteropServices;
using DocSight.Internal.Package;

namespace DocSight.Internal.Styles;

/// <summary>
/// One style of a <see cref="StyleTable"/>. The <c>Own</c> fields hold what the style itself
/// says. The other fields hold the value after the link step, which folds in the <c>basedOn</c> chain.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal struct StyleRecord : IIdRecord
{
    /// <summary>The value of <see cref="OwnNumId"/> and <see cref="NumId"/> when no <c>numId</c> is specified.</summary>
    public const int NoNumId = -1;

    /// <summary>The value of <see cref="OwnIlvl"/> and <see cref="Ilvl"/> when no <c>ilvl</c> is specified.</summary>
    public const sbyte NoIlvl = -1;

    /// <summary>The <see cref="OwnOutline"/> value for an explicit <c>outlineLvl</c> of 9 or more, which means body text.</summary>
    public const sbyte OutlineBodyText = -1;

    /// <summary>The offset of the style id in the table arena.</summary>
    public int IdStart;

    /// <summary>The length of the style id in bytes.</summary>
    public byte IdLength;

    /// <summary>The offset of the <c>basedOn</c> id in the table arena.</summary>
    public int BasedOnStart;

    /// <summary>The length of the <c>basedOn</c> id in bytes. Zero when the style has none.</summary>
    public byte BasedOnLength;

    /// <summary>The style type.</summary>
    public StyleKind Kind;

    /// <summary>Whether the style has <c>w:default</c> set.</summary>
    public bool IsDefault;

    /// <summary>The toggles that this style sets to true.</summary>
    public RunToggles OwnToggles;

    /// <summary>What the style name designates: heading, title, quote, code or nothing.</summary>
    public StyleClass OwnNameClass;

    /// <summary>The heading level 1 to 9 when <see cref="OwnNameClass"/> is a heading or the title, otherwise 0.</summary>
    public byte OwnNameLevel;

    /// <summary>
    /// The level that anydoc reads from the style name: <see cref="OwnNameLevel"/>, or the number of a <c>heading N</c> name
    /// that is not a built-in heading, such as <c>Heading 11</c>. Zero when the name gives none. Only the deviation sidecar uses it.
    /// </summary>
    public byte OwnAnydocNameLevel;

    /// <summary>The style's <c>outlineLvl</c> as a heading level 1 to 9, <see cref="OutlineBodyText"/>, or 0 when unspecified.</summary>
    public sbyte OwnOutline;

    /// <summary>The <c>numId</c> of the style's <c>numPr</c>, or <see cref="NoNumId"/>.</summary>
    public int OwnNumId;

    /// <summary>The <c>ilvl</c> of the style's <c>numPr</c>, or <see cref="NoIlvl"/>.</summary>
    public sbyte OwnIlvl;

    /// <summary>The index of the <c>basedOn</c> style, or -1 when there is none or it does not exist. Set by the link step.</summary>
    public int BasedOn;

    /// <summary>The toggles that the style chain contributes: the XOR of <see cref="OwnToggles"/> along the chain.</summary>
    public RunToggles Parity;

    /// <summary>The heading level 1 to 9 that the chain gives, or 0 for no heading.</summary>
    public byte HeadingLevel;

    /// <summary>
    /// Whether the heading level comes from a style name (<c>heading N</c> or <c>Title</c>) and not from
    /// <c>outlineLvl</c>. A direct <c>outlineLvl</c> on a paragraph does not override such a level (MD-BLK-01).
    /// </summary>
    public bool HeadingFromName;

    /// <summary>The meaning of the style. A table of contents entry style is never a heading. Otherwise a heading wins over a quote or code style.</summary>
    public StyleClass Class;

    /// <summary>The first <c>numId</c> along the chain, or <see cref="NoNumId"/>. Zero means that numbering is switched off.</summary>
    public int NumId;

    /// <summary>
    /// The first <c>ilvl</c> along the chain, or <see cref="NoIlvl"/>. The contract ignores a style-level
    /// <c>ilvl</c> (MD-LST-13), so the numbering step uses this only as raw input.
    /// </summary>
    public sbyte Ilvl;

    /// <summary>Whether the style is a built-in table of contents entry style (MD-BLK-01). Such a style is never a heading, whatever its chain gives.</summary>
    public bool IsTocEntry;

    /// <summary>
    /// For a table of contents entry style, the heading level 1 to 255 that anydoc reads from the chain, or 0 for none.
    /// DocSight writes the paragraph as body text, so the sidecar uses this value to report the heading that anydoc writes.
    /// </summary>
    public byte AnydocHeadingLevel;

    /// <summary>Whether the chain ended early because of a cycle or because it was longer than the chain limit.</summary>
    public bool IsChainCut;

    readonly int IIdRecord.IdStart => IdStart;

    readonly int IIdRecord.IdLength => IdLength;
}

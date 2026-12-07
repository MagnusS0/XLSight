using System.Runtime.InteropServices;

namespace DocSight.Internal.Styles;

/// <summary>The toggle properties of a run after style resolution.</summary>
/// <param name="Effective">The effective toggles of the run.</param>
/// <param name="ParagraphBase">
/// The toggles of the paragraph before any character style or direct formatting: <c>docDefaults</c>
/// XOR the paragraph style chain.
/// </param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ResolvedRunProperties(RunToggles Effective, RunToggles ParagraphBase)
{
    /// <summary>Gets a value indicating whether the run is bold.</summary>
    public bool IsBold => (Effective & RunToggles.Bold) != RunToggles.None;

    /// <summary>Gets a value indicating whether the run is italic.</summary>
    public bool IsItalic => (Effective & RunToggles.Italic) != RunToggles.None;

    /// <summary>Gets a value indicating whether the run is struck through (<c>w:strike</c> or <c>w:dstrike</c>).</summary>
    public bool IsStrike => (Effective & RunToggles.Strike) != RunToggles.None;

    /// <summary>Gets a value indicating whether the run is in capitals.</summary>
    public bool IsCaps => (Effective & RunToggles.Caps) != RunToggles.None;

    /// <summary>Gets a value indicating whether the run is hidden.</summary>
    public bool IsHidden => (Effective & RunToggles.Vanish) != RunToggles.None;

    /// <summary>Gets a value indicating whether the run is bold because the paragraph style or <c>docDefaults</c> make it bold.</summary>
    public bool IsBoldFromParagraphStyle => (Effective & ParagraphBase & RunToggles.Bold) != RunToggles.None;

    /// <summary>
    /// Gets the toggles that the run has beyond its paragraph. A heading keeps only these (MD-BLK-03):
    /// the emphasis that its style supplies is dropped.
    /// </summary>
    public RunToggles BeyondParagraphStyle => Effective & ~ParagraphBase;
}

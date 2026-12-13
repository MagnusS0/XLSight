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
    public bool IsHidden => (Effective & RunToggles.Vanish) != RunToggles.None;

    /// <summary>
    /// Gets the toggles that the run has beyond its paragraph. A heading keeps only these (MD-BLK-03):
    /// the emphasis that its style supplies is dropped.
    /// </summary>
    public RunToggles BeyondParagraphStyle => Effective & ~ParagraphBase;
}

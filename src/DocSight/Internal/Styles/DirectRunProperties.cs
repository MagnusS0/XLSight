using System.Runtime.InteropServices;

namespace DocSight.Internal.Styles;

/// <summary>
/// The toggle properties that a run sets itself in <c>w:rPr</c>. Direct formatting is absolute: a
/// property that appears overrides every style, with the value that it gives.
/// </summary>
/// <param name="Mask">The toggles that the run specifies.</param>
/// <param name="Values">The value of each specified toggle. Bits outside <paramref name="Mask"/> are ignored.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct DirectRunProperties(RunToggles Mask, RunToggles Values)
{
    /// <summary>Returns the properties with <paramref name="toggle"/> specified as <paramref name="on"/>.</summary>
    public DirectRunProperties With(RunToggles toggle, bool on) =>
        new(Mask | toggle, on ? Values | toggle : Values & ~toggle);

    /// <summary>
    /// Returns the properties with a <c>w:strike</c> or <c>w:dstrike</c> element applied. The two
    /// elements share one state: the run is struck through when either of them is on.
    /// </summary>
    public DirectRunProperties WithStrike(bool on) =>
        (Mask & RunToggles.Strike) != RunToggles.None && (Values & RunToggles.Strike) != RunToggles.None ? this : With(RunToggles.Strike, on);
}

using System.Runtime.InteropServices;

namespace DocSight.Internal.Numbering;

/// <summary>One <c>w:num</c>.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct NumRecord
{
    /// <summary>The value of <c>w:numId</c>.</summary>
    public int Id;

    /// <summary>The value of <c>w:abstractNumId</c> inside the <c>w:num</c>, or -1 when it is missing.</summary>
    public int AbstractId;

    /// <summary>The index of the abstract definition, or -1 when none has the id. Set by the link step.</summary>
    public int Abstract;

    /// <summary>The index of the first <see cref="OverrideRecord"/> of this <c>w:num</c>.</summary>
    public int FirstOverride;

    /// <summary>The number of overrides, at most one for each level.</summary>
    public byte OverrideCount;
}

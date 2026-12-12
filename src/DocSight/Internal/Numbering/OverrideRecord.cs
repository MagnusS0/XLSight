using System.Runtime.InteropServices;

namespace DocSight.Internal.Numbering;

/// <summary>The <c>w:lvlOverride</c> of one level of a <c>w:num</c>, with its <c>startOverride</c> and its replacement level.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct OverrideRecord
{
    /// <summary>The value of <see cref="StartOverride"/> when the override has none.</summary>
    public const int NoStart = -1;

    /// <summary>The level 0 to 8.</summary>
    public byte Level;

    /// <summary>The value of <c>w:startOverride</c>, or <see cref="NoStart"/>.</summary>
    public int StartOverride;

    /// <summary>The index of the replacement level in the table, or -1.</summary>
    public int Replacement;
}

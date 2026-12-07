using System.Runtime.InteropServices;

namespace DocSight.Internal.Numbering;

/// <summary>One level of an abstract numbering definition, or a level that a <c>w:lvlOverride</c> replaces.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct LevelRecord
{
    /// <summary>The <see cref="Restart"/> value of a level without <c>w:lvlRestart</c>.</summary>
    public const sbyte NoRestart = -1;

    /// <summary>The start value of the level, from <c>w:start</c>. A negative value is stored as 0.</summary>
    public int Start;

    /// <summary>The offset of the decoded <c>w:lvlText</c> in the table arena.</summary>
    public int TextStart;

    /// <summary>The length of the stored <c>w:lvlText</c>, which is at most <see cref="NumberingTable.MaxLevelTextBytes"/>.</summary>
    public byte TextLength;

    /// <summary>The offset of the decoded id of the style in <c>w:pStyle</c> in the table arena.</summary>
    public int PStyleStart;

    /// <summary>The length of the style id, or 0 when the level names no style.</summary>
    public byte PStyleLength;

    /// <summary>The index of the style that <c>w:pStyle</c> names, or -1. Set by the link step.</summary>
    public int PStyle;

    /// <summary>The value of <c>w:lvlRestart</c> from 0 to 9, or <see cref="NoRestart"/>.</summary>
    public sbyte Restart;

    /// <summary>The number format.</summary>
    public NumberFormat Format;

    /// <summary>Whether <c>w:isLgl</c> is on.</summary>
    public bool IsLegal;

    /// <summary>Gets the level that Word assumes when a definition leaves it out: a bullet that starts at 1.</summary>
    public static LevelRecord Default => new() { Start = 1, PStyle = -1, Restart = NoRestart };
}

using System.Runtime.InteropServices;

namespace DocSight.Internal.Tables;

/// <summary>A buffered cell. The text of the cell is in the arena of the <see cref="TableBuffer"/>.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct CellRecord
{
    public int Start;

    public int Length;

    /// <summary>The first grid column of the cell. The value stops growing at a large cap, so a hostile span cannot overflow it.</summary>
    public int Column;

    public int Span;

    /// <summary>The number of characters of the plain text, for the label length rule of header detection.</summary>
    public int PlainChars;

    /// <summary>A hash of the trimmed, lower case plain text, for header detection.</summary>
    public ulong PlainHash;

    public CellFlags Flags;

    public PlainKind Kind;

    public readonly bool IsCovered => (Flags & CellFlags.Covered) != CellFlags.None;

    public readonly bool HadDroppedText => (Flags & CellFlags.DroppedText) != CellFlags.None;

    public readonly bool HasNewline => (Flags & CellFlags.HasNewline) != CellFlags.None;
}

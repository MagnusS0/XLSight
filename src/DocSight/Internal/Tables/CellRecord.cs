using System.Runtime.InteropServices;

namespace DocSight.Internal.Tables;

/// <summary>A buffered cell. The text of the cell is in the arena of the <see cref="TableBuffer"/>.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct CellRecord
{
    /// <summary>The offset of the text in the arena.</summary>
    public int Start;

    /// <summary>The length of the text in bytes.</summary>
    public int Length;

    /// <summary>The first grid column of the cell. The value stops growing at a large cap, so a hostile span cannot overflow it.</summary>
    public int Column;

    /// <summary>The number of grid columns the cell covers.</summary>
    public int Span;

    /// <summary>The number of characters of the plain text, for the label length rule of header detection.</summary>
    public int PlainChars;

    /// <summary>A hash of the trimmed, lower case plain text, for header detection.</summary>
    public ulong PlainHash;

    /// <summary>The properties of the cell.</summary>
    public CellFlags Flags;

    /// <summary>The type of the plain text.</summary>
    public PlainKind Kind;

    /// <summary>Gets a value indicating whether a vertical merge continues into the cell.</summary>
    public readonly bool IsCovered => (Flags & CellFlags.Covered) != CellFlags.None;

    /// <summary>Gets a value indicating whether DocSight dropped text that anydoc writes in the cell.</summary>
    public readonly bool HadDroppedText => (Flags & CellFlags.DroppedText) != CellFlags.None;

    /// <summary>Gets a value indicating whether the plain text of the cell has more than one line.</summary>
    public readonly bool HasNewline => (Flags & CellFlags.HasNewline) != CellFlags.None;
}

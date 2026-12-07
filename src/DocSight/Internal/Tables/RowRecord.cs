using System.Runtime.InteropServices;

namespace DocSight.Internal.Tables;

/// <summary>A buffered row.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct RowRecord
{
    /// <summary>The index of the first cell of the row.</summary>
    public int FirstCell;

    /// <summary>The number of cells in the row.</summary>
    public int CellCount;

    /// <summary>The number of empty grid columns before the first cell (<c>gridBefore</c>).</summary>
    public int LeadingFill;

    /// <summary>The number of empty grid columns after the last cell (<c>gridAfter</c>).</summary>
    public int TrailingFill;

    /// <summary>The number of grid columns of the row, fills and spans included.</summary>
    public int Width;

    /// <summary>The properties of the row.</summary>
    public RowFlags Flags;

    /// <summary>Gets a value indicating whether the row has <c>trPr/tblHeader</c>.</summary>
    public readonly bool HasHeaderMarker => (Flags & RowFlags.HeaderMarker) != RowFlags.None;
}

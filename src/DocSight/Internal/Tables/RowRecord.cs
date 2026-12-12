using System.Runtime.InteropServices;

namespace DocSight.Internal.Tables;

/// <summary>A buffered row.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct RowRecord
{
    public int FirstCell;

    public int CellCount;

    /// <summary>The number of empty grid columns before the first cell (<c>gridBefore</c>).</summary>
    public int LeadingFill;

    /// <summary>The number of empty grid columns after the last cell (<c>gridAfter</c>).</summary>
    public int TrailingFill;

    /// <summary>The number of grid columns of the row, fills and spans included.</summary>
    public int Width;

    /// <summary>The row has <c>trPr/tblHeader</c> (MD-TBL-02).</summary>
    public bool HasHeaderMarker;
}

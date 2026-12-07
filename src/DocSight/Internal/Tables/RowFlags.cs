namespace DocSight.Internal.Tables;

/// <summary>Properties of a buffered row.</summary>
[Flags]
internal enum RowFlags : byte
{
    /// <summary>No flag is set.</summary>
    None = 0,

    /// <summary>The row has <c>trPr/tblHeader</c> (MD-TBL-02).</summary>
    HeaderMarker = 1,
}

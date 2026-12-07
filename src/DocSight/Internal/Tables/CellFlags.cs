namespace DocSight.Internal.Tables;

/// <summary>Properties of a buffered cell.</summary>
[Flags]
internal enum CellFlags : byte
{
    /// <summary>No flag is set.</summary>
    None = 0,

    /// <summary>A vertical merge continues into this cell (MD-TBL-03). The cell renders empty.</summary>
    Covered = 1,

    /// <summary>The plain text of the cell has more than one line.</summary>
    HasNewline = 2,

    /// <summary>DocSight dropped text of the cell that anydoc writes, so the cell is not empty in anydoc. Only a conversion with a deviation recorder sets the flag.</summary>
    DroppedText = 4,
}

namespace DocSight.Internal.Tables;

/// <summary>How a cell takes its place in the slots of a row.</summary>
internal enum SlotKind : byte
{
    /// <summary>The cell has a slot of its own.</summary>
    Slot,

    /// <summary>No slot is left. The text of the cell joins the text of the last slot.</summary>
    Fold,

    /// <summary>The cell continues a horizontal merge and joins the slot of the cell before it.</summary>
    Joined,
}

using System.Runtime.InteropServices;

namespace DocSight.Internal.Tables;

/// <summary>Where a cell goes in the slots of a row.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly struct SlotPlacement
{
    public SlotPlacement(SlotKind kind, int emptyBefore, bool afterText)
    {
        Kind = kind;
        EmptyBefore = emptyBefore;
        AfterText = afterText;
    }

    public SlotKind Kind { get; }

    /// <summary>Gets the number of empty slots to write before the cell.</summary>
    public int EmptyBefore { get; }

    /// <summary>Gets whether the last slot already has text when the cell folds into it.</summary>
    public bool AfterText { get; }
}

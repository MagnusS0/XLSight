using DocSight.Internal.Tables;
using Xunit;

namespace DocSight.Tests.Markdown;

public sealed class RowCursorTests
{
    [Fact]
    public void CoveredColumnsOfASpanAreWrittenBeforeTheNextCell()
    {
        var cursor = default(RowCursor);
        Assert.Equal(1, cursor.StartRow(leadingFill: 1, slotLimit: 5));

        Assert.Equal(new SlotPlacement(SlotKind.Slot, 0, afterText: false), cursor.PlaceSlot(span: 3, continues: false));
        Assert.Equal(new SlotPlacement(SlotKind.Slot, 2, afterText: false), cursor.PlaceSlot(span: 1, continues: false));
        Assert.Equal(0, cursor.EndSlots(trailingFill: 0, pad: false));
        Assert.Equal(5, cursor.Slots);
    }

    [Fact]
    public void HorizontalMergeContinuationJoinsTheSlotAndAddsItsColumns()
    {
        var cursor = default(RowCursor);
        cursor.StartRow(leadingFill: 0, slotLimit: 4);
        cursor.PlaceSlot(span: 2, continues: false);

        Assert.Equal(SlotKind.Joined, cursor.PlaceSlot(span: 1, continues: true).Kind);
        Assert.Equal(new SlotPlacement(SlotKind.Slot, 2, afterText: false), cursor.PlaceSlot(span: 1, continues: false));
    }

    [Fact]
    public void CellPastTheSlotLimitFoldsAfterTheTextOfTheLastSlot()
    {
        var cursor = default(RowCursor);
        cursor.StartRow(leadingFill: 0, slotLimit: 1);
        cursor.PlaceSlot(span: 1, continues: false);
        Assert.False(cursor.PlaceSlot(span: 1, continues: false).AfterText);

        cursor.MarkText();

        Assert.Equal(new SlotPlacement(SlotKind.Fold, 0, afterText: true), cursor.PlaceSlot(span: 1, continues: false));
        Assert.Equal(0, cursor.EndSlots(trailingFill: 3, pad: true));
    }

    [Fact]
    public void EmptySlotsBeforeAFoldMeanTheLastSlotHasNoText()
    {
        var cursor = default(RowCursor);
        cursor.StartRow(leadingFill: 0, slotLimit: 2);
        cursor.PlaceSlot(span: 2, continues: false);
        cursor.MarkText();

        Assert.Equal(new SlotPlacement(SlotKind.Fold, 1, afterText: false), cursor.PlaceSlot(span: 1, continues: false));
    }

    [Fact]
    public void VerticalMergeCoversOnlyColumnsThatHeldACellInTheRowBefore()
    {
        var cursor = default(RowCursor);
        cursor.BeginRow();
        cursor.StartRow(leadingFill: 1, slotLimit: 0);
        cursor.EnterCell(span: 1, hContinue: false, vContinue: false, rowDeleted: false);
        cursor.EndRow();

        cursor.BeginRow();
        cursor.StartRow(leadingFill: 0, slotLimit: 0);

        Assert.False(cursor.EnterCell(span: 1, hContinue: false, vContinue: true, rowDeleted: false).Covered);
        Assert.True(cursor.EnterCell(span: 1, hContinue: false, vContinue: true, rowDeleted: false).Covered);
        Assert.False(cursor.EnterCell(span: 1, hContinue: false, vContinue: true, rowDeleted: false).Covered);
    }

    [Fact]
    public void HorizontalMergeAfterACoveredCellStartsAnOrigin()
    {
        var cursor = default(RowCursor);
        cursor.BeginRow();
        cursor.StartRow(leadingFill: 0, slotLimit: 0);
        cursor.EnterCell(span: 1, hContinue: false, vContinue: false, rowDeleted: false);
        cursor.EndRow();

        cursor.BeginRow();
        cursor.StartRow(leadingFill: 0, slotLimit: 0);
        Assert.True(cursor.EnterCell(span: 1, hContinue: false, vContinue: true, rowDeleted: false).Covered);

        CellEntry next = cursor.EnterCell(span: 2, hContinue: true, vContinue: false, rowDeleted: false);

        Assert.Equal(new CellEntry(1, Continues: false, Covered: false), next);
        Assert.Equal(2, cursor.OriginSpan);
    }

    [Fact]
    public void OriginSpanAddsTheSpansOfItsContinuationsUpToTheColumnCap()
    {
        var cursor = default(RowCursor);
        cursor.BeginRow();
        cursor.StartRow(leadingFill: 0, slotLimit: 0);
        cursor.EnterCell(span: 600, hContinue: false, vContinue: false, rowDeleted: false);

        Assert.True(cursor.EnterCell(span: 600, hContinue: true, vContinue: false, rowDeleted: false).Continues);
        Assert.Equal(TableHeader.MaxColumns, cursor.OriginSpan);
        Assert.Equal(TableHeader.MaxColumns, cursor.Width(trailingFill: 5));
    }
}

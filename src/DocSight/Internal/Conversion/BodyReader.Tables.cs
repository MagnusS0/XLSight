using DocSight.Internal.Tables;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// Tables, rows and cells (MD-TBL-01 to MD-TBL-09). The reader reports each of them to the table writer, and routes the paragraphs of cells to it.
internal sealed partial class BodyReader
{
    // Set on the row element, so that the end of the row undoes the deletion (MD-SPC-04).
    private const byte FlagRowDeleted = 32;

    // Set on the row element when the row is not a direct child of its table (MD-SPC-02).
    private const byte FlagRowWrapped = 64;

    // What a table element is. The mode of an element tells how its children are read, and a wrapper such as a content control or
    // a custom XML element has the mode of its parent, so the mode cannot tell a row from a wrapper in a row.
    private const byte RoleTable = 1;
    private const byte RoleRow = 2;
    private const byte RoleCell = 3;

    private readonly byte[] _roles = new byte[OoxmlReader.MaxElementDepth + 1];
    private readonly TableWriter _tables;

    // The cell has started and its properties may still follow. The first block of the cell makes it ready (MD-TBL-03).
    private bool _cellPending;

    // A vertical merge covers the cell, so the reader skips its content.
    private bool _cellCovered;

    private int _gridColumns;

    private readonly int[] _rowDepths = new int[OoxmlReader.MaxElementDepth + 1];
    private int _rowTop;

    // How many open rows are not direct children of their table. anydoc loses their text, so the recorder reports it as added.
    private int _wrappedRows;

    // How many open rows have a tracked deletion. Each one hides the text it contains. The count is separate from other hidden text because each reports a different rule.
    private int _deletedRows;

    // Reports text that DocSight drops. anydoc writes it, so a cell that holds only dropped text is not empty in anydoc, and that moves the
    // trailing blank rows and columns of the table (MD-TBL-04).
    private void RecordDropped(string rule, ReadOnlySpan<byte> text)
    {
        if (_recorder is null)
        {
            return;
        }

        _recorder.Dropped(rule, text);
        if (_tables.Depth > 0 && HasNonWhiteSpace(text))
        {
            _tables.MarkCellHadDroppedText(rule);
        }
    }

    // Starts the table, row or cell that the element is.
    private void BeginRole(int depth)
    {
        switch (_roles[depth])
        {
            case RoleTable:
                FlushHeldParagraphs();
                EnsureAnchorsWritten();
                _tables.BeginTable();
                break;
            case RoleRow:
                _rowDepths[_rowTop++] = depth;
                _tables.BeginRow();
                if (depth == 0 || _roles[depth - 1] != RoleTable)
                {
                    // anydoc reads only the rows that are children of the table, so it loses the rows of a content control or a custom XML element (MD-SPC-02).
                    _depthFlags[depth] |= FlagRowWrapped;
                    _wrappedRows++;
                    _tables.MarkRowWrapped();
                }

                break;
            case RoleCell:
                _tables.BeginCell();
                _cellPending = true;
                _cellCovered = false;
                break;
        }
    }

    // Ends the table, row or cell that the element is.
    private void EndRole(int depth, byte flags)
    {
        switch (_roles[depth])
        {
            case RoleCell:
                // No paragraph follows a held one in its cell, so the held paragraph goes into the cell before the cell ends.
                FlushHeldParagraphs();
                _tables.EndCell();
                _cellPending = false;
                _cellCovered = false;
                break;
            case RoleRow:
                EndRow(depth);
                _tables.EndRow();
                if ((flags & FlagRowWrapped) != 0)
                {
                    _wrappedRows--;
                }

                break;
            case RoleTable:
                FlushHeldParagraphs();
                _tables.EndTable();
                break;
        }
    }

    private Mode ClassifyTableChild(ReadOnlySpan<byte> local, int depth)
    {
        if (Is(local, "tr"u8))
        {
            _roles[depth] = RoleRow;
            return Mode.Row;
        }

        return Is(local, "tblGrid"u8) ? Mode.Grid : Wrapper(local, Mode.Table, depth, allowTracked: false);
    }

    private Mode ClassifyRowChild(ReadOnlySpan<byte> local, int depth)
    {
        if (Is(local, "trPr"u8))
        {
            return Mode.RowProperties;
        }

        if (!Is(local, "tc"u8))
        {
            return Wrapper(local, Mode.Row, depth, allowTracked: false);
        }

        _depthFlags[depth] |= FlagContainer;
        _roles[depth] = RoleCell;
        return Mode.Blocks;
    }

    // The cell has all its properties when its first block arrives. A cell that a vertical merge covers has no content (MD-TBL-03).
    private bool CellContentSkipped()
    {
        if (_cellPending)
        {
            _cellPending = false;
            _cellCovered = _tables.BeginCellContent();
        }

        return _cellCovered;
    }

    private void ApplyRowProperty(ReadOnlySpan<byte> local)
    {
        _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
        if (Is(local, "del"u8))
        {
            // A tracked deletion of the row. DocSight writes no row, and the text of the row is not shown (MD-SPC-04).
            MarkRowDeleted();
        }
        else if (Is(local, "gridBefore"u8))
        {
            _tables.SetRowGridBefore(ParseColumns(value, fallback: 0));
        }
        else if (Is(local, "gridAfter"u8))
        {
            _tables.SetRowGridAfter(ParseColumns(value, fallback: 0));
        }
        else if (Is(local, "tblHeader"u8) && OoxmlValues.IsOn(value))
        {
            _tables.MarkRowHeader();
        }
    }

    private void ApplyCellProperty(ReadOnlySpan<byte> local)
    {
        _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
        if (Is(local, "gridSpan"u8))
        {
            _tables.SetCellSpan(ParseColumns(value, fallback: 1));
        }
        else if (Is(local, "vMerge"u8))
        {
            _tables.SetCellVerticalMerge(restart: value.SequenceEqual("restart"u8));
        }
        else if (Is(local, "hMerge"u8))
        {
            _tables.SetCellHorizontalMerge(restart: value.SequenceEqual("restart"u8));
        }
    }

    // A count of columns. A value that is not a number gives the fallback. A number that does not fit gives the widest table, so a hostile
    // span cannot grow anything.
    private static int ParseColumns(ReadOnlySpan<byte> value, int fallback)
    {
        if (value.IsEmpty)
        {
            return fallback;
        }

        int result = 0;
        foreach (byte digit in value)
        {
            if (!char.IsAsciiDigit((char)digit))
            {
                return fallback;
            }

            result = Math.Min(result * 10 + (digit - '0'), TableHeader.MaxColumns);
        }

        return result;
    }

    // ---- Table rows (MD-SPC-04) ----

    // The row has a tracked deletion: the accepted view has no such row, so its text is not shown.
    private void MarkRowDeleted()
    {
        _tables.MarkRowDeleted();
        int row = _rowDepths[_rowTop - 1];
        if ((_depthFlags[row] & FlagRowDeleted) == 0)
        {
            _depthFlags[row] |= FlagRowDeleted;
            _deletedRows++;
        }
    }

    private void EndRow(int depth)
    {
        _rowTop--;
        if ((_depthFlags[depth] & FlagRowDeleted) != 0)
        {
            _deletedRows--;
        }
    }
}

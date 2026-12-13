using DocSight.Internal.Tables;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

// Tables, rows and cells (MD-TBL-01 to MD-TBL-09). The reader reports each of them to the table writer, and routes the paragraphs of cells to it.
internal sealed partial class BodyReader
{
    // Set on the row element, so that the end of the row undoes the deletion (MD-SPC-04).
    private const byte FlagRowDeleted = 32;

    // What a table element is. The mode of an element tells how its children are read, and a wrapper such as a content control or
    // a custom XML element has the mode of its parent, so the mode cannot tell a row from a wrapper in a row.
    private const byte RoleTable = 1;
    private const byte RoleRow = 2;
    private const byte RoleCell = 3;

    private byte[] _roles = new byte[InitialDepth];
    private readonly TableWriter _tables;

    // The table writer, or null while a notes part is probed. A probe reads the structure of tables, so that a deleted row hides its text,
    // but it writes nothing.
    private TableWriter? Tables => _probe ? null : _tables;

    // The cell has started and its properties may still follow. The first block of the cell makes it ready (MD-TBL-03).
    private bool _cellPending;

    // A vertical merge covers the cell, so the reader skips its content.
    private bool _cellCovered;

    private int _gridColumns;

    private int[] _rowDepths = new int[InitialDepth];
    private int _rowTop;

    // How many open rows have a tracked deletion. Each one hides the text it contains.
    private int _deletedRows;

    private void BeginRole(int depth)
    {
        switch (_roles[depth])
        {
            case RoleTable:
                FlushHeldParagraphs();
                if (!IsSuppressed(Suppression.HiddenStory))
                {
                    // A table in a story that is not shown writes nothing that could split the anchor paragraph (MD-SPC-01).
                    EnsureAnchorsWritten();
                }

                Tables?.BeginTable();
                break;
            case RoleRow:
                if (_rowTop == _rowDepths.Length)
                {
                    Array.Resize(ref _rowDepths, Math.Min(MaxDepthEntries, _rowDepths.Length * 2));
                }

                _rowDepths[_rowTop++] = depth;
                Tables?.BeginRow();
                break;
            case RoleCell:
                Tables?.BeginCell();
                _cellPending = true;
                _cellCovered = false;
                break;
        }
    }

    private void EndRole(int depth)
    {
        switch (_roles[depth])
        {
            case RoleCell:
                // No paragraph follows a held one in its cell, so the held paragraph goes into the cell before the cell ends.
                FlushHeldParagraphs();
                Tables?.EndCell();
                _cellPending = false;
                _cellCovered = false;
                break;
            case RoleRow:
                EndRow(depth);
                Tables?.EndRow();
                break;
            case RoleTable:
                FlushHeldParagraphs();
                Tables?.EndTable();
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
            _cellCovered = Tables?.BeginCellContent() ?? false;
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
            Tables?.SetRowGridBefore(ParseColumns(value, fallback: 0));
        }
        else if (Is(local, "gridAfter"u8))
        {
            Tables?.SetRowGridAfter(ParseColumns(value, fallback: 0));
        }
        else if (Is(local, "tblHeader"u8) && OoxmlValues.IsOn(value))
        {
            Tables?.MarkRowHeader();
        }
    }

    private void ApplyCellProperty(ReadOnlySpan<byte> local)
    {
        _reader.TryGetWordAttribute("val"u8, out ReadOnlySpan<byte> value);
        if (Is(local, "gridSpan"u8))
        {
            Tables?.SetCellSpan(ParseColumns(value, fallback: 1));
        }
        else if (Is(local, "vMerge"u8))
        {
            Tables?.SetCellVerticalMerge(restart: OoxmlValues.IsToken(value, "restart"u8));
        }
        else if (Is(local, "hMerge"u8))
        {
            Tables?.SetCellHorizontalMerge(restart: OoxmlValues.IsToken(value, "restart"u8));
        }
    }

    // A count of columns. A value that is not a number gives the fallback. A number that does not fit gives the widest table, so a hostile
    // span cannot grow anything.
    private static int ParseColumns(ReadOnlySpan<byte> rawValue, int fallback)
    {
        ReadOnlySpan<byte> value = OoxmlValues.Decoded(rawValue);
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
        Tables?.MarkRowDeleted();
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

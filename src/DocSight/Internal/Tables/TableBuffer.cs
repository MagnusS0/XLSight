using System.Buffers;

namespace DocSight.Internal.Tables;

/// <summary>
/// The table buffer: the rows and cells of one table and the flattened text of the cells (MD-LIM-03). The buffer is bounded
/// in rows and in bytes, and it rents its arrays from the shared pool, so its size does not depend on the size of the document.
/// </summary>
/// <remarks>
/// <para>
/// The byte limit counts the text in the arena, the bytes that another store holds for the same table (<see cref="ExternalBytes"/>),
/// and a fixed charge for each cell and row, so a table of many empty cells reaches the limit too. The buffer does not
/// refuse an addition. The caller asks <see cref="Fits"/> first and makes room by writing rows out.
/// </para>
/// <para>The buffer is not thread safe. It returns its arrays to the pool when it is disposed.</para>
/// </remarks>
internal sealed class TableBuffer : IDisposable
{
    /// <summary>The bytes that one buffered cell counts against the limit, besides its text.</summary>
    public const int CellCharge = 32;

    /// <summary>The bytes that one buffered row counts against the limit.</summary>
    public const int RowCharge = 24;

    private readonly int _maxRows;
    private readonly int _maxBytes;

    private byte[] _arena = [];
    private CellRecord[] _cells = [];
    private RowRecord[] _rows = [];

    /// <summary>Creates a buffer.</summary>
    /// <param name="maxRows">The most rows. At least 2.</param>
    /// <param name="maxBytes">The most bytes, charges included. At least 256.</param>
    public TableBuffer(int maxRows, int maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRows, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 256);
        _maxRows = maxRows;
        _maxBytes = maxBytes;
    }

    /// <summary>Gets the number of bytes in the arena.</summary>
    public int ByteLength { get; private set; }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount { get; private set; }

    /// <summary>Gets the number of cells.</summary>
    public int CellCount { get; private set; }

    /// <summary>Gets or sets the bytes that another store holds for the table, which count against the limit.</summary>
    public int ExternalBytes { get; set; }

    /// <summary>Gets the bytes that count against the limit.</summary>
    public long UsedBytes => ByteLength + ExternalBytes + ((long)CellCount * CellCharge) + ((long)RowCount * RowCharge);

    /// <summary>Gets the most bytes that the buffer holds.</summary>
    public int MaxBytes => _maxBytes;

    /// <summary>Tests whether the buffer can take more without passing a limit.</summary>
    /// <param name="bytes">Bytes of text to add.</param>
    /// <param name="cells">Cells to add.</param>
    /// <param name="rows">Rows to add.</param>
    public bool Fits(int bytes, int cells = 0, int rows = 0) =>
        RowCount + rows <= _maxRows && UsedBytes + bytes + ((long)cells * CellCharge) + ((long)rows * RowCharge) <= _maxBytes;

    /// <summary>Gets a row.</summary>
    public ref RowRecord Row(int index) => ref _rows[index];

    /// <summary>Gets a cell.</summary>
    public ref CellRecord Cell(int index) => ref _cells[index];

    /// <summary>Gets the text of a cell.</summary>
    public ReadOnlySpan<byte> TextOf(in CellRecord cell) => _arena.AsSpan(cell.Start, cell.Length);

    /// <summary>Gets bytes of the arena.</summary>
    public ReadOnlySpan<byte> Slice(int start, int length) => _arena.AsSpan(start, length);

    /// <summary>Adds a row at the end. The caller has checked <see cref="Fits"/>.</summary>
    /// <returns>The index of the row.</returns>
    public int AddRow(in RowRecord row)
    {
        if (RowCount == _rows.Length)
        {
            Grow(ref _rows, Math.Min(_maxRows, Math.Max(16, _rows.Length * 2)), RowCount);
        }

        _rows[RowCount] = row;
        return RowCount++;
    }

    /// <summary>Adds a cell at the end. The caller has checked <see cref="Fits"/>. The cell must start at <see cref="ByteLength"/>.</summary>
    /// <returns>The index of the cell.</returns>
    public int AddCell(in CellRecord cell)
    {
        if (CellCount == _cells.Length)
        {
            Grow(ref _cells, Math.Min(_maxBytes / CellCharge, Math.Max(64, _cells.Length * 2)), CellCount);
        }

        _cells[CellCount] = cell;
        return CellCount++;
    }

    /// <summary>Appends bytes to the arena. The caller has checked <see cref="Fits"/>.</summary>
    public void Append(ReadOnlySpan<byte> bytes)
    {
        EnsureArena(ByteLength + bytes.Length);
        bytes.CopyTo(_arena.AsSpan(ByteLength));
        ByteLength += bytes.Length;
    }

    /// <summary>Inserts bytes into the arena before <paramref name="position"/>, which moves the bytes after it. The caller has checked <see cref="Fits"/>.</summary>
    public void Insert(int position, ReadOnlySpan<byte> bytes)
    {
        EnsureArena(ByteLength + bytes.Length);
        _arena.AsSpan(position, ByteLength - position).CopyTo(_arena.AsSpan(position + bytes.Length));
        bytes.CopyTo(_arena.AsSpan(position));
        ByteLength += bytes.Length;
    }

    /// <summary>Removes the bytes after <paramref name="length"/>.</summary>
    public void TruncateBytes(int length) => ByteLength = length;

    /// <summary>Removes the last row and its cells, and the bytes of those cells.</summary>
    public void RemoveLastRow()
    {
        RowRecord row = _rows[--RowCount];
        if (row.CellCount > 0)
        {
            ByteLength = _cells[row.FirstCell].Start;
        }

        CellCount = row.FirstCell;
    }

    /// <summary>Removes the first rows with their cells and text, and moves what is left to the start of the arrays.</summary>
    /// <param name="count">The number of rows to remove.</param>
    /// <param name="byteShift">The number of bytes that the arena content moved down.</param>
    /// <param name="cellShift">The number of cells that the cell records moved down.</param>
    public void RemoveLeadingRows(int count, out int byteShift, out int cellShift)
    {
        int firstKeptCell = count < RowCount ? _rows[count].FirstCell : CellCount;
        byteShift = firstKeptCell < CellCount ? _cells[firstKeptCell].Start : ByteLength;
        cellShift = firstKeptCell;
        _arena.AsSpan(byteShift, ByteLength - byteShift).CopyTo(_arena);
        ByteLength -= byteShift;
        Array.Copy(_cells, firstKeptCell, _cells, 0, CellCount - firstKeptCell);
        CellCount -= firstKeptCell;
        for (int i = 0; i < CellCount; i++)
        {
            _cells[i].Start -= byteShift;
        }

        Array.Copy(_rows, count, _rows, 0, RowCount - count);
        RowCount -= count;
        for (int i = 0; i < RowCount; i++)
        {
            _rows[i].FirstCell -= firstKeptCell;
        }
    }

    /// <summary>Removes all rows and cells, and all text before <paramref name="tailStart"/>. The text from there on moves to the start of the arena.</summary>
    public void ClearKeepingTail(int tailStart)
    {
        _arena.AsSpan(tailStart, ByteLength - tailStart).CopyTo(_arena);
        ByteLength -= tailStart;
        RowCount = 0;
        CellCount = 0;
        ExternalBytes = 0;
    }

    /// <summary>Removes all rows, cells and text, and keeps the arrays.</summary>
    public void Clear()
    {
        ByteLength = 0;
        RowCount = 0;
        CellCount = 0;
        ExternalBytes = 0;
    }

    /// <summary>Returns the arrays to the pool.</summary>
    public void Dispose()
    {
        if (_arena.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_arena);
        }

        if (_cells.Length > 0)
        {
            ArrayPool<CellRecord>.Shared.Return(_cells);
        }

        if (_rows.Length > 0)
        {
            ArrayPool<RowRecord>.Shared.Return(_rows);
        }

        _arena = [];
        _cells = [];
        _rows = [];
        Clear();
    }

    private void EnsureArena(int needed)
    {
        if (needed <= _arena.Length)
        {
            return;
        }

        byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Max(needed, Math.Max(4096, _arena.Length * 2)));
        _arena.AsSpan(0, ByteLength).CopyTo(larger);
        if (_arena.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_arena);
        }

        _arena = larger;
    }

    private static void Grow<T>(ref T[] array, int capacity, int count)
    {
        T[] larger = ArrayPool<T>.Shared.Rent(capacity);
        array.AsSpan(0, count).CopyTo(larger);
        if (array.Length > 0)
        {
            ArrayPool<T>.Shared.Return(array);
        }

        array = larger;
    }
}

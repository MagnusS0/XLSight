using DocSight.Internal.Markdown;

namespace DocSight.Internal.Tables;

// The rows and cells of a real table: buffering, the overflow ladder (MD-LIM-03), the layout candidate (MD-TBL-08) and the final write.
internal sealed partial class TableWriter
{
    private const int SampleRowsWithSummaries = 51;

    // ---- Rows and cells ----

    private bool EnsureRowReady(int index)
    {
        ref Frame frame = ref _frames[index];
        if (frame.RowReady)
        {
            return !Stopped;
        }

        frame.RowReady = true;
        if (frame.RowDeleted)
        {
            frame.DeletedRows++;
            return true;
        }

        if (frame.IsFlat)
        {
            FlatRowReady(index);
            return !Stopped;
        }

        if (frame.Candidate && (frame.LeadingFill > 0 || frame.TrailingFill > 0))
        {
            CancelCandidate(ref frame);
        }

        if (frame.RowsStarted == 1)
        {
            frame.HeaderMarkerOnFirstRow = frame.RowHeader;
        }

        frame.Column = frame.LeadingFill;
        while (frame.State is RealState.Buffering or RealState.Streaming && !_buffer.Fits(0, 0, 1))
        {
            if (!MakeRoom(index))
            {
                return false;
            }
        }

        if (frame.State is RealState.Buffering or RealState.Streaming)
        {
            var row = new RowRecord
            {
                FirstCell = _buffer.CellCount,
                LeadingFill = frame.LeadingFill,
                TrailingFill = frame.TrailingFill,
                Flags = frame.RowHeader ? RowFlags.HeaderMarker : RowFlags.None,
            };
            frame.RowRecord = _buffer.AddRow(row);
            if (frame.Candidate && !_writer.IsCapturing)
            {
                _captureFrame = index;
                _writer.BeginCapture(_log);
            }
        }

        return true;
    }

    private void EnsureCellReady(int index)
    {
        ref Frame frame = ref _frames[index];
        if (frame.CellReady)
        {
            return;
        }

        frame.CellReady = true;
        if (!EnsureRowReady(index))
        {
            return;
        }

        int span = frame.CellSpan;
        bool continues = frame.CellHContinue && frame.HasPrevCell && !frame.PrevCovered;
        bool covered = !continues && frame.CellVContinue && frame.Column < frame.PrevWidth;
        frame.CellContinues = continues;
        frame.CellCovered = covered;
        if (frame.RowDeleted)
        {
            frame.Column = Saturate(frame.Column, span);
            return;
        }

        if (!frame.IsFlat && frame.Candidate && (frame.CellsInRow > 0 || span > 1 || covered || continues))
        {
            CancelCandidate(ref frame);
        }

        if (frame.IsFlat)
        {
            FlatCellReady(index);
            return;
        }

        while (true)
        {
            switch (frame.State)
            {
                case RealState.Buffering or RealState.Streaming:
                    if (!TryAddBufferedCell(index, continues, covered))
                    {
                        if (!MakeRoom(index))
                        {
                            return;
                        }

                        continue;
                    }

                    return;
                case RealState.RowStreaming:
                    StreamCellBegin(index);
                    return;
                default:
                    frame.Column = Saturate(frame.Column, span);
                    frame.CellsInRow++;
                    return;
            }
        }
    }

    // Adds the cell to the buffer, or extends the cell before it. Returns false when the buffer has no room for a cell record.
    private bool TryAddBufferedCell(int index, bool continues, bool covered)
    {
        ref Frame frame = ref _frames[index];
        int span = frame.CellSpan;
        if (continues)
        {
            ref CellRecord previous = ref _buffer.Cell(frame.PrevCellRecord);
            previous.Span = Math.Min(previous.Span + span, TableHeader.MaxColumns);
            frame.CellRecord = frame.PrevCellRecord;
            frame.Column = Saturate(frame.Column, span);
            return true;
        }

        if (!_buffer.Fits(0, 1))
        {
            return false;
        }

        frame.CellRecord = _buffer.AddCell(new CellRecord
        {
            Start = _buffer.ByteLength,
            Column = frame.Column,
            Span = span,
            Flags = covered ? CellFlags.Covered : CellFlags.None,
        });
        frame.Column = Saturate(frame.Column, span);
        frame.CellsInRow++;
        return true;
    }

    private void BufferedCellEnd(ref Frame frame)
    {
        if (frame.RowDeleted || frame.CellRecord < 0)
        {
            return;
        }

        ref CellRecord cell = ref _buffer.Cell(frame.CellRecord);
        cell.Length = _buffer.ByteLength - cell.Start;
        if (frame.CellHadDroppedText)
        {
            cell.Flags |= CellFlags.DroppedText;
        }

        if (!frame.CellContinues && frame.State == RealState.Buffering && frame.RowsKept < SampleRowsWithSummaries)
        {
            SummarizePlain(ref cell);
        }

        frame.PrevCellRecord = frame.CellRecord;
    }

    private void BufferedRowEnd(int index)
    {
        ref Frame frame = ref _frames[index];
        if (frame.RowDeleted || frame.RowRecord < 0)
        {
            return;
        }

        ref RowRecord row = ref _buffer.Row(frame.RowRecord);
        row.CellCount = _buffer.CellCount - row.FirstCell;
        row.Width = Math.Min(Saturate(frame.Column, frame.TrailingFill), TableHeader.MaxColumns);
        frame.PrevWidth = row.Width;
        frame.RowsKept++;
        frame.WrappedRows += frame.RowWrapped ? 1 : 0;
        if (frame.State == RealState.Streaming)
        {
            frame.BlankRun = TableFormatter.IsBlank(_buffer, frame.RowRecord) ? frame.BlankRun + 1 : 0;
            BeginUnit();
            TableFormatter.WriteRow(_unit, _buffer, frame.RowRecord, frame.Columns);
            SubmitUnit(ref frame, endsLine: true, opensCell: false);
            _buffer.Clear();
            frame.RowRecord = -1;
        }
    }

    private static void UnwrappedRowEnd(ref Frame frame)
    {
        if (frame.RowDeleted)
        {
            return;
        }

        frame.PrevWidth = Math.Min(Saturate(frame.Column, frame.TrailingFill), TableHeader.MaxColumns);
        frame.RowsKept++;
    }

    private static int Saturate(int column, int add) => (int)Math.Min((long)column + add, 1 << 24);

    // ---- The overflow ladder (MD-LIM-03) ----

    // Makes room in the table buffer by writing out what DocSight can write. Returns false when the gate refused a unit.
    private bool MakeRoom(int index)
    {
        ref Frame frame = ref _frames[index];
        switch (frame.State)
        {
            case RealState.Buffering:
                if (frame.Candidate)
                {
                    ResolveCandidateOverflow(index);
                    return !Stopped;
                }

                return CompleteRows(index) > 0 ? OverflowToStreaming(index) : EnterRowStreaming(index);
            case RealState.Streaming:
                return EnterRowStreaming(index);
            default:
                return DegradeFlush(index);
        }
    }

    // The rows in the buffer that have ended. The row in progress is the last one.
    private int CompleteRows(int index) => _buffer.RowCount - (_frames[index].RowRecord >= 0 ? 1 : 0);

    // Writes the header and the rows that have ended, and goes on row by row. The header is decided on these rows (MD-LIM-03).
    private bool OverflowToStreaming(int index)
    {
        ref Frame frame = ref _frames[index];
        int complete = CompleteRows(index);
        int widest = 1;
        for (int r = 0; r < _buffer.RowCount; r++)
        {
            widest = Math.Max(widest, _buffer.Row(r).Width);
        }

        if (frame.RowRecord >= 0)
        {
            widest = Math.Max(widest, Math.Min(Saturate(frame.Column, frame.TrailingFill), TableHeader.MaxColumns));
        }

        int columns = frame.GridColumns > 0 ? frame.GridColumns : Math.Clamp(widest, 1, TableHeader.MaxColumns);
        frame.Columns = columns;
        bool promote = complete > 0 && (_buffer.Row(0).HasHeaderMarker || TableHeader.ShouldPromoteFirstRow(_buffer, complete));
        BeginUnit();
        if (promote)
        {
            TableFormatter.WriteRow(_unit, _buffer, 0, columns);
        }
        else
        {
            TableFormatter.WriteEmptyRow(_unit, columns);
        }

        TableFormatter.WriteDelimiter(_unit, columns);
        if (!SubmitUnit(ref frame, endsLine: true, opensCell: false))
        {
            return false;
        }

        for (int r = promote ? 1 : 0; r < complete; r++)
        {
            BeginUnit();
            TableFormatter.WriteRow(_unit, _buffer, r, columns);
            if (!SubmitUnit(ref frame, endsLine: true, opensCell: false))
            {
                return false;
            }
        }

        int blankRun = 0;
        while (blankRun < complete - (promote ? 1 : 0) && TableFormatter.IsBlank(_buffer, complete - 1 - blankRun))
        {
            blankRun++;
        }

        frame.BlankRun = blankRun;
        _buffer.RemoveLeadingRows(complete, out int byteShift, out int cellShift);
        frame.RowRecord = frame.RowRecord >= 0 ? frame.RowRecord - complete : -1;
        frame.CellRecord = frame.CellRecord >= 0 ? frame.CellRecord - cellShift : -1;
        frame.PrevCellRecord = frame.PrevCellRecord >= cellShift ? frame.PrevCellRecord - cellShift : -1;
        ShiftFlatFrames(index, byteShift);
        frame.State = RealState.Streaming;
        return true;
    }

    // A single row is larger than the table buffer. DocSight writes what the row holds so far, and then each block of its cells (MD-LIM-03).
    private bool EnterRowStreaming(int index)
    {
        ref Frame frame = ref _frames[index];
        if (frame.State == RealState.Buffering)
        {
            // Nothing is written yet, and the header cannot be decided on a row that is still open. The header is empty, even when
            // Word marks this row as a header: a cut inside the row would leave a header row without its delimiter row.
            frame.Columns = frame.GridColumns > 0
                ? frame.GridColumns
                : Math.Clamp(Math.Min(Saturate(frame.Column, frame.TrailingFill), TableHeader.MaxColumns), 1, TableHeader.MaxColumns);
            BeginUnit();
            TableFormatter.WriteEmptyRow(_unit, frame.Columns);
            TableFormatter.WriteDelimiter(_unit, frame.Columns);
            if (!SubmitUnit(ref frame, endsLine: true, opensCell: false))
            {
                return false;
            }
        }

        frame.State = RealState.RowStreaming;
        int tail = TailStart(index);
        StreamRowStart(ref frame);

        // The cells of the row that the buffer holds go out first. The cell in progress goes out with the text that it has so far.
        int firstCell = _buffer.Row(frame.RowRecord).FirstCell;
        for (int cellIndex = firstCell; cellIndex < _buffer.CellCount; cellIndex++)
        {
            ref CellRecord cell = ref _buffer.Cell(cellIndex);
            bool current = frame.CellOpen && cellIndex == frame.CellRecord;
            StreamCellOpen(ref frame, cell.Span, cell.IsCovered, continues: false);
            ReadOnlySpan<byte> text = current ? _buffer.Slice(cell.Start, tail - cell.Start) : _buffer.TextOf(in cell);
            if (!text.IsEmpty && !StreamBlock(ref frame, text, startsBlock: true))
            {
                return false;
            }

            if (!current)
            {
                StreamCellClose(ref frame, cell.Span, continues: false);
            }
        }

        ShiftTail(index, tail);
        frame.RowRecord = -1;
        frame.CellRecord = -1;
        frame.PrevCellRecord = -1;
        return !Stopped;
    }

    // The arena offset from which a nested table that is still open holds text for its current row.
    private int TailStart(int index)
    {
        if (index + 1 < _count)
        {
            ref Frame nested = ref _frames[index + 1];
            if (nested.IsFlat && nested.RowOpen && nested.RowReady && !nested.RowDeleted)
            {
                return nested.LineStart + (nested.LineHasBreak ? 4 : 0);
            }
        }

        return _buffer.ByteLength;
    }

    // Drops the rows and cells of the buffer and the text before the tail.
    private void ShiftTail(int index, int tail)
    {
        _buffer.ClearKeepingTail(tail);
        ShiftFlatFrames(index, tail);
        if (index + 1 < _count && _frames[index + 1].IsFlat)
        {
            _frames[index + 1].LineHasBreak = false;
        }
    }

    private void ShiftFlatFrames(int index, int shift)
    {
        for (int i = index + 1; i < _count; i++)
        {
            ref Frame nested = ref _frames[i];
            nested.LineStart = Math.Max(0, nested.LineStart - shift);
            nested.CellStart = Math.Max(0, nested.CellStart - shift);
            nested.PrevCellStart = Math.Max(0, nested.PrevCellStart - shift);
        }
    }

    // ---- A table that may be a layout container (MD-TBL-08) ----

    private void CancelCandidate(ref Frame frame)
    {
        if (!frame.Candidate)
        {
            return;
        }

        frame.Candidate = false;
        if (_writer.IsCapturing)
        {
            _writer.DiscardCapture();
        }

        _buffer.ExternalBytes = 0;
    }

    // The first cell passed the table buffer. A table with a one-column grid becomes a layout container. Any other table is a data table.
    private void ResolveCandidateOverflow(int index)
    {
        ref Frame frame = ref _frames[index];
        if (frame.GridColumns == 1)
        {
            UnwrapCandidate(index);
        }
        else
        {
            CancelCandidate(ref frame);
        }
    }

    // Sends the blocks of the first cell to the gate, and writes every later block of the table as a normal block.
    private void UnwrapCandidate(int index)
    {
        ref Frame frame = ref _frames[index];
        frame.Candidate = false;
        if (!_writer.ReplayCapture())
        {
            Stopped = true;
        }

        ShiftTail(index, TailStart(index));
        frame.State = RealState.Unwrapped;
        frame.RowRecord = -1;
        frame.CellRecord = -1;
        frame.PrevCellRecord = -1;
    }

    // Accounts for the bytes that the capture log holds and makes room when they pass the limit.
    private bool AccountCapture(int index)
    {
        _buffer.ExternalBytes = _log.Length;
        while (_frames[index].Candidate && !_buffer.Fits(0))
        {
            if (!MakeRoom(index))
            {
                return false;
            }
        }

        return !Stopped;
    }

    // ---- The end of a real table ----

    private void FinishRealTable(int index)
    {
        ref Frame frame = ref _frames[index];
        switch (frame.State)
        {
            case RealState.Unwrapped:
                ReportUnwrappedTable(ref frame);
                break;
            case RealState.Buffering when frame.Candidate:
                FinishCandidate(ref frame);
                break;
            case RealState.Buffering:
                FinishBuffered(ref frame);
                break;
            default:
                ReportDeletedRows(ref frame, frame.Columns);
                if (_recorder is not null && frame.BlankRun > 0)
                {
                    // anydoc trims the blank rows at the end of the table, and DocSight cannot once it has written them.
                    _recorder.Structure("MD-LIM-03", "table_cells", frame.BlankRun * frame.Columns);
                }

                break;
        }

        _buffer.Clear();
    }

    // A candidate that stayed one cell is a layout container: its blocks are the content of the table.
    private void FinishCandidate(ref Frame frame)
    {
        if (!_writer.IsCapturing)
        {
            return;
        }

        // A code block that the first cell holds is a unit of the log once it ends.
        _writer.EndStyledRun();
        bool oneCell = frame.RowsKept == 1 && frame.CellsInRow == 1;
        if (!oneCell || _log.Count == 0)
        {
            _writer.DiscardCapture();
            return;
        }

        if (!_writer.ReplayCapture())
        {
            Stopped = true;
        }

        ReportUnwrappedTable(ref frame);
    }

    // Writes the buffered table as one unit: the header, the delimiter row and the rows, after trailing blank rows and columns are removed (MD-TBL-04).
    private void FinishBuffered(ref Frame frame)
    {
        int rows = _buffer.RowCount;
        while (rows > 0 && TableFormatter.IsBlank(_buffer, rows - 1))
        {
            rows--;
        }

        int width = 0;
        for (int r = 0; r < rows; r++)
        {
            width = Math.Max(width, TableFormatter.ContentEnd(_buffer, r));
        }

        if (rows == 0 || width == 0)
        {
            ReportDroppedTextShape(rows, width, promote: false);
            return;
        }

        bool promote = _buffer.Row(0).HasHeaderMarker || TableHeader.ShouldPromoteFirstRow(_buffer, rows);
        BeginUnit();
        if (promote)
        {
            TableFormatter.WriteRow(_unit, _buffer, 0, width);
        }
        else
        {
            TableFormatter.WriteEmptyRow(_unit, width);
        }

        TableFormatter.WriteDelimiter(_unit, width);
        for (int r = promote ? 1 : 0; r < rows; r++)
        {
            TableFormatter.WriteRow(_unit, _buffer, r, width);
        }

        SubmitUnit(ref frame, endsLine: true, opensCell: false);
        ReportDeletedRows(ref frame, width, promote);
        ReportDroppedTextShape(rows, width, promote);
    }

    // anydoc writes text that DocSight drops (a placeholder, hidden text), so a trailing row or column that holds only such text is not blank
    // in anydoc, and its table has more cells.
    private void ReportDroppedTextShape(int rows, int width, bool promote)
    {
        if (_recorder is null || _droppedRule is null)
        {
            return;
        }

        int anydocRows = _buffer.RowCount;
        while (anydocRows > 0 && TableFormatter.IsBlank(_buffer, anydocRows - 1, countDroppedText: true))
        {
            anydocRows--;
        }

        int anydocWidth = 0;
        for (int r = 0; r < anydocRows; r++)
        {
            anydocWidth = Math.Max(anydocWidth, TableFormatter.ContentEnd(_buffer, r, countDroppedText: true));
        }

        if (anydocRows == rows && anydocWidth == width)
        {
            return;
        }

        int header = promote ? 0 : 1;
        if (anydocRows == 0 || anydocWidth == 0)
        {
            return;
        }

        if (rows == 0 || width == 0)
        {
            // DocSight writes no table, and anydoc writes one with an empty header row.
            _recorder.Structure(_droppedRule, "tables", -1);
            _recorder.Structure(_droppedRule, "table_header_rows", -1);
            _recorder.Structure(_droppedRule, "table_cells", -((anydocRows + 1) * anydocWidth));
            return;
        }

        int delta = ((rows + header) * width) - ((anydocRows + header) * anydocWidth);
        if (delta != 0)
        {
            _recorder.Structure(_droppedRule, "table_cells", delta);
        }

    }

    // anydoc writes the cells of a deleted row, so the table has more cells than DocSight writes (MD-SPC-04). It does not read the rows that
    // a content control or a custom XML element wraps, so a table with only such rows is no table in anydoc (MD-SPC-02).
    private void ReportDeletedRows(ref Frame frame, int width, bool promote = false)
    {
        if (_recorder is null || width == 0)
        {
            return;
        }

        if (frame.DeletedRows > 0)
        {
            _recorder.Structure("MD-SPC-04", "table_cells", -frame.DeletedRows * width);
        }

        if (frame.WrappedRows == 0 || frame.WrappedRows < frame.RowsKept)
        {
            // When only some rows are wrapped, the header that anydoc chooses for the rows that it reads can differ from the header of
            // DocSight, so the difference in cells is not known.
            return;
        }

        // Every row is wrapped, so anydoc writes no table at all.
        _recorder.Structure("MD-SPC-02", "tables", 1);
        _recorder.Structure("MD-SPC-02", "table_cells", (frame.WrappedRows + (promote ? 0 : 1)) * width);
        _recorder.Structure("MD-SPC-02", "table_header_rows", 1);
    }

    // anydoc writes a layout container as a table of one column with an empty header (MD-TBL-08).
    private void ReportUnwrappedTable(ref Frame frame)
    {
        if (_recorder is null || frame.RowsKept == 0)
        {
            return;
        }

        _recorder.Structure("MD-TBL-08", "tables", -1);
        _recorder.Structure("MD-TBL-08", "table_cells", -(frame.RowsKept + (frame.HeaderMarkerOnFirstRow ? 0 : 1)));
        _recorder.Structure("MD-TBL-08", "table_header_rows", -1);
    }

    private void BeginUnit()
    {
        _unit.Clear();
        _unit.Reserve(MarkdownBlockWriter.Headroom);
    }

    private bool SubmitUnit(ref Frame frame, bool endsLine, bool opensCell)
    {
        bool written = _writer.WriteTableUnit(_unit, opensTable: !frame.OpenedTable, endsLine, opensCell);
        frame.OpenedTable = true;
        if (!written)
        {
            Stopped = true;
        }

        return written;
    }
}

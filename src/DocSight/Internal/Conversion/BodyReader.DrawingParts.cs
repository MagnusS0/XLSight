// Chart and SmartArt text follow the behavior of anydoc (MIT): https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/drawingml.rs. See THIRD-PARTY-NOTICES.txt in the package.
using System.Buffers.Text;
using System.Runtime.InteropServices;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using static DocSight.Internal.Xml.Utf8WhiteSpace;

namespace DocSight.Internal.Conversion;

// Blocks that come from a part that a drawing names: the points of a SmartArt diagram (MD-SPC-09) and the title and table of a chart (MD-SPC-08). The part is read when the drawing ends, by the second
// reader of the DrawingPartSource, so the main part stays open and at its place. The blocks are a story without an element (MD-SPC-01, MD-LST-06).
internal sealed partial class BodyReader
{
    // The most items that one diagram writes, and the most bytes of text that one item keeps.
    private const int MaxDiagramItems = 1024;
    private const int MaxDiagramItemBytes = 1024;

    private readonly DrawingPartSource? _drawingParts;

    // The text of the chart that is read, rented at the first chart.
    private ChartBuffer? _chart;

    // The marker of every item of a diagram. It sits in the marker slot of the story that holds the items, and the slot gets its old marker back.
    private ListItemMarker? _diagramMarker;

    // Opens the part that the drawing names, or returns null when the drawing writes nothing: no usable relationship, a drawing that is not shown (the part
    // stays closed), or a probe of a notes part, which counts the drawing as content instead of reading the part (MD-NOTE-02).
    private OoxmlReader? OpenDrawingPart(int record, RelationshipKind kind)
    {
        if (record < 0 || _drawingParts is null)
        {
            return null;
        }

        Relationship relationship = _relationships.At(record);
        if (relationship.IsExternal || relationship.Kind != kind || !AnchorShown(out _))
        {
            return null;
        }

        if (_probe)
        {
            _probeContent = true;
            return null;
        }

        return _drawingParts.Open(_reader.PartPath, in relationship);
    }

    // Writes the points of the data part that the drawing names, as a bullet list that follows the text before the drawing.
    private void WriteDiagram(int record)
    {
        if (OpenDrawingPart(record, RelationshipKind.DiagramData) is not { } part)
        {
            return;
        }

        int frame = BeginAttachedBlocks(shown: true, rule: null);
        int slot = _storyTop;
        _markers ??= new ListItemMarker?[MaxStoryDepth + 1];
        ListItemMarker? saved = _markers[slot];
        _markers[slot] = _diagramMarker ??= new ListItemMarker { Kind = MarkerKind.Bullet, NumId = ListItemMarker.SmartArtNumId };
        bool capped = false;
        try
        {
            capped = WriteDiagramPoints(part, slot);
        }
        finally
        {
            _markers[slot] = saved;
            _drawingParts?.Close(capped);
        }

        EndAttachedBlocks(frame);
    }

    // Where the reader of a diagram part is: the depths of the open dgm:pt and of its dgm:t (-1 when none is open), and the item that is being built.
    [StructLayout(LayoutKind.Auto)]
    private struct PointState
    {
        public int Items;
        public int PointDepth;
        public int TextDepth;
        public int Room;
        public bool TextSeen;
        public bool Began;
    }

    // Reads the part once and writes each point with text as one item, when the text of the point ends. A point is a dgm:pt, its text is all text under
    // its first dgm:t, and the paragraphs of the text have no separator between them. Returns true when the reader stopped at the item cap.
    // A part that is damaged after some points keeps them, and the sidecar says that DocSight has these items and anydoc has none.
    private bool WriteDiagramPoints(OoxmlReader part, int slot)
    {
        var state = new PointState { PointDepth = -1, TextDepth = -1 };
        try
        {
            while (part.Read() && !Stopped)
            {
                if (part.Kind == OoxmlEventKind.Start && part.Namespace == NsClass.Dgm)
                {
                    StartDiagramElement(part, ref state);
                }
                else if (part.Kind == OoxmlEventKind.Text && state.TextDepth >= 0 && !AppendDiagramText(part, ref state, slot))
                {
                    return true;
                }
                else if (part.Kind == OoxmlEventKind.End)
                {
                    EndDiagramElement(part, ref state);
                }
            }
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            if (state.Items > 0)
            {
                _recorder?.Structure("MD-SPC-09", "list_items_unordered", state.Items);
            }
        }

        return false;
    }

    private void StartDiagramElement(OoxmlReader part, ref PointState state)
    {
        if (state.PointDepth < 0 && Is(part.LocalName, "pt"u8))
        {
            state.PointDepth = part.Depth;
            state.TextSeen = false;
        }
        else if (state.TextDepth < 0 && !state.TextSeen && state.PointDepth >= 0 && part.Depth == state.PointDepth + 1 && Is(part.LocalName, "t"u8))
        {
            state.TextDepth = part.Depth;
            state.TextSeen = true;
            state.Began = false;
            state.Room = MaxDiagramItemBytes;
            _cleaner.Reset();
        }
    }

    // The end of the text finishes the item. A text that the end of the part closed, or that the budget cut, is not a point that was read.
    private void EndDiagramElement(OoxmlReader part, ref PointState state)
    {
        if (part.Depth == state.TextDepth)
        {
            state.TextDepth = -1;
            if (state.Began && !part.IsRepaired)
            {
                FinishParagraph();
                state.Items++;
            }
        }
        else if (part.Depth == state.PointDepth)
        {
            state.PointDepth = -1;
        }
    }

    // Appends a chunk of the text of the open point. The first chunk with a word starts the item, so a point of white space writes nothing.
    // Returns false when the point would be the first one over the cap. The text is cut at the room of the item, at a code point, and the rest is dropped.
    private bool AppendDiagramText(OoxmlReader part, ref PointState state, int slot)
    {
        ReadOnlySpan<byte> cleaned = _cleaner.Clean(part.Text, part.IsCData);
        if (!state.Began)
        {
            if (!HasNonWhiteSpace(cleaned))
            {
                return true;
            }

            if (state.Items == MaxDiagramItems)
            {
                return false;
            }

            BeginDiagramItem(slot);
            state.Began = true;
        }

        int length = CodePointBoundary(cleaned, state.Room);
        if (length < cleaned.Length)
        {
            _recorder?.Dropped("MD-SPC-09", cleaned[length..]);
        }

        if (length > 0)
        {
            AppendVisible(cleaned[..length]);
            state.Room -= length;
        }

        return true;
    }

    // A new paragraph that is an item of the diagram list. It has no style, no numbering of its own and no run properties, and it is a list item in anydoc too.
    private void BeginDiagramItem(int slot)
    {
        BeginParagraph();
        _para.Resolved = true;
        _para.NumberingResolved = true;
        _para.AnydocItem = true;
        _para.HeadingLevel = 0;
        _para.Base = RunToggles.None;
        _para.MarkerSlot = (sbyte)slot;
        _run.Begin();
        EnsureRun();
    }

    // Slots of a chart text that is not kept: Ignore for a point that anydoc does not write either, Drop for text that a cap removes (the sidecar reports it).
    private const int Ignore = -1;
    private const int Drop = -2;

    // Where the reader of a chart part is. A depth is -1 when its element is not open. Seen has the bits of the tx, cat and val of the series (1, 2, 4).
    [StructLayout(LayoutKind.Auto)]
    private struct ChartState
    {
        public int SerDepth, Column, Seen, Part, PartDepth, PtDepth, Index, Ordinal, ValueDepth, Slot, Owner;
        public int AxisDepth, TitleDepth, TitleBase, ParaDepth, ParaStart;
        public bool AxisSeen, TitleSeen, AxisTitleSeen, TitleBoth, ParaText, NameSeen;
    }

    // Reads the chart part to its end, and then writes the title and the table. Nothing is written while it reads, so a damaged part, or one that the budget
    // cuts, writes nothing. A chart that has neither title nor table does not split its paragraph.
    private void WriteChart(int record)
    {
        if (OpenDrawingPart(record, RelationshipKind.Chart) is not { } part)
        {
            return;
        }

        ChartBuffer chart = _chart ??= new ChartBuffer();
        chart.Reset();
        bool complete = false;
        try
        {
            ReadChart(part, chart);
            complete = _drawingParts?.BudgetEnded == false;
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // The part is damaged.
        }
        finally
        {
            _drawingParts?.Close();
        }

        ReadOnlySpan<byte> title = ChartTitle(chart, 0);
        bool table = chart.Series > 0 && chart.Rows > 0;
        if (!complete || Stopped || (title.IsEmpty && !table))
        {
            return;
        }

        int frame = BeginAttachedBlocks(shown: true, rule: null);
        WriteChartCell(title, bold: true);
        if (table)
        {
            WriteChartTable(chart);
        }

        EndAttachedBlocks(frame);
    }

    // The text of a title: its paragraphs with text joined by a space, else all text of the element. A title of white space is no title.
    private static ReadOnlySpan<byte> ChartTitle(ChartBuffer chart, int index)
    {
        ReadOnlySpan<byte> text = chart.Text(ChartBuffer.Title(index));
        text = text.IsEmpty ? chart.Text(ChartBuffer.Title(index + 1)) : text;
        return HasNonWhiteSpace(text) ? text : default;
    }

    // One paragraph of the chart, the title in bold or the text of a cell. An empty cell writes no paragraph.
    private void WriteChartCell(ReadOnlySpan<byte> text, bool bold = false)
    {
        if (text.IsEmpty || Stopped)
        {
            return;
        }

        BeginParagraph();
        _para.Resolved = true;
        _para.NumberingResolved = true;
        _para.HeadingLevel = 0;
        _para.Base = RunToggles.None;
        _run.Begin();
        _run.Resolved = true;
        _run.Value = new ResolvedRunProperties(bold ? RunToggles.Bold : RunToggles.None, RunToggles.None);
        AppendVisible(text);
        FinishParagraph();
    }

    // A table with a header row, through the table writer, as a table of the document is written. A row without any text (a gap of the indexes) is not written.
    private void WriteChartTable(ChartBuffer chart)
    {
        EnsureAnchorsWritten();
        _tables.BeginTable();
        _tables.SetGrid(chart.Series + 1);
        for (int row = -1; row < chart.Rows; row++)
        {
            if (row >= 0 && !chart.RowHasText(row))
            {
                continue;
            }

            _tables.BeginRow();
            if (row < 0)
            {
                _tables.MarkRowHeader();
            }

            for (int column = 0; column <= chart.Series; column++)
            {
                _tables.BeginCell();
                _tables.BeginCellContent();
                WriteChartCell(row >= 0 ? chart.Text(ChartBuffer.Cell(column, row)) : column == 0 ? ChartTitle(chart, 2) : chart.Text(ChartBuffer.Cell(column, ChartBuffer.MaxRows)));
                _tables.EndCell();
            }

            _tables.EndRow();
        }

        _tables.EndTable();
    }

    private void ReadChart(OoxmlReader part, ChartBuffer chart)
    {
        var state = new ChartState { SerDepth = -1, PartDepth = -1, PtDepth = -1, ValueDepth = -1, AxisDepth = -1, TitleDepth = -1, ParaDepth = -1, Owner = -1 };
        while (part.Read() && !Stopped)
        {
            switch (part.Kind)
            {
                case OoxmlEventKind.Start when part.Namespace is NsClass.Chart or NsClass.A:
                    StartChartElement(part, chart, ref state);
                    break;
                case OoxmlEventKind.Text when state.ValueDepth >= 0 || state.TitleDepth >= 0:
                    StoreChartText(_cleaner.Clean(part.Text, part.IsCData), chart, in state);
                    state.ParaText |= state.ParaDepth >= 0 && HasNonWhiteSpace(part.Text);
                    break;
                case OoxmlEventKind.End:
                    EndChartElement(part.Depth, chart, ref state);
                    break;
            }
        }
    }

    private void StartChartElement(OoxmlReader part, ChartBuffer chart, ref ChartState s)
    {
        int depth = part.Depth;
        ReadOnlySpan<byte> local = part.LocalName;
        if (s.TitleDepth >= 0)
        {
            if (part.Namespace == NsClass.A && s.ParaDepth < 0 && Is(local, "p"u8))
            {
                int slot = ChartBuffer.Title(s.TitleBase);
                (s.ParaDepth, s.ParaStart, s.ParaText) = (depth, chart.Length(slot), false);
                if (s.ParaStart > 0)
                {
                    chart.Store(slot, " "u8);
                }
            }
        }
        else if (part.Namespace != NsClass.Chart || s.ValueDepth >= 0)
        {
            return;
        }
        else if (Is(local, "title"u8))
        {
            // The first title of the part is the chart title. The title of the first category axis is the axis title. One title can be both.
            bool first = !s.TitleSeen;
            bool axis = s.AxisDepth >= 0 && depth == s.AxisDepth + 1 && !s.AxisTitleSeen;
            if (first || axis)
            {
                (s.TitleDepth, s.TitleBase, s.TitleBoth) = (depth, first ? 0 : 2, first && axis);
                s.TitleSeen = true;
                s.AxisTitleSeen |= axis;
                _cleaner.Reset();
            }
        }
        else if (s.SerDepth >= 0)
        {
            StartSeriesElement(part, chart, ref s);
        }
        else if (Is(local, "ser"u8))
        {
            (s.SerDepth, s.Column, s.Seen, s.NameSeen) = (depth, chart.AddSeries(), 0, false);
        }
        else if (Is(local, "catAx"u8) && !s.AxisSeen)
        {
            (s.AxisSeen, s.AxisDepth) = (true, depth);
        }
    }

    // Inside a series: its first tx, cat and val hold the name, the categories and the values. A point is a pt of a cat or a val, and its v is its text.
    private void StartSeriesElement(OoxmlReader part, ChartBuffer chart, ref ChartState s)
    {
        int depth = part.Depth;
        ReadOnlySpan<byte> local = part.LocalName;
        if (s.PartDepth < 0)
        {
            int kind = Is(local, "tx"u8) ? 1 : Is(local, "cat"u8) ? 2 : Is(local, "val"u8) ? 4 : 0;
            if (depth == s.SerDepth + 1 && kind != 0 && (s.Seen & kind) == 0)
            {
                (s.PartDepth, s.Part, s.Ordinal) = (depth, kind, 0);
                s.Seen |= kind;
            }
        }
        else if (s.Part != 1 && s.PtDepth < 0 && Is(local, "pt"u8))
        {
            (s.PtDepth, s.Index) = (depth, PointIndex(part, s.Ordinal++));
        }
        else if (s.ValueDepth < 0 && Is(local, "v"u8) && (s.Part == 1 ? !s.NameSeen : s.PtDepth >= 0 && depth == s.PtDepth + 1))
        {
            s.NameSeen |= s.Part == 1;
            s.Slot = s.Part == 1 ? SeriesSlot(s.Column, ChartBuffer.MaxRows) : PointSlot(chart, ref s);
            s.ValueDepth = depth;
            _cleaner.Reset();
            if (s.Slot >= 0 && !chart.Begin(s.Slot))
            {
                s.Slot = Ignore;
            }
        }
    }

    private static int SeriesSlot(int column, int row) => column < 0 ? Drop : ChartBuffer.Cell(column, row);

    // The index of a point, or its place in the list when the index is missing.
    private static int PointIndex(OoxmlReader part, int ordinal) =>
        (part.TryGetAttribute(NsClass.Unbound, "idx"u8, out ReadOnlySpan<byte> raw) || part.TryGetAttribute(NsClass.Chart, "idx"u8, out raw))
        && Utf8Parser.TryParse(raw, out int index, out int used) && used == raw.Length && index >= 0 ? index : ordinal;

    // The slot of a point. Only the first series with a category point gives the categories, and they give the rows. Rows beyond the cap are dropped.
    private static int PointSlot(ChartBuffer chart, ref ChartState s)
    {
        bool category = s.Part == 2;
        if (category)
        {
            s.Owner = s.Owner < 0 ? s.Column : s.Owner;
            if (s.Owner != s.Column)
            {
                return Ignore;
            }

            chart.Rows = Math.Max(chart.Rows, (int)Math.Min((long)s.Index + 1, ChartBuffer.MaxRows));
        }

        return s.Index >= ChartBuffer.MaxRows ? Drop : SeriesSlot(category ? 0 : s.Column, s.Index);
    }

    // Stores a chunk of text in the open slot, cut at the room of the slot. What the cut removes goes to the sidecar.
    private void StoreChartText(ReadOnlySpan<byte> cleaned, ChartBuffer chart, in ChartState s)
    {
        int slot = s.ValueDepth >= 0 ? s.Slot : ChartBuffer.Title(s.TitleBase + (s.ParaDepth >= 0 ? 0 : 1));
        if (slot == Ignore)
        {
            return;
        }

        int length = slot >= 0 ? CodePointBoundary(cleaned, chart.Room(slot)) : 0;
        if (length > 0)
        {
            chart.Store(slot, cleaned[..length]);
        }

        if (length < cleaned.Length)
        {
            _recorder?.Dropped("MD-SPC-08", cleaned[length..]);
        }
    }

    private static void EndChartElement(int depth, ChartBuffer chart, ref ChartState s)
    {
        if (depth == s.ValueDepth)
        {
            s.ValueDepth = -1;
        }
        else if (depth == s.PtDepth)
        {
            s.PtDepth = -1;
        }
        else if (depth == s.PartDepth)
        {
            s.PartDepth = -1;
        }
        else if (depth == s.SerDepth)
        {
            s.SerDepth = -1;
        }
        else if (depth == s.AxisDepth)
        {
            s.AxisDepth = -1;
        }
        else if (depth == s.ParaDepth)
        {
            // A paragraph without text leaves no trace, not even its separator.
            s.ParaDepth = -1;
            if (!s.ParaText)
            {
                chart.Cut(ChartBuffer.Title(s.TitleBase), s.ParaStart);
            }
        }
        else if (depth == s.TitleDepth)
        {
            s.TitleDepth = -1;
            for (int i = 0; i < 2 && s.TitleBoth; i++)
            {
                chart.Store(ChartBuffer.Title(2 + i), chart.Text(ChartBuffer.Title(i)));
            }
        }
    }
}

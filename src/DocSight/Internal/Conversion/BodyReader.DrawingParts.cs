using System.Buffers.Text;
using System.Runtime.InteropServices;
using System.Text;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Sight.Common.Markdown;
// Chart and SmartArt text follow the behavior of anydoc (MIT): https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/drawingml.rs. See THIRD-PARTY-NOTICES.txt in the package.
using static Sight.Common.Text.Utf8WhiteSpace;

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
        if (relationship.IsExternal || relationship.Kind != kind || !AnchorShown())
        {
            return null;
        }

        if (_probe)
        {
            // The part is not opened, but it must be in the package: a drawing without a part writes nothing and does not make a note visible.
            // The lookup stops once the note has content.
            // A header or footer compares the drawings by the name of the part, so two parts with different charts or diagrams differ.
            if ((!_probeContent || IsHeaderOrFooter) && _drawingParts.Exists(_reader.PartPath, in relationship, out string? partName))
            {
                ProbeMark(Encoding.UTF8.GetBytes(partName));
            }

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

        int frame = BeginAttachedBlocks(shown: true);
        int slot = _storyTop;
        _markers ??= new ListItemMarker?[MaxStoryDepth + 1];
        ListItemMarker? saved = _markers[slot];
        _markers[slot] = _diagramMarker ??= new ListItemMarker { Kind = MarkerKind.Bullet, NumId = ListNumbering.SmartArtNumId };
        try
        {
            WriteDiagramPoints(part, slot);
        }
        finally
        {
            _markers[slot] = saved;
            _drawingParts?.Close();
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
    // its first dgm:t, and the paragraphs of the text have no separator between them. The reader stops at the item cap.
    // A part that is damaged after some points keeps them.
    private void WriteDiagramPoints(OoxmlReader part, int slot)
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
                    return;
                }
                else if (part.Kind == OoxmlEventKind.End)
                {
                    EndDiagramElement(part, ref state);
                }
            }
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A part that is damaged after some points keeps them.
        }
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
        if (length > 0)
        {
            AppendVisible(cleaned[..length]);
            state.Room -= length;
        }

        return true;
    }

    // A new paragraph that is an item of the diagram list. It has no style, no numbering of its own and no run properties.
    private void BeginDiagramItem(int slot)
    {
        BeginParagraph();
        _para.StyleResolved = true;
        _para.NumberingResolved = true;
        _para.HeadingLevel = 0;
        _para.Base = RunToggles.None;
        _para.MarkerSlot = (sbyte)slot;
        _run.Begin();
        EnsureRunStyle();
    }

    // The slot of a chart text that is not kept: a point of another series, or one beyond a cap.
    private const int Ignore = -1;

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

            // A part that ends inside an element is cut: the reader closes the open elements, and the cached values may be partial.
            complete = part.UnclosedAtEndCount == 0;
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // The part is damaged.
        }
        finally
        {
            complete &= !_drawingParts!.Close();
        }

        ReadOnlySpan<byte> title = ChartTitle(chart, 0);
        bool table = chart.Series > 0 && chart.Rows > 0;
        if (!complete || Stopped || (title.IsEmpty && !table))
        {
            return;
        }

        int frame = BeginAttachedBlocks(shown: true);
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
        _para.StyleResolved = true;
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
        while (part.Read() && !Stopped)
        {
            switch (part.Kind)
            {
                case OoxmlEventKind.Start when part.Namespace is NsClass.Chart or NsClass.A:
                    StartChartElement(part, chart);
                    break;
                case OoxmlEventKind.Text when chart.ValueDepth >= 0 || chart.TitleDepth >= 0:
                    StoreChartText(_cleaner.Clean(part.Text, part.IsCData), chart);
                    chart.ParaText |= chart.ParaDepth >= 0 && HasNonWhiteSpace(part.Text);
                    break;
                case OoxmlEventKind.End:
                    EndChartElement(part.Depth, chart);
                    break;
            }
        }
    }

    private void StartChartElement(OoxmlReader part, ChartBuffer chart)
    {
        int depth = part.Depth;
        ReadOnlySpan<byte> local = part.LocalName;
        if (chart.TitleDepth >= 0)
        {
            if (part.Namespace == NsClass.Chart && Is(local, "f"u8))
            {
                // The formula of a linked title is not text of the title. The cached text is.
                part.SkipChildren();
            }
            else if (part.Namespace == NsClass.A && chart.ParaDepth < 0 && Is(local, "p"u8))
            {
                int slot = ChartBuffer.Title(chart.TitleBase);
                (chart.ParaDepth, chart.ParaStart, chart.ParaText) = (depth, chart.Length(slot), false);
                if (chart.ParaStart > 0)
                {
                    chart.Store(slot, " "u8);
                }
            }
        }
        else if (part.Namespace != NsClass.Chart || chart.ValueDepth >= 0)
        {
            return;
        }
        else if (Is(local, "title"u8))
        {
            // The first title of the part is the chart title. The title of the first category axis is the axis title. One title can be both.
            bool first = !chart.TitleSeen;
            bool axis = chart.AxisDepth >= 0 && depth == chart.AxisDepth + 1 && !chart.AxisTitleSeen;
            if (first || axis)
            {
                (chart.TitleDepth, chart.TitleBase, chart.TitleBoth) = (depth, first ? 0 : 2, first && axis);
                chart.TitleSeen = true;
                chart.AxisTitleSeen |= axis;
                _cleaner.Reset();
            }
        }
        else if (chart.SerDepth >= 0)
        {
            StartSeriesElement(part, chart);
        }
        else if (Is(local, "ser"u8))
        {
            (chart.SerDepth, chart.Column, chart.Seen, chart.NameSeen) = (depth, chart.AddSeries(), 0, false);
        }
        else if (Is(local, "catAx"u8) && !chart.AxisSeen)
        {
            (chart.AxisSeen, chart.AxisDepth) = (true, depth);
        }
    }

    // Inside a series: its first tx, cat and val hold the name, the categories and the values. A point is a pt of a cat or a val, and its v is its text.
    private void StartSeriesElement(OoxmlReader part, ChartBuffer chart)
    {
        int depth = part.Depth;
        ReadOnlySpan<byte> local = part.LocalName;
        if (chart.PartDepth < 0)
        {
            int kind = Is(local, "tx"u8) ? 1 : Is(local, "cat"u8) ? 2 : Is(local, "val"u8) ? 4 : 0;
            if (depth == chart.SerDepth + 1 && kind != 0 && (chart.Seen & kind) == 0)
            {
                (chart.PartDepth, chart.Part, chart.Ordinal) = (depth, kind, 0);
                chart.Seen |= kind;
            }
        }
        else if (chart.Part != 1 && chart.PtDepth < 0 && Is(local, "pt"u8))
        {
            (chart.PtDepth, chart.Index) = (depth, PointIndex(part, chart.Ordinal++));
        }
        else if (chart.ValueDepth < 0 && Is(local, "v"u8) && (chart.Part == 1 ? !chart.NameSeen : chart.PtDepth >= 0 && depth == chart.PtDepth + 1))
        {
            chart.NameSeen |= chart.Part == 1;
            chart.Target = chart.Part == 1 ? SeriesSlot(chart.Column, ChartBuffer.MaxRows) : PointSlot(chart);
            chart.ValueDepth = depth;
            _cleaner.Reset();
            if (chart.Target >= 0 && !chart.Begin(chart.Target))
            {
                chart.Target = Ignore;
            }
        }
    }

    private static int SeriesSlot(int column, int row) => column < 0 ? Ignore : ChartBuffer.Cell(column, row);

    // The index of a point, or its place in the list when the index is missing.
    private static int PointIndex(OoxmlReader part, int ordinal) =>
        (part.TryGetAttribute(NsClass.Unbound, "idx"u8, out ReadOnlySpan<byte> raw) || part.TryGetAttribute(NsClass.Chart, "idx"u8, out raw))
        && ParsePointIndex(OoxmlValues.Decoded(raw), out int index) ? index : ordinal;

    private static bool ParsePointIndex(ReadOnlySpan<byte> raw, out int index) =>
        Utf8Parser.TryParse(raw, out index, out int used) && used == raw.Length && index >= 0;

    // The slot of a point. Only the first series with a category point gives the categories, and they give the rows. Rows beyond the cap are dropped.
    private static int PointSlot(ChartBuffer chart)
    {
        bool category = chart.Part == 2;
        if (category)
        {
            chart.Owner = chart.Owner < 0 ? chart.Column : chart.Owner;
            if (chart.Owner != chart.Column)
            {
                return Ignore;
            }

            chart.Rows = Math.Max(chart.Rows, (int)Math.Min((long)chart.Index + 1, ChartBuffer.MaxRows));
        }

        return chart.Index >= ChartBuffer.MaxRows ? Ignore : SeriesSlot(category ? 0 : chart.Column, chart.Index);
    }

    // Stores a chunk of text in the open slot, cut at the room of the slot.
    private static void StoreChartText(ReadOnlySpan<byte> cleaned, ChartBuffer chart)
    {
        int slot = chart.ValueDepth >= 0 ? chart.Target : ChartBuffer.Title(chart.TitleBase + (chart.ParaDepth >= 0 ? 0 : 1));
        if (slot == Ignore)
        {
            return;
        }

        int length = CodePointBoundary(cleaned, chart.Room(slot));
        if (length > 0)
        {
            chart.Store(slot, cleaned[..length]);
        }

    }

    private static void EndChartElement(int depth, ChartBuffer chart)
    {
        if (depth == chart.ValueDepth)
        {
            chart.ValueDepth = -1;
        }
        else if (depth == chart.PtDepth)
        {
            chart.PtDepth = -1;
        }
        else if (depth == chart.PartDepth)
        {
            chart.PartDepth = -1;
        }
        else if (depth == chart.SerDepth)
        {
            chart.SerDepth = -1;
        }
        else if (depth == chart.AxisDepth)
        {
            chart.AxisDepth = -1;
        }
        else if (depth == chart.ParaDepth)
        {
            // A paragraph without text leaves no trace, not even its separator.
            chart.ParaDepth = -1;
            if (!chart.ParaText)
            {
                chart.Cut(ChartBuffer.Title(chart.TitleBase), chart.ParaStart);
            }
        }
        else if (depth == chart.TitleDepth)
        {
            chart.TitleDepth = -1;
            for (int i = 0; i < 2 && chart.TitleBoth; i++)
            {
                chart.Store(ChartBuffer.Title(2 + i), chart.Text(ChartBuffer.Title(i)));
            }
        }
    }
}

using System.Globalization;
using System.Text;
using System.Text.Unicode;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Sight.Common.Charts;
using Sight.Common.Diagrams;
using Sight.Common.Markdown;
// Chart and SmartArt text follow the behavior of anydoc (MIT): https://github.com/firecrawl/anydoc/blob/0a6a4fd/src/shared/drawingml.rs. See THIRD-PARTY-NOTICES.txt in the package.

namespace DocSight.Internal.Conversion;

// Blocks that come from a part that a drawing names: the points of a SmartArt diagram (MD-SPC-09) and the title and table of a chart (MD-SPC-08). The part is read when the drawing ends, by the second
// reader of the DrawingPartSource, so the main part stays open and at its place. The blocks are a story without an element (MD-SPC-01, MD-LST-06).
internal sealed partial class BodyReader
{
    // The most items that one diagram writes, and the most bytes of text that one item keeps.
    private static readonly DiagramLimits s_diagramLimits = new(MaxItems: 1024, MaxItemBytes: 1024);

    private readonly DrawingPartSource? _drawingParts;

    // The sizes of a chart table (MD-SPC-08, MD-LIM-03): 128 rows, 32 series, 64 KiB of cell text.
    private static readonly ChartLimits s_chartLimits = new(MaxRows: 128, MaxSeries: 32, TextBytes: 64 * 1024, Options: ChartOptions.XyTable | ChartOptions.NumberFormats);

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

    // Reads the part once and writes each point with text as one item, when the text of the point ends. The reader stops at the item cap.
    // A part that is damaged after some points keeps them.
    private void WriteDiagramPoints(OoxmlReader part, int slot)
    {
        try
        {
            DiagramReader.Read(new DiagramXml(part, this), new DiagramItems(this, slot), s_diagramLimits);
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A part that is damaged after some points keeps them.
        }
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

    // Reads the chart part to its end, and then writes the title and the table. Nothing is written while it reads, so a damaged part, or one that the budget
    // cuts, writes nothing. A chart that has neither title nor table does not split its paragraph.
    private void WriteChart(int record)
    {
        if (OpenDrawingPart(record, RelationshipKind.Chart) is not { } part)
        {
            return;
        }

        ChartBuffer chart = _chart ??= new ChartBuffer(s_chartLimits);
        chart.Reset();
        bool complete = false;
        try
        {
            ChartReader.Read(new ChartXml(part, this), chart);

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

        ReadOnlySpan<byte> title = chart.TitleText(0);
        bool table = chart.Series > 0 && chart.Rows > 0;
        if (!complete || Stopped || (title.IsEmpty && !table && !chart.HasXyTable))
        {
            return;
        }

        int frame = BeginAttachedBlocks(shown: true);
        WriteChartCell(title, bold: true);
        if (table)
        {
            WriteChartTable(chart);
        }

        if (chart.HasXyTable)
        {
            WriteXyTable(chart);
        }

        WriteChartRowsPast(chart.RowsPast + chart.XyRowsPast);
        EndAttachedBlocks(frame);
    }

    // The line for the rows that the cap of the chart tables left out (MD-SPC-15), in bold and in the form of the notice of a cut output.
    private void WriteChartRowsPast(int count)
    {
        Span<byte> line = stackalloc byte[64];
        if (count > 0 && Utf8.TryWrite(line, CultureInfo.InvariantCulture, $"[DocSight: {count} more chart rows not written]", out int length))
        {
            WriteChartCell(line[..length], bold: true);
        }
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
        _tables.SetGrid(chart.Columns);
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

            for (int column = 0; column < chart.Columns; column++)
            {
                _tables.BeginCell();
                _tables.BeginCellContent();
                WriteChartCell(row >= 0 ? chart.CellText(row, column) : chart.HeaderText(column));
                _tables.EndCell();
            }

            _tables.EndRow();
        }

        _tables.EndTable();
    }

    // The points of the scatter and bubble series: a table with a header row and one row for each point (MD-SPC-13). A row without any text is not written.
    private void WriteXyTable(ChartBuffer chart)
    {
        EnsureAnchorsWritten();
        _tables.BeginTable();
        _tables.SetGrid(chart.XyColumnCount);
        for (int row = -1; row < chart.XyRows; row++)
        {
            if (row >= 0 && !chart.XyRowHasText(row))
            {
                continue;
            }

            _tables.BeginRow();
            if (row < 0)
            {
                _tables.MarkRowHeader();
            }

            for (int column = 0; column < chart.XyColumnCount; column++)
            {
                _tables.BeginCell();
                _tables.BeginCellContent();
                WriteChartCell(row >= 0 ? chart.XyCellText(row, column) : XyHeader(column));
                _tables.EndCell();
            }

            _tables.EndRow();
        }

        _tables.EndTable();
    }

    private static ReadOnlySpan<byte> XyHeader(int column) => column switch
    {
        0 => "Series"u8,
        1 => "x"u8,
        2 => "y"u8,
        _ => "size"u8,
    };

    // The reader of a diagram part, as the shared diagram reader sees it. The reader stops when the output has stopped.
    private readonly struct DiagramXml(OoxmlReader part, BodyReader owner) : IDiagramXml
    {
        public DiagramEventKind Kind => part.Kind switch
        {
            OoxmlEventKind.Start => DiagramEventKind.Start,
            OoxmlEventKind.End => DiagramEventKind.End,
            OoxmlEventKind.Text => DiagramEventKind.Text,
            _ => DiagramEventKind.Other,
        };

        public bool IsDiagramElement => part.Namespace == NsClass.Dgm;

        public int Depth => part.Depth;

        public ReadOnlySpan<byte> LocalName => part.LocalName;

        public bool IsRepaired => part.IsRepaired;

        public bool Read() => part.Read() && !owner.Stopped;

        public ReadOnlySpan<byte> CleanText() => owner._cleaner.Clean(part.Text, part.IsCData);

        public void ResetText() => owner._cleaner.Reset();

        public bool TryGetAttribute(ReadOnlySpan<byte> name, out ReadOnlySpan<byte> value)
        {
            bool found = part.TryGetAttribute(NsClass.Unbound, name, out ReadOnlySpan<byte> raw);
            value = found ? OoxmlValues.Decoded(raw) : default;
            return found;
        }
    }

    // The items of the diagram list: each point with text is a paragraph of the story slot.
    private readonly struct DiagramItems(BodyReader owner, int slot) : IDiagramSink
    {
        public bool WantsStructure => false;

        public void Point(ReadOnlySpan<byte> modelId, ReadOnlySpan<byte> type)
        {
        }

        public void Connection(ReadOnlySpan<byte> type, ReadOnlySpan<byte> sourceId, ReadOnlySpan<byte> destinationId, ReadOnlySpan<byte> sourceOrder)
        {
        }

        public void BeginItem() => owner.BeginDiagramItem(slot);

        public void Append(ReadOnlySpan<byte> text) => owner.AppendVisible(text);

        public void EndItem() => owner.FinishParagraph();
    }

    // The reader of a chart part, as the shared chart reader sees it. The reader stops when the output has stopped.
    private readonly struct ChartXml(OoxmlReader part, BodyReader owner) : IChartXml
    {
        public ChartEventKind Kind => part.Kind switch
        {
            OoxmlEventKind.Start => ChartEventKind.Start,
            OoxmlEventKind.End => ChartEventKind.End,
            OoxmlEventKind.Text => ChartEventKind.Text,
            _ => ChartEventKind.Other,
        };

        public ChartNamespace Namespace => part.Namespace switch
        {
            NsClass.Chart => ChartNamespace.Chart,
            NsClass.A => ChartNamespace.DrawingMain,
            _ => ChartNamespace.Other,
        };

        public int Depth => part.Depth;

        public ReadOnlySpan<byte> LocalName => part.LocalName;

        public ReadOnlySpan<byte> RawText => part.Text;

        public bool IsCData => part.IsCData;

        public bool Read() => part.Read() && !owner.Stopped;

        public ReadOnlySpan<byte> CleanText() => owner._cleaner.Clean(part.Text, part.IsCData);

        public ReadOnlySpan<byte> CleanLiteral(ReadOnlySpan<byte> text)
        {
            owner._cleaner.Reset();
            return owner._cleaner.Clean(text, isCData: true);
        }

        public void ResetText() => owner._cleaner.Reset();

        public bool TryGetIndex(out ReadOnlySpan<byte> value)
        {
            bool found = part.TryGetAttribute(NsClass.Unbound, "idx"u8, out ReadOnlySpan<byte> raw) || part.TryGetAttribute(NsClass.Chart, "idx"u8, out raw);
            value = found ? OoxmlValues.Decoded(raw) : default;
            return found;
        }

        public bool TryGetFormatCode(out ReadOnlySpan<byte> value)
        {
            bool found = part.TryGetAttribute(NsClass.Unbound, "formatCode"u8, out ReadOnlySpan<byte> raw);
            value = found ? OoxmlValues.Decoded(raw) : default;
            return found;
        }

        public void SkipChildren() => part.SkipChildren();
    }
}

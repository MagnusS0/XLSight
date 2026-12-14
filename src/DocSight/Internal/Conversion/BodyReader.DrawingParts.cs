using System.Runtime.InteropServices;
using System.Text;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Sight.Common.Charts;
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

    // The sizes of a chart table (MD-SPC-08, MD-LIM-03): 128 rows, 32 series, 64 KiB of cell text.
    private static readonly ChartLimits s_chartLimits = new(MaxRows: 128, MaxSeries: 32, TextBytes: 64 * 1024);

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
                WriteChartCell(row >= 0 ? chart.Text(chart.Cell(column, row)) : column == 0 ? chart.TitleText(2) : chart.Text(chart.Cell(column, chart.NameRow)));
                _tables.EndCell();
            }

            _tables.EndRow();
        }

        _tables.EndTable();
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

        public bool Read() => part.Read() && !owner.Stopped;

        public ReadOnlySpan<byte> CleanText() => owner._cleaner.Clean(part.Text, part.IsCData);

        public void ResetText() => owner._cleaner.Reset();

        public bool TryGetIndex(out ReadOnlySpan<byte> value)
        {
            bool found = part.TryGetAttribute(NsClass.Unbound, "idx"u8, out ReadOnlySpan<byte> raw) || part.TryGetAttribute(NsClass.Chart, "idx"u8, out raw);
            value = found ? OoxmlValues.Decoded(raw) : default;
            return found;
        }

        public void SkipChildren() => part.SkipChildren();
    }
}

using System.Globalization;
using System.Text;
using System.Text.Unicode;
using PptSight.Internal.Package;
using PptSight.Internal.Xml;
using Sight.Common.Charts;
using Sight.Common.Office;

namespace PptSight.Internal.Slides;

// The charts of a slide (PS-CHT-01 to PS-CHT-06). A graphic frame names its chart by the relationship id of a c:chart element. The chart part is read by a second reader
// while the slide part stays open at its place, and the title and table are written at the place of the frame, after its alt text. Nothing is written
// while the part is read, so a damaged part writes no part of a chart.
internal sealed partial class SlideRenderer<TSink>
{
    private static ReadOnlySpan<byte> ExtendedChartLine => "> **[PptSight: extended chart not read]**"u8;

    // The chart and diagram parts: the reader of the part, the cleaner of its text and what is left of the budget of the parts, and the buffer of the cells of a chart. They are created at the first part.
    private OoxmlReader? _partReader;
    private TextCleaner? _partCleaner;
    private ChartBuffer? _chartBuffer;
    private long _partRemaining;
    private bool _partIncomplete;

    // The kind of the graphic data of the frame that is read (the class of its uri), and whether its chart or diagram part was read.
    private NsClass _frameData;
    private bool _framePartDone;

    /// <summary>
    /// Tests whether a chart or diagram of the slide or notes page that was read last could not be read, and starts the test again. The drawing writes nothing, and the
    /// caller gives the slide the damage notice (PS-CHT-05, PS-SMA-05).
    /// </summary>
    /// <returns><see langword="true"/> when a chart or diagram part was damaged or the budget of the parts was spent.</returns>
    public bool TakeDrawingPartIncomplete()
    {
        bool incomplete = _partIncomplete;
        _partIncomplete = false;
        return incomplete;
    }

    // The graphic data of a frame: its uri tells the kind of the content.
    private void BeginFrameData()
    {
        _frameData = NsClass.Unbound;
        _framePartDone = false;
        if (_reader.TryGetAttribute(NsClass.Unbound, "uri"u8, out ReadOnlySpan<byte> uri))
        {
            _frameData = NamespaceClassifier.FromRawValue(uri);
        }
    }

    // The end of the graphic data of an extended chart that named no chart part: the frame states that the chart is not read.
    private void EndFrameData(ref TSink sink)
    {
        if (_kind == ShapeKind.GraphicFrame && _frameData == NsClass.Cx && !_framePartDone)
        {
            _framePartDone = true;
            WriteExtendedChartLine(ref sink);
        }
    }

    private void WriteExtendedChartLine(ref TSink sink)
    {
        FlushAltText(ref sink);
        sink.Statement(ExtendedChartLine);
    }

    // c:chart in the graphic data of a chart frame. Another element of the chart namespaces carries nothing that the slide writes.
    private void OnChartElementStart(ref TSink sink)
    {
        bool isChart = _frameData == NsClass.Chart && _reader.Namespace == NsClass.Chart;
        bool isExtended = _frameData == NsClass.Cx && _reader.Namespace == NsClass.Cx;
        if (_kind == ShapeKind.GraphicFrame && (isChart || isExtended) && !_framePartDone && _reader.LocalName.SequenceEqual("chart"u8))
        {
            _framePartDone = true;
            if (_reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> id))
            {
                WriteChartPart(id, isExtended, ref sink);
            }
            else if (isExtended)
            {
                WriteExtendedChartLine(ref sink);
            }
        }

        _reader.SkipChildren();
    }

    // Writes the chart that the relationship names. A relationship that is not internal, is not of the chart kind or names no part writes nothing,
    // as a picture without a part does. A part that is damaged, or that the budget cannot take, writes nothing and marks the slide incomplete.
    // An extended chart is read as far as its data maps onto the table of a chart (PS-CHT-06), and writes its line when it does not.
    private void WriteChartPart(ReadOnlySpan<byte> rawId, bool extended, ref TSink sink)
    {
        if (!TryReservePart(rawId, extended ? RelationshipKind.ChartEx : RelationshipKind.Chart, ref sink, out int index))
        {
            if (extended)
            {
                WriteExtendedChartLine(ref sink);
            }

            return;
        }

        _chartBuffer ??= new ChartBuffer(new ChartLimits(_limits.MaxChartRows, _limits.MaxChartSeries, _limits.MaxChartTextBytes, ChartOptions.All));
        _chartBuffer.Reset();
        if (!ReadChartPart(index, _chartBuffer, extended))
        {
            _partIncomplete = true;
            if (extended)
            {
                WriteExtendedChartLine(ref sink);
            }
        }
        else if (extended && !(_chartBuffer.Series > 0 && _chartBuffer.Rows > 0))
        {
            WriteExtendedChartLine(ref sink);
        }
        else
        {
            WriteChart(_chartBuffer, ref sink);
        }
    }

    // Finds the part that a relationship id of the slide names and charges its size to the budget of the drawing parts. Returns false when there is nothing to read: the relationship
    // is missing, external or of another kind, or the part is not in the package. Returns false and marks the slide incomplete when the budget cannot take the part.
    private bool TryReservePart(ReadOnlySpan<byte> rawId, RelationshipKind kind, ref TSink sink, out int index)
    {
        index = -1;
        if (sink.Stopped
            || !Relationships.TryGet(OoxmlValues.Decoded(rawId), out Relationship relationship)
            || relationship.IsExternal
            || relationship.Kind != kind
            || PartPath.Resolve(_slidePath, Encoding.UTF8.GetString(relationship.Target)) is not { } path)
        {
            return false;
        }

        index = _package.IndexOfEntry(path);
        if (index < 0)
        {
            return false;
        }

        // The charge is the declared size, as for every part, so that the result does not depend on how far the part is read.
        long charge = Math.Max(_package.Archive.Entries[index].Length, _limits.MinimumDrawingPartCharge);
        if (charge > _partRemaining)
        {
            _partIncomplete = true;
            return false;
        }

        _partRemaining -= charge;
        return true;
    }

    // Reads the part to its end. A part that is damaged, or that ends inside an element, has cached values that can be partial: it is not a chart.
    private bool ReadChartPart(int entryIndex, ChartBuffer chart, bool extended)
    {
        try
        {
            using XmlPart part = _package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, _budget);
            OoxmlReader reader = _partReader ??= new OoxmlReader(_limits.MaxElementDepth);
            reader.Rebind(part);
            TextCleaner cleaner = _partCleaner ??= new TextCleaner();
            if (extended)
            {
                ChartExReader.Read(reader, cleaner, chart);
            }
            else
            {
                ChartReader.Read(new ChartXml(reader, cleaner), chart);
            }

            return !reader.IsTruncated && reader.UnclosedAtEndCount == 0 && !reader.HasDocumentTypeDeclaration;
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.InvalidPackage)
        {
            return false;
        }
    }

    // The title in bold, the table with a header row, and a line for what the caps left out. A chart without a title and a table writes nothing, not even its alt text
    // before the content: the alt text stays at the end of the shape.
    private void WriteChart(ChartBuffer chart, ref TSink sink)
    {
        ReadOnlySpan<byte> title = chart.TitleText(0);
        bool table = chart.Series > 0 && chart.Rows > 0;
        if (title.IsEmpty && !table && !chart.HasXyTable && chart.HiddenSeries == 0)
        {
            return;
        }

        FlushAltText(ref sink);
        WriteChartParagraph(title, RunFlags.Bold, ref sink);
        if (table)
        {
            WriteChartTable(chart, ref sink);
        }

        if (chart.HasXyTable)
        {
            WriteXyTable(chart, ref sink);
        }

        // The lines come in the order of PS-CHT-13.
        WriteCountLine(chart.SeriesPast, "more chart series not written"u8, ref sink);
        WriteCountLine(chart.RowsPast, "more chart rows not written"u8, ref sink);
        WriteCountLine(chart.XyRowsPast, "more chart scatter rows not written"u8, ref sink);
        WriteCountLine(chart.HiddenSeries, "hidden chart series not written"u8, ref sink);
        WriteCountLine(chart.LevelsPast, "more chart category levels not written"u8, ref sink);
    }

    // One paragraph of the chart: the title, or the text of a cell. An empty text writes no paragraph.
    private static void WriteChartParagraph(ReadOnlySpan<byte> text, RunFlags flags, ref TSink sink)
    {
        if (text.IsEmpty || sink.Stopped)
        {
            return;
        }

        sink.BeginParagraph(default);
        sink.Text(text, flags);
        sink.EndParagraph();
    }

    // The header row has the axis title and the names of the series. A row without any text (a gap of the category indexes) is not written.
    private static void WriteChartTable(ChartBuffer chart, ref TSink sink)
    {
        sink.BeginTable();
        sink.SetGrid(chart.Columns);
        for (int row = -1; row < chart.Rows; row++)
        {
            if (row >= 0 && !chart.RowHasText(row))
            {
                continue;
            }

            sink.BeginRow(isHeader: row < 0);
            for (int column = 0; column < chart.Columns; column++)
            {
                if (!sink.BeginCell(continuesRight: false, continuesDown: false))
                {
                    WriteChartParagraph(row >= 0 ? chart.CellText(row, column) : chart.HeaderText(column), RunFlags.None, ref sink);
                }

                sink.EndCell();
            }

            sink.EndRow();
        }

        sink.EndTable();
    }

    // The points of the scatter and bubble series: one row for each point, with the name of its series. A row without any text is not written (PS-CHT-07).
    private static void WriteXyTable(ChartBuffer chart, ref TSink sink)
    {
        sink.BeginTable();
        sink.SetGrid(chart.XyColumnCount);
        for (int row = -1; row < chart.XyRows; row++)
        {
            if (row >= 0 && !chart.XyRowHasText(row))
            {
                continue;
            }

            sink.BeginRow(isHeader: row < 0);
            for (int column = 0; column < chart.XyColumnCount; column++)
            {
                if (!sink.BeginCell(continuesRight: false, continuesDown: false))
                {
                    WriteChartParagraph(row >= 0 ? chart.XyCellText(row, column) : XyHeader(column), RunFlags.None, ref sink);
                }

                sink.EndCell();
            }

            sink.EndRow();
        }

        sink.EndTable();
    }

    private static ReadOnlySpan<byte> XyHeader(int column) => column switch
    {
        0 => "Series"u8,
        1 => "x"u8,
        2 => "y"u8,
        _ => "size"u8,
    };

    // "> **[PptSight: 16 more chart series not written]**" (PS-CHT-01), and the same for rows (PS-CHT-02) and the other lines (PS-CHT-13).
    private static void WriteCountLine(int count, ReadOnlySpan<byte> what, ref TSink sink)
    {
        if (count <= 0)
        {
            return;
        }

        Span<byte> line = stackalloc byte[96];
        if (Utf8.TryWrite(line, CultureInfo.InvariantCulture, $"> **[PptSight: {count} {what}]**", out int length))
        {
            sink.Statement(line[..length]);
        }
    }

    // The reader of a chart part, as the shared chart reader sees it.
    private readonly struct ChartXml(OoxmlReader part, TextCleaner cleaner) : IChartXml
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
            NsClass.C15 => ChartNamespace.ChartExtension,
            _ => ChartNamespace.Other,
        };

        public int Depth => part.Depth;

        public ReadOnlySpan<byte> LocalName => part.LocalName;

        public ReadOnlySpan<byte> RawText => part.Text;

        public bool IsCData => part.IsCData;

        public bool Read() => part.Read();

        public ReadOnlySpan<byte> CleanText() => cleaner.Clean(part.Text, part.IsCData);

        public ReadOnlySpan<byte> CleanLiteral(ReadOnlySpan<byte> text)
        {
            cleaner.Reset();
            return cleaner.Clean(text, isCData: true);
        }

        public void ResetText() => cleaner.Reset();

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

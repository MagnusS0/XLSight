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

    // The chart parts: the reader of the part, the cleaner of its text, the buffer of its cells and what is left of the chart budget. They are created at the first chart.
    private OoxmlReader? _chartReader;
    private TextCleaner? _chartCleaner;
    private ChartBuffer? _chartBuffer;
    private long _chartRemaining;
    private bool _chartIncomplete;

    // The kind of the graphic data of the frame that is read (the class of its uri), and whether its chart was written.
    private NsClass _frameData;
    private bool _chartDone;

    /// <summary>
    /// Tests whether a chart of the slide or notes page that was read last could not be read, and starts the test again. The chart writes nothing, and the
    /// caller gives the slide the damage notice (PS-CHT-05).
    /// </summary>
    /// <returns><see langword="true"/> when a chart part was damaged or the chart budget was spent.</returns>
    public bool TakeChartIncomplete()
    {
        bool incomplete = _chartIncomplete;
        _chartIncomplete = false;
        return incomplete;
    }

    // The graphic data of a frame: its uri tells the kind of the content. An extended chart is not read, and the frame states that.
    private void BeginFrameData(ref TSink sink)
    {
        _frameData = NsClass.Unbound;
        _chartDone = false;
        if (_reader.TryGetAttribute(NsClass.Unbound, "uri"u8, out ReadOnlySpan<byte> uri))
        {
            _frameData = NamespaceClassifier.FromRawValue(uri);
        }

        if (_frameData == NsClass.Cx)
        {
            FlushAltText(ref sink);
            sink.Statement(ExtendedChartLine);
        }
    }

    // c:chart in the graphic data of a chart frame. Another element of the chart namespaces carries nothing that the slide writes.
    private void OnChartElementStart(ref TSink sink)
    {
        if (_kind == ShapeKind.GraphicFrame && _frameData == NsClass.Chart && !_chartDone && _reader.Namespace == NsClass.Chart && _reader.LocalName.SequenceEqual("chart"u8))
        {
            _chartDone = true;
            if (_reader.TryGetAttribute(NsClass.R, "id"u8, out ReadOnlySpan<byte> id))
            {
                WriteChartPart(id, ref sink);
            }
        }

        _reader.SkipChildren();
    }

    // Opens the part that the relationship names and writes the chart. A relationship that is not internal, is not of the chart kind or names no part writes nothing,
    // as a picture without a part does. A part that is damaged, or that the budget cannot take, writes nothing and marks the slide incomplete.
    private void WriteChartPart(ReadOnlySpan<byte> rawId, ref TSink sink)
    {
        RelationshipTable relationships = _relationships ??= _layouts.Relationships.Get(_slidePath);
        if (sink.Stopped
            || !relationships.TryGet(OoxmlValues.Decoded(rawId), out Relationship relationship)
            || relationship.IsExternal
            || relationship.Kind != RelationshipKind.Chart
            || PartPath.Resolve(_slidePath, Encoding.UTF8.GetString(relationship.Target)) is not { } path)
        {
            return;
        }

        int index = _package.IndexOfEntry(path);
        if (index < 0)
        {
            return;
        }

        // The charge is the declared size, as for every part, so that the result does not depend on how far the part is read.
        long charge = Math.Max(_package.Archive.Entries[index].Length, _limits.MinimumChartCharge);
        if (_chartBuffer is null)
        {
            _chartRemaining = _limits.MaxChartInflateBytes;
            _chartBuffer = new ChartBuffer(new ChartLimits(_limits.MaxChartRows, _limits.MaxChartSeries, _limits.MaxChartTextBytes));
        }

        if (charge > _chartRemaining)
        {
            _chartIncomplete = true;
            return;
        }

        _chartRemaining -= charge;
        _chartBuffer.Reset();
        if (ReadChartPart(index, _chartBuffer))
        {
            WriteChart(_chartBuffer, ref sink);
        }
        else
        {
            _chartIncomplete = true;
        }
    }

    // Reads the part to its end. A part that is damaged, or that ends inside an element, has cached values that can be partial: it is not a chart.
    private bool ReadChartPart(int entryIndex, ChartBuffer chart)
    {
        try
        {
            using XmlPart part = _package.OpenEntry(entryIndex, _limits.MaxSlidePartBytes, _budget);
            OoxmlReader reader = _chartReader ??= new OoxmlReader(_limits.MaxElementDepth);
            reader.Rebind(part);
            ChartReader.Read(new ChartXml(reader, _chartCleaner ??= new TextCleaner()), chart);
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
        if (title.IsEmpty && !table)
        {
            return;
        }

        FlushAltText(ref sink);
        WriteChartParagraph(title, RunFlags.Bold, ref sink);
        if (table)
        {
            WriteChartTable(chart, ref sink);
        }

        WriteCountLine(chart.SeriesPast, "series"u8, ref sink);
        WriteCountLine(chart.RowsPast, "rows"u8, ref sink);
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
        sink.SetGrid(chart.Series + 1);
        for (int row = -1; row < chart.Rows; row++)
        {
            if (row >= 0 && !chart.RowHasText(row))
            {
                continue;
            }

            sink.BeginRow(isHeader: row < 0);
            for (int column = 0; column <= chart.Series; column++)
            {
                if (!sink.BeginCell(continuesRight: false, continuesDown: false))
                {
                    WriteChartParagraph(row >= 0 ? chart.Text(chart.Cell(column, row)) : column == 0 ? chart.TitleText(2) : chart.Text(chart.Cell(column, chart.NameRow)), RunFlags.None, ref sink);
                }

                sink.EndCell();
            }

            sink.EndRow();
        }

        sink.EndTable();
    }

    // "> **[PptSight: 16 more chart series not written]**" (PS-CHT-01), and the same for rows (PS-CHT-02).
    private static void WriteCountLine(int count, ReadOnlySpan<byte> what, ref TSink sink)
    {
        if (count <= 0)
        {
            return;
        }

        Span<byte> line = stackalloc byte[96];
        if (Utf8.TryWrite(line, CultureInfo.InvariantCulture, $"> **[PptSight: {count} more chart {what} not written]**", out int length))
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
            _ => ChartNamespace.Other,
        };

        public int Depth => part.Depth;

        public ReadOnlySpan<byte> LocalName => part.LocalName;

        public ReadOnlySpan<byte> RawText => part.Text;

        public bool Read() => part.Read();

        public ReadOnlySpan<byte> CleanText() => cleaner.Clean(part.Text, part.IsCData);

        public void ResetText() => cleaner.Reset();

        public bool TryGetIndex(out ReadOnlySpan<byte> value)
        {
            bool found = part.TryGetAttribute(NsClass.Unbound, "idx"u8, out ReadOnlySpan<byte> raw) || part.TryGetAttribute(NsClass.Chart, "idx"u8, out raw);
            value = found ? OoxmlValues.Decoded(raw) : default;
            return found;
        }

        public void SkipChildren() => part.SkipChildren();
    }
}

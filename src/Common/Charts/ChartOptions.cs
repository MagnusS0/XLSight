namespace Sight.Common.Charts;

/// <summary>
/// The parts of a chart that <see cref="ChartReader"/> reads beyond the plain category table. A product turns on what its contract writes.
/// With none of them the reader keeps the first rules that it had, so a product that does not ask is not changed.
/// </summary>
[Flags]
internal enum ChartOptions : byte
{
    /// <summary>The category table only.</summary>
    None = 0,

    /// <summary>The series of a scatter or bubble chart (<c>c:xVal</c>, <c>c:yVal</c>, <c>c:bubbleSize</c>) fill a table of their own: one row for each point.</summary>
    XyTable = 1,

    /// <summary>The levels of a category axis that has several (<c>c:lvl</c> in <c>c:multiLvlStrCache</c>) each give a column.</summary>
    MultiLevel = 2,

    /// <summary>A number is written by its <c>c:formatCode</c> when <see cref="ChartNumberFormat"/> knows the code.</summary>
    NumberFormats = 4,

    /// <summary>A chart whose series have values but no categories has a row for each value index.</summary>
    IndexedRows = 8,

    /// <summary>Only <c>c:chart/c:title</c> is the title of the chart. An axis title is never promoted to it.</summary>
    ChartTitleOnly = 16,

    /// <summary>The series of a filtered list (<c>c15:filteredBarSeries</c> and the like), which PowerPoint hides, are counted. Their values are never read.</summary>
    HiddenSeries = 32,

    /// <summary>Every option.</summary>
    All = XyTable | MultiLevel | NumberFormats | IndexedRows | ChartTitleOnly | HiddenSeries,
}

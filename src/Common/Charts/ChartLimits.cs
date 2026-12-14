using System.Runtime.InteropServices;

namespace Sight.Common.Charts;

/// <summary>The sizes that bound the memory of a <see cref="ChartBuffer"/>, and what the reader reads beyond the category table.</summary>
/// <param name="MaxRows">The most rows of the table: the highest category index plus one. Later rows are not kept.</param>
/// <param name="MaxSeries">The most series that become columns. Later series are not kept.</param>
/// <param name="TextBytes">
/// The bytes for the text of all cells together. A cell that would pass it is cut, and later cells are empty. Each cell is also cut at
/// <see cref="ChartBuffer.MaxCellBytes"/>.
/// </param>
/// <param name="Options">What the reader reads beyond the category table. The default is nothing.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ChartLimits(int MaxRows, int MaxSeries, int TextBytes, ChartOptions Options = ChartOptions.None);

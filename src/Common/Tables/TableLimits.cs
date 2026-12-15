using System.Runtime.InteropServices;

namespace Sight.Common.Tables;

/// <summary>The sizes that bound the memory of a <see cref="TableWriter"/>.</summary>
/// <param name="BufferRows">The most rows that the table buffer holds before the writer writes a table row by row (MD-LIM-03).</param>
/// <param name="BufferBytes">
/// The most bytes that the table buffer holds before the writer writes a table row by row (MD-LIM-03). The count includes the
/// text of the cells and a fixed charge for each buffered cell and row.
/// </param>
/// <param name="ParagraphBufferBytes">The most bytes of code that a cell holds before it writes the code in pieces (MD-LIM-02).</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct TableLimits(int BufferRows, int BufferBytes, int ParagraphBufferBytes);

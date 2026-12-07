using System.Runtime.InteropServices;
using DocSight.Internal.Diagnostics;

namespace DocSight.Internal.Markdown;

/// <summary>The start of an output block, reported to the gate with the unit that holds its first byte.</summary>
/// <param name="Ordinal">The 0-based block ordinal.</param>
/// <param name="Kind">The kind of the block.</param>
/// <param name="Offset">The offset in the output of the first byte of the block, after the blank line that precedes it.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct BlockStart(int Ordinal, BlockKind Kind, long Offset);

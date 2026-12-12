using System.Runtime.InteropServices;

namespace DocSight.Internal.Tables;

/// <summary>The grid position of a cell and the merges that apply to it.</summary>
/// <param name="Column">The first grid column of the cell.</param>
/// <param name="Continues">The cell continues the horizontal merge of the cell before it, and its text joins that cell.</param>
/// <param name="Covered">A vertical merge covers the cell. The cell renders empty.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct CellEntry(int Column, bool Continues, bool Covered);

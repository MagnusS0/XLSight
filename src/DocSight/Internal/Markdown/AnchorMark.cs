using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>
/// A bookmark anchor of a paragraph (MD-LNK-04). An anchor is a mark between items, not an item,
/// so it never splits a styled run and never changes an escaping decision.
/// </summary>
/// <param name="ItemIndex">The anchor sits before the item with this index.</param>
/// <param name="Offset">The offset in the paragraph text where the anchor sits.</param>
/// <param name="AuxStart">The offset of the bookmark name in the auxiliary area of the buffer.</param>
/// <param name="AuxLength">The length of the name in bytes.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct AnchorMark(int ItemIndex, int Offset, int AuxStart, int AuxLength);

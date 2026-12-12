using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>
/// An anchor or a marker of a paragraph: a bookmark anchor (MD-LNK-04), a page marker (MD-DOC-10) or a placeholder marker (MD-SPC-02).
/// It is a mark between items, not an item, so it never splits a styled run and never changes an escaping decision.
/// </summary>
/// <param name="ItemIndex">The mark sits before the item with this index.</param>
/// <param name="Offset">The offset in the paragraph text where the mark sits.</param>
/// <param name="AuxStart">The offset of the bookmark name in the auxiliary area of the buffer. A mark that is not a bookmark has no name.</param>
/// <param name="AuxLength">The length of the name in bytes, or 0.</param>
/// <param name="Kind">What the mark writes.</param>
/// <param name="Value">The page number of a page marker, or 0.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct AnchorMark(int ItemIndex, int Offset, int AuxStart, int AuxLength, AnchorKind Kind = AnchorKind.Bookmark, int Value = 0);

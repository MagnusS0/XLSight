using System.Runtime.InteropServices;
using DocSight.Internal.Numbering;

namespace DocSight.Internal.Markdown;

/// <summary>What the writer needs to know about the paragraph it renders.</summary>
/// <param name="HeadingLevel">The heading level 1 to 9, or 0 for a paragraph. Levels above 6 render as 6 (MD-BLK-02).</param>
/// <param name="ListItem">The marker when the paragraph is a list item, otherwise <see langword="null"/>. A heading never carries one (MD-BLK-04).</param>
/// <param name="Block">The block style of a paragraph that is neither a heading nor a list item. A table cell flattens it.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ParagraphInfo(int HeadingLevel, ListItemMarker? ListItem = null, BlockStyle Block = BlockStyle.None)
{
    /// <summary>Gets a value indicating whether the paragraph is a list item (MD-LST-01). In a table cell it starts with its marker (MD-TBL-05).</summary>
    public bool IsListItem => ListItem is not null;
}

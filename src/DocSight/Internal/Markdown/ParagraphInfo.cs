using System.Runtime.InteropServices;
using DocSight.Internal.Numbering;

namespace DocSight.Internal.Markdown;

/// <summary>What the writer needs to know about the paragraph it renders.</summary>
/// <param name="HeadingLevel">The heading level 1 to 9, or 0 for a paragraph. Levels above 6 render as 6 (MD-BLK-02).</param>
/// <param name="ListItem">The marker when the paragraph is a list item, otherwise <see langword="null"/>. A heading never carries one (MD-BLK-04).</param>
/// <param name="NotAnydocItem">Recorder only: the paragraph is a list item here and a paragraph in anydoc, because only the default paragraph style numbers it (MD-BLK-13).</param>
/// <param name="Block">The block style of a paragraph that is neither a heading nor a list item. A table cell flattens it.</param>
/// <param name="NotAnydocBlock">Recorder only: the paragraph has its block style from the default paragraph style, and in anydoc it is a plain paragraph (MD-BLK-13).</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ParagraphInfo(int HeadingLevel, ListItemMarker? ListItem = null, bool NotAnydocItem = false, BlockStyle Block = BlockStyle.None, bool NotAnydocBlock = false)
{
    /// <summary>Gets a value indicating whether the paragraph is a list item (MD-LST-01). In a table cell it starts with its marker (MD-TBL-05).</summary>
    public bool IsListItem => ListItem is not null;
}

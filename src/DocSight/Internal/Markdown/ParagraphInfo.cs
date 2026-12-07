using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>What the writer needs to know about the paragraph it renders.</summary>
/// <param name="HeadingLevel">The heading level 1 to 9, or 0 for a paragraph. Levels above 6 render as 6 (MD-BLK-02).</param>
/// <param name="IsListItem">Whether the paragraph is a list item. In a table cell it starts with a bullet (MD-TBL-05).</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ParagraphInfo(int HeadingLevel, bool IsListItem = false);

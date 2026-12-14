using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>The list properties of the paragraph that starts, after the cascade and the numbering.</summary>
/// <param name="Style">The bullet. <see cref="ListLevel.IsListItem"/> tells whether the paragraph is a list item.</param>
/// <param name="Level">The level, 0 to 8.</param>
/// <param name="ListId">The identity of the list: one value for each text body, so the items of a text body are one list.</param>
/// <param name="Number">The number of an automatic number.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ParagraphList(ListLevel Style, int Level, int ListId, int Number);

using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>The list properties of the paragraph that starts, after the cascade and the numbering. <c>ListId</c> is one value for each text body, so the items of a text body are one list.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ParagraphList(ListLevel Style, int Level, int ListId, int Number);

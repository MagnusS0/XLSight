using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>What <see cref="HeadingScanner.Scan"/> learned about a slide.</summary>
/// <param name="IsHidden">Whether the slide is hidden (<c>p:sld show="0"</c>).</param>
/// <param name="HasTitle">Whether a title placeholder with visible text exists. The text is in <see cref="HeadingScanner.Title"/>.</param>
/// <param name="TitleOrdinal">The <see cref="ShapeHeader.Ordinal"/> of the title shape, or -1 when there is none.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct HeadingScan(bool IsHidden, bool HasTitle, int TitleOrdinal);

using System.Runtime.InteropServices;

namespace Sight.Common.Diagrams;

/// <summary>The sizes that bound what <see cref="DiagramReader"/> hands to its sink.</summary>
/// <param name="MaxItems">The most points with text that the reader hands over. At the first point past it, the reader stops.</param>
/// <param name="MaxItemBytes">The most bytes of text of one point. The reader cuts the text at a code point and drops the rest.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct DiagramLimits(int MaxItems, int MaxItemBytes);

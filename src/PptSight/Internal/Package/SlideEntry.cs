using System.Runtime.InteropServices;

namespace PptSight.Internal.Package;

/// <summary>One slide of the slide list: where its part is, which id it has, and which section holds it.</summary>
/// <param name="EntryIndex">The position of the slide part in the zip directory, or -1 when the relationship is dangling.</param>
/// <param name="SlideId">The <c>id</c> of the slide in the slide list.</param>
/// <param name="Section">The position of the section that lists the slide, or -1 when no section does.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct SlideEntry(int EntryIndex, uint SlideId, int Section);

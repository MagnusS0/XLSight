using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>Where a run of text sits relative to the text around it.</summary>
/// <param name="AtLineStart">The run starts an output line, where block syntax such as list markers could form.</param>
/// <param name="Styled">Emphasis markers wrap the run, so every delimiter character in it needs an escape.</param>
/// <param name="TrailingActive">The next item is markup (a styled run), so a delimiter at the end of this run can still pair.</param>
/// <param name="TrailingNonSpace">The rest of the line starts with a non-space character that is not markup, such as a hard-break backslash.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct EscapeOptions(bool AtLineStart, bool Styled, bool TrailingActive, bool TrailingNonSpace);

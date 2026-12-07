using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>Where a run of text sits relative to the text around it.</summary>
/// <param name="AtLineStart">The run starts an output line, where block syntax such as list markers could form.</param>
/// <param name="Styled">Emphasis markers wrap the run, so every delimiter character in it needs an escape.</param>
/// <param name="TrailingActive">The next item is markup (a styled run or a link), so a delimiter at the end of this run can still pair.</param>
/// <param name="TrailingNonSpace">The rest of the line starts with a non-space character that is not markup, such as a hard-break backslash or the bracket that ends link text.</param>
/// <param name="InLabel">The run is link text, where an unmatched <c>]</c> would end the text early (MD-ESC-05).</param>
/// <param name="TextContinues">The run ends a piece of a long paragraph, and the next piece continues the text without a separator. A final <c>&lt;</c> or <c>&amp;</c> could then start a tag or an entity together with the next piece, so both are escaped.</param>
/// <param name="AfterReference">A note reference <c>[^n]</c> ends directly before the first character of the run. A <c>(</c> there would turn the reference into a link (MD-ESC-07).</param>
/// <param name="AfterLeadingReference">The reference is also the first thing on its output line, so a <c>:</c> after it would turn the line into a definition (MD-ESC-07).</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct EscapeOptions(bool AtLineStart, bool Styled, bool TrailingActive, bool TrailingNonSpace, bool InLabel = false, bool TextContinues = false, bool AfterReference = false, bool AfterLeadingReference = false);

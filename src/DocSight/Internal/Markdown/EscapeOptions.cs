using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>Where a run of text sits relative to the text around it.</summary>
/// <param name="AtLineStart">The run starts an output line, where block syntax such as list markers could form.</param>
/// <param name="Styled">Emphasis markers wrap the run, so every delimiter character in it needs an escape.</param>
/// <param name="TrailingActive">The next item is markup (a styled run or a link), so a delimiter at the end of this run can still pair. Every delimiter of the run is then treated as paired.</param>
/// <param name="TrailingNonSpace">The rest of the line starts with a non-space character that is not markup: a hard-break backslash, a <c>&lt;br&gt;</c>, a check box, an anchor, or the bracket that ends link text.</param>
/// <param name="InLabel">The run is link text, where an unmatched <c>]</c> would end the text early (MD-ESC-05).</param>
/// <param name="TextContinues">The run ends a piece of a long paragraph, and the next piece continues the text without a separator. A final <c>&lt;</c> or <c>&amp;</c> could then start a tag or an entity together with the next piece, so both are escaped.</param>
/// <param name="AfterReference">A note reference <c>[^n]</c> ends directly before the first character of the run. A <c>(</c> there would turn the reference into a link (MD-ESC-07).</param>
/// <param name="AfterLeadingReference">The reference is also the first thing on its output line, so a <c>:</c> after it would turn the line into a definition (MD-ESC-07).</param>
/// <param name="Ahead">The partners that the later runs of the paragraph supply (MD-ESC-03). A piece of a long paragraph that is not the last has <see cref="Delims.Partners"/>.</param>
/// <param name="AfterMarker">The byte of the emphasis marker (<c>*</c> or <c>~</c>) or of the equation (<c>$</c>) that the renderer wrote directly before the run, or 0. A literal of that character would join it into one delimiter run (MD-ESC-03).</param>
/// <param name="EndsLine">Nothing but the end of the output line follows the run: the paragraph ends, or a hard break comes next.</param>
/// <param name="AfterBreak">The run starts the line after a hard break, so the line could be the delimiter row of a table (MD-ESC-04).</param>
/// <param name="TrailingSpace">The next item is a styled run whose text starts with white space. The white space is written before the markers, so the character that follows this run is white space, not a marker.</param>
/// <param name="AfterNumber">The digits of a number are all that the output line holds before the run, so a <c>.</c> or <c>)</c> that starts the run would make a list marker (MD-ESC-04).</param>
/// <param name="Before">The byte that precedes the run on its line when the renderer knows it, or 0. The text of a table cell follows a space or the <c>&gt;</c> of a <c>&lt;br&gt;</c>.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct EscapeOptions(
    bool AtLineStart,
    bool Styled,
    bool TrailingActive,
    bool TrailingNonSpace,
    bool InLabel = false,
    bool TextContinues = false,
    bool AfterReference = false,
    bool AfterLeadingReference = false,
    Delims Ahead = Delims.None,
    byte AfterMarker = 0,
    bool EndsLine = false,
    bool AfterBreak = false,
    byte Before = 0,
    bool TrailingSpace = false,
    bool AfterNumber = false);

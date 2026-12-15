using System.Buffers.Text;
using Sight.Common.Markdown;

namespace PptSight.Internal.Slides;

/// <summary>
/// Writes the heading unit of a slide (PS-SLD-01, PS-SLD-02): the heading line, and the flags comment when the slide has a flag.
/// </summary>
internal static class SlideHeadingWriter
{
    /// <summary>Builds the unit.</summary>
    /// <param name="unit">The buffer to fill. The method clears it.</param>
    /// <param name="separate">Whether output precedes the unit, so that a blank line starts it.</param>
    /// <param name="number">The slide number, from 1.</param>
    /// <param name="title">The title as plain text, or empty for a slide without one. The method escapes it.</param>
    /// <param name="hidden">Whether the slide is hidden.</param>
    /// <param name="section">The cleaned section name, or empty.</param>
    public static void Build(UnitBuffer unit, bool separate, int number, ReadOnlySpan<byte> title, bool hidden, ReadOnlySpan<byte> section)
    {
        unit.Clear();
        if (separate)
        {
            unit.WriteByte((byte)'\n');
        }

        unit.Write("# Slide "u8);
        WriteNumber(unit, number);
        if (!title.IsEmpty)
        {
            unit.Write(": "u8);
            var anchors = new AnchorCursor(default, default);
            var options = new EscapeOptions(AtLineStart: false, Styled: false, TrailingActive: false, TrailingNonSpace: false, EndsLine: true);
            MarkdownEscaper.Escape(title, InlineContext.Heading, options, unit, ref anchors, baseOffset: 0);
        }

        unit.WriteByte((byte)'\n');
        if (!hidden && section.IsEmpty)
        {
            return;
        }

        unit.Write("\n<!-- slide "u8);
        WriteNumber(unit, number);
        if (hidden)
        {
            unit.Write(" hidden"u8);
        }

        if (!section.IsEmpty)
        {
            unit.Write(" section=\""u8);
            unit.Write(section);
            unit.WriteByte((byte)'"');
        }

        unit.Write(" -->\n"u8);
    }

    internal static void WriteNumber(UnitBuffer unit, int number)
    {
        Span<byte> digits = stackalloc byte[11];
        Utf8Formatter.TryFormat(number, digits, out int written);
        unit.Write(digits[..written]);
    }
}

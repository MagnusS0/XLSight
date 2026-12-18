using System.Text;

namespace PptSight.Internal.Slides;

/// <summary>Cleans text for the flags comment (<c>&lt;!-- slide 5 hidden section="Results" --&gt;</c>).</summary>
internal static class FlagText
{
    /// <summary>
    /// Makes a section name safe for the flags comment. Tabs, quotes and angle brackets become a space, other control characters are removed, a hyphen
    /// that follows a hyphen becomes a space (a comment must not contain two hyphens in a row), the ends are trimmed, and the name is cut
    /// at a code point after <paramref name="maxBytes"/> bytes.
    /// </summary>
    /// <param name="raw">The raw attribute value, with entity references not decoded.</param>
    /// <param name="cleaner">The text cleaner.</param>
    /// <param name="maxBytes">The most bytes of the result.</param>
    /// <returns>The cleaned name as UTF-8. It is empty when nothing is left.</returns>
    public static byte[] SanitizeSectionName(ReadOnlySpan<byte> raw, TextCleaner cleaner, int maxBytes)
    {
        cleaner.Reset();
        ReadOnlySpan<byte> cleaned = cleaner.Clean(raw, isCData: false);
        byte[] buffer = new byte[Math.Min(cleaned.Length, maxBytes)];
        int length = 0;
        int position = 0;
        byte previous = 0;
        while (position < cleaned.Length)
        {
            Rune.DecodeFromUtf8(cleaned[position..], out Rune rune, out int consumed);
            position += consumed;
            if (rune.Value is '\t' or '"' or '<' or '>' || (rune.Value == '-' && previous == '-'))
            {
                rune = new Rune(' ');
            }

            if (length + rune.Utf8SequenceLength > buffer.Length)
            {
                break;
            }

            length += rune.EncodeToUtf8(buffer.AsSpan(length));
            previous = rune.IsAscii ? (byte)rune.Value : (byte)0;
        }

        return buffer.AsSpan(0, length).Trim((byte)' ').ToArray();
    }
}

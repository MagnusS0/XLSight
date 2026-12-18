namespace Sight.Common.Text;

/// <summary>Cuts for UTF-8 text.</summary>
internal static class Utf8CodePoints
{
    /// <summary>Finds where to cut text so that it holds at most <paramref name="limit"/> bytes and no code point is split.</summary>
    /// <param name="text">Valid UTF-8 text.</param>
    /// <param name="limit">The most bytes to keep.</param>
    /// <returns>The length to keep: the whole text when it fits, else the largest code point boundary at or below <paramref name="limit"/>.</returns>
    public static int Boundary(ReadOnlySpan<byte> text, int limit)
    {
        if (text.Length <= limit)
        {
            return text.Length;
        }

        int cut = limit;
        while (cut > 0 && (text[cut] & 0xC0) == 0x80)
        {
            cut--;
        }

        return cut;
    }
}

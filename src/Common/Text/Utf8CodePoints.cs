namespace Sight.Common.Text;

internal static class Utf8CodePoints
{
    /// <summary>Finds where to cut valid UTF-8 text so that it holds at most <paramref name="limit"/> bytes and no code point is split.</summary>
    /// <returns>The whole length when the text fits, else the largest code point boundary at or below <paramref name="limit"/>.</returns>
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

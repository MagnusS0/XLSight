using System.Text;

namespace Sight.Common.Text;

/// <summary>Unicode white space tests and trimming on UTF-8 bytes. A byte that is not valid UTF-8 counts as text.</summary>
internal static class Utf8WhiteSpace
{
    public static int IndexOfNonWhiteSpace(ReadOnlySpan<byte> text)
    {
        int position = 0;
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            position += consumed;
        }

        return position;
    }

    public static bool IsAllWhiteSpace(ReadOnlySpan<byte> text) => IndexOfNonWhiteSpace(text) == text.Length;

    public static bool HasNonWhiteSpace(ReadOnlySpan<byte> text) => !IsAllWhiteSpace(text);

    public static ReadOnlySpan<byte> TrimStartWhiteSpace(ReadOnlySpan<byte> text) => text[IndexOfNonWhiteSpace(text)..];

    public static ReadOnlySpan<byte> TrimWhiteSpace(ReadOnlySpan<byte> text)
    {
        ReadOnlySpan<byte> rest = text[IndexOfNonWhiteSpace(text)..];
        return rest[..LastIndexOfNonWhiteSpaceEnd(rest)];
    }

    /// <summary>Gets the offset where the trailing white space starts.</summary>
    public static int LastIndexOfNonWhiteSpaceEnd(ReadOnlySpan<byte> text)
    {
        int end = text.Length;
        while (end > 0)
        {
            Rune.DecodeLastFromUtf8(text[..end], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            end -= consumed;
        }

        return end;
    }
}

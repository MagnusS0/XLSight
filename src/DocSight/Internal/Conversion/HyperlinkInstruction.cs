using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace DocSight.Internal.Conversion;

/// <summary>Reads the instruction of a <c>HYPERLINK</c> field (MD-LNK-07).</summary>
/// <remarks>
/// This is a port of <c>tokenize</c> and <c>hyperlink_target</c> in <c>src/shared/fields.rs</c> of anydoc
/// (https://github.com/firecrawl/anydoc, MIT) over UTF-8. The keyword is case-insensitive. The first
/// word that is not the argument of a switch is the URL. <c>\l</c>, <c>\o</c> and <c>\t</c> take one
/// argument, and a switch that another switch follows has none. <c>\l "name"</c> adds a fragment.
/// </remarks>
internal static class HyperlinkInstruction
{
    /// <summary>Reads an instruction.</summary>
    /// <param name="instruction">The cleaned instruction text.</param>
    /// <param name="destination">Receives the destination: a URL with its fragment, or a bookmark name for an internal link.</param>
    /// <param name="length">The number of bytes written to <paramref name="destination"/>.</param>
    /// <param name="isInternal">Whether the destination is a bookmark name.</param>
    /// <returns><see langword="false"/> when the instruction is not a hyperlink, has no destination, or the destination does not fit.</returns>
    public static bool TryParse(ReadOnlySpan<byte> instruction, Span<byte> destination, out int length, out bool isInternal)
    {
        length = 0;
        isInternal = false;
        int size = instruction.Length + 1;
        byte[] scratch = ArrayPool<byte>.Shared.Rent(size * 3);
        try
        {
            Span<byte> url = scratch.AsSpan(0, size);
            Span<byte> fragment = scratch.AsSpan(size, size);
            Span<byte> word = scratch.AsSpan(size * 2, size);
            return ReadParts(instruction, word, url, fragment, out int urlLength, out int fragmentLength)
                && Assemble(url, urlLength, fragment, fragmentLength, destination, out length, out isInternal);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    // Finds the URL and the fragment. A length of -1 means that the instruction has none.
    private static bool ReadParts(ReadOnlySpan<byte> instruction, Span<byte> word, Span<byte> url, Span<byte> fragment, out int urlLength, out int fragmentLength)
    {
        urlLength = -1;
        fragmentLength = -1;
        int position = 0;
        if (!TryNext(instruction, ref position, word, out Token first)
            || first.Kind != TokenKind.Word
            || !Ascii.EqualsIgnoreCase(word[..first.Length], "HYPERLINK"u8))
        {
            return false;
        }

        while (TryNext(instruction, ref position, word, out Token token))
        {
            if (token.Kind == TokenKind.Word)
            {
                ReadOnlySpan<byte> trimmed = Trim(word[..token.Length]);
                if (urlLength < 0 && !trimmed.IsEmpty)
                {
                    trimmed.CopyTo(url);
                    urlLength = trimmed.Length;
                }

                continue;
            }

            if (token.Switch is not ((byte)'l' or (byte)'o' or (byte)'t'))
            {
                continue;
            }

            // The argument is the next token only when it is a word.
            int saved = position;
            if (!TryNext(instruction, ref position, word, out Token argument) || argument.Kind != TokenKind.Word)
            {
                position = saved;
                continue;
            }

            ReadOnlySpan<byte> trimmedArgument = Trim(word[..argument.Length]);
            if (token.Switch == (byte)'l' && !trimmedArgument.IsEmpty)
            {
                trimmedArgument.CopyTo(fragment);
                fragmentLength = trimmedArgument.Length;
            }
        }

        return urlLength >= 0 || fragmentLength >= 0;
    }

    // A URL with a fragment is one destination. A destination that starts with # is an internal link.
    private static bool Assemble(ReadOnlySpan<byte> url, int urlLength, ReadOnlySpan<byte> fragment, int fragmentLength, Span<byte> destination, out int length, out bool isInternal)
    {
        length = 0;
        isInternal = false;
        bool hasUrl = urlLength >= 0;
        bool hasFragment = fragmentLength >= 0;
        int total = Math.Max(urlLength, 0) + (hasUrl && hasFragment ? 1 : 0) + Math.Max(fragmentLength, 0);
        if (total > destination.Length)
        {
            return false;
        }

        int written = 0;
        if (hasUrl)
        {
            url[..urlLength].CopyTo(destination);
            written = urlLength;
        }

        if (hasUrl && hasFragment)
        {
            destination[written++] = (byte)'#';
        }

        if (hasFragment)
        {
            fragment[..fragmentLength].CopyTo(destination[written..]);
            written += fragmentLength;
        }

        if (hasUrl && destination[0] != (byte)'#')
        {
            length = written;
            return true;
        }

        int skip = hasUrl ? 1 : 0;
        if (written == skip)
        {
            return false;
        }

        destination[skip..written].CopyTo(destination);
        length = written - skip;
        isInternal = true;
        return true;
    }

    private static bool TryNext(ReadOnlySpan<byte> text, ref int position, Span<byte> word, out Token token)
    {
        token = default;
        SkipWhiteSpace(text, ref position);
        if (position >= text.Length)
        {
            return false;
        }

        switch (text[position])
        {
            case (byte)'"':
                position++;
                token = new Token(TokenKind.Word, ReadQuoted(text, ref position, word), 0);
                return true;
            case (byte)'\\':
                position++;
                if (position >= text.Length)
                {
                    // A lone backslash at the end gives no token, as in anydoc.
                    return false;
                }

                Rune.DecodeFromUtf8(text[position..], out Rune switchRune, out int width);
                position += width;
                token = new Token(TokenKind.Switch, 0, switchRune.Value < 0x80 ? (byte)char.ToLowerInvariant((char)switchRune.Value) : (byte)0);
                return true;
            default:
                int start = position;
                while (position < text.Length)
                {
                    Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
                    if (Rune.IsWhiteSpace(rune))
                    {
                        break;
                    }

                    position += consumed;
                }

                text[start..position].CopyTo(word);
                token = new Token(TokenKind.Word, position - start, 0);
                return true;
        }
    }

    private static void SkipWhiteSpace(ReadOnlySpan<byte> text, ref int position)
    {
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                return;
            }

            position += consumed;
        }
    }

    // Reads a quoted word after its opening quote. \" and \\ stand for one character; any other backslash is kept.
    private static int ReadQuoted(ReadOnlySpan<byte> text, ref int position, Span<byte> word)
    {
        int length = 0;
        while (position < text.Length)
        {
            byte b = text[position++];
            if (b == (byte)'"')
            {
                break;
            }

            if (b != (byte)'\\')
            {
                word[length++] = b;
                continue;
            }

            if (position >= text.Length)
            {
                break;
            }

            byte escaped = text[position++];
            if (escaped is not ((byte)'"' or (byte)'\\'))
            {
                word[length++] = (byte)'\\';
            }

            word[length++] = escaped;
        }

        return length;
    }

    private static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> text)
    {
        int start = 0;
        while (start < text.Length)
        {
            Rune.DecodeFromUtf8(text[start..], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            start += consumed;
        }

        int end = text.Length;
        while (end > start)
        {
            Rune.DecodeLastFromUtf8(text[start..end], out Rune rune, out int consumed);
            if (!Rune.IsWhiteSpace(rune))
            {
                break;
            }

            end -= consumed;
        }

        return text[start..end];
    }

    private enum TokenKind : byte
    {
        Word,
        Switch,
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Token(TokenKind Kind, int Length, byte Switch);
}

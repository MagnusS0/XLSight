using System.Buffers;
using System.Text;
using Sight.Common.Xml;

namespace DocSight.Internal.Conversion;

/// <summary>
/// Turns the raw character data of an XML text chunk into the cleaned UTF-8 text of MD-INL-06:
/// entities decoded, no-break space as space, soft hyphen and zero-width characters removed, line
/// ends as one space, other control characters removed, and invalid UTF-8 as U+FFFD.
/// </summary>
/// <remarks>
/// The cleaner allocates nothing per chunk. A CR at the end of a chunk and an LF at the start of
/// the next chunk count as one line end, so the result does not depend on how the lexer splits the
/// text. Call <see cref="Reset"/> at the start of each text element. The method follows
/// <c>clean_text</c> in <c>src/shared/text.rs</c> of anydoc (https://github.com/firecrawl/anydoc, MIT).
/// </remarks>
internal sealed class TextCleaner : IDisposable
{
    private byte[] _decoded = ArrayPool<byte>.Shared.Rent(4096);
    private byte[] _cleaned = ArrayPool<byte>.Shared.Rent(4096);
    private bool _skipLineFeed;

    /// <summary>Forgets a CR at the end of the previous element.</summary>
    public void Reset() => _skipLineFeed = false;

    /// <summary>Cleans a chunk of text.</summary>
    /// <param name="raw">The raw bytes of the chunk, with entities not decoded.</param>
    /// <param name="isCData">Whether the chunk is a CDATA section, whose text is literal.</param>
    /// <returns>The cleaned text. It stays valid until the next call.</returns>
    public ReadOnlySpan<byte> Clean(ReadOnlySpan<byte> raw, bool isCData)
    {
        ReadOnlySpan<byte> source = raw;
        if (!isCData && Utf8XmlText.NeedsDecoding(raw))
        {
            if (_decoded.Length < raw.Length)
            {
                Grow(ref _decoded, raw.Length);
            }

            source = _decoded.AsSpan(0, Utf8XmlText.Decode(raw, _decoded));
        }

        if (source.IndexOfAnyExceptInRange((byte)0x20, (byte)0x7E) < 0)
        {
            _skipLineFeed = false;
            return source;
        }

        // An invalid byte becomes three bytes (U+FFFD), so the worst case is three times the source.
        if (_cleaned.Length < source.Length * 3)
        {
            Grow(ref _cleaned, source.Length * 3);
        }

        return _cleaned.AsSpan(0, CleanSlow(source, _cleaned));
    }

    /// <summary>Returns the pooled arrays.</summary>
    public void Dispose()
    {
        byte[] decoded = _decoded;
        byte[] cleaned = _cleaned;
        _decoded = [];
        _cleaned = [];
        if (decoded.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(decoded);
        }

        if (cleaned.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(cleaned);
        }
    }

    private static void Grow(ref byte[] array, int minimum)
    {
        ArrayPool<byte>.Shared.Return(array);
        array = ArrayPool<byte>.Shared.Rent(minimum);
    }

    private int CleanSlow(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        int written = 0;
        int position = 0;
        while (position < source.Length)
        {
            OperationStatus status = Rune.DecodeFromUtf8(source[position..], out Rune rune, out int consumed);
            position += consumed;
            if (status != OperationStatus.Done)
            {
                // Invalid or cut-off UTF-8 becomes one replacement character per maximal invalid subsequence.
                destination[written++] = 0xEF;
                destination[written++] = 0xBF;
                destination[written++] = 0xBD;
                _skipLineFeed = false;
                continue;
            }

            bool skipLineFeed = _skipLineFeed;
            _skipLineFeed = false;
            switch (rune.Value)
            {
                case '\r':
                    destination[written++] = (byte)' ';
                    _skipLineFeed = true;
                    break;
                case '\n':
                    if (!skipLineFeed)
                    {
                        destination[written++] = (byte)' ';
                    }

                    break;
                case '\t':
                    destination[written++] = (byte)'\t';
                    break;
                case 0xA0:
                    destination[written++] = (byte)' ';
                    break;
                case 0xAD or 0x200B or 0xFEFF:
                    break;
                default:
                    if (!Rune.IsControl(rune))
                    {
                        written += rune.EncodeToUtf8(destination[written..]);
                    }

                    break;
            }
        }

        return written;
    }
}

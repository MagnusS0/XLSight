using System.Text;

namespace PptSight.Internal.Slides;

/// <summary>
/// Collects the text of a slide title as one line: white space runs collapse to one space, the ends are trimmed, and the text is cut
/// at a code point once it reaches the byte limit, followed by an ellipsis.
/// </summary>
/// <remarks>The builder expects cleaned UTF-8 (see <see cref="TextCleaner"/>), so every sequence in it is valid.</remarks>
internal sealed class HeadingText
{
    private static ReadOnlySpan<byte> Ellipsis => "…"u8;

    private readonly int _maxBytes;
    private byte[] _text;
    private int _length;
    private bool _separatorPending;
    private bool _truncated;

    /// <param name="maxBytes">The byte limit of the text. The ellipsis comes after it.</param>
    public HeadingText(int maxBytes)
    {
        _maxBytes = maxBytes;
        _text = new byte[Math.Min(maxBytes, 256) + Ellipsis.Length];
    }

    /// <summary>Gets a value indicating whether the title has text that a reader sees.</summary>
    public bool HasText => _length > 0;

    /// <summary>Gets the text, with the ellipsis when the limit cut it. It stays valid until the next <see cref="Clear"/>.</summary>
    public ReadOnlySpan<byte> Text => _text.AsSpan(0, _length);

    /// <summary>Gets a value indicating whether the text reached the limit, so that more text cannot change the result.</summary>
    public bool IsFull => _truncated;

    /// <summary>Starts a new title.</summary>
    public void Clear()
    {
        _length = 0;
        _separatorPending = false;
        _truncated = false;
    }

    /// <summary>Marks a break in the text: the next text follows a space. A break at the start or the end has no effect.</summary>
    public void AddSeparator() => _separatorPending = true;

    /// <summary>Appends cleaned text.</summary>
    /// <param name="text">Valid UTF-8 without line ends.</param>
    public void Append(ReadOnlySpan<byte> text)
    {
        int position = 0;
        while (position < text.Length && !_truncated)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            position += consumed;
            if (Rune.IsWhiteSpace(rune))
            {
                _separatorPending = true;
                continue;
            }

            int needed = rune.Utf8SequenceLength + (_separatorPending && _length > 0 ? 1 : 0);
            if (_length + needed > _maxBytes)
            {
                _truncated = true;
                Ellipsis.CopyTo(Grow(Ellipsis.Length));
                _length += Ellipsis.Length;
                return;
            }

            if (_separatorPending && _length > 0)
            {
                Grow(1)[0] = (byte)' ';
                _length++;
            }

            _separatorPending = false;
            _length += rune.EncodeToUtf8(Grow(rune.Utf8SequenceLength));
        }
    }

    private Span<byte> Grow(int additional)
    {
        if (_length + additional > _text.Length)
        {
            Array.Resize(ref _text, Math.Min(_maxBytes + Ellipsis.Length, Math.Max(_text.Length * 2, _length + additional)));
        }

        return _text.AsSpan(_length);
    }
}

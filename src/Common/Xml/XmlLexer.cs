using System.Buffers;
using System.Text;

namespace Sight.Common.Xml;

/// <summary>
/// A forward-only, non-validating XML tokenizer over a UTF-8 byte stream.
/// </summary>
/// <remarks>
/// <para>
/// The lexer reports start tags, end tags and character data. It skips comments, processing
/// instructions and DOCTYPE declarations, and it does not resolve namespaces, decode entities or
/// check that end tags match start tags. Callers interpret names and decode text with
/// <see cref="Utf8XmlText"/>.
/// </para>
/// <para>
/// All spans returned by members stay valid only until the next call to <see cref="Read"/> or
/// <see cref="SkipElement"/>, because the lexer reuses one pooled buffer.
/// </para>
/// <para>
/// Two limits are independent on purpose. <c>readSize</c> caps how many bytes one stream read
/// requests, and it never changes the token sequence. <c>maxTagBytes</c> caps how large one tag
/// can be while its attributes stay available. A larger tag is streamed past: the lexer still
/// reports its name, depth and empty-element flag, but <see cref="AttributesAvailable"/> is
/// <see langword="false"/>. This keeps memory bounded for tags such as VML image data
/// attributes, which can be hundreds of kilobytes.
/// </para>
/// <para>
/// Character data can arrive as several consecutive <see cref="XmlTokenKind.Text"/> tokens when
/// it does not fit in the buffer. A text chunk never ends inside an entity reference.
/// </para>
/// </remarks>
internal sealed class XmlLexer : IDisposable
{
    /// <summary>The default number of bytes requested from the stream per read.</summary>
    public const int DefaultReadSize = 64 * 1024;

    /// <summary>The default size limit for a tag whose attributes stay available.</summary>
    public const int DefaultMaxTagBytes = 256 * 1024;

    private const int MaxNameBytes = 1024;

    // An entity reference longer than this is treated as literal text, so the text-chunk split
    // rule never holds back an unbounded tail.
    private const int MaxEntityBytes = 32;

    private static readonly SearchValues<byte> s_tagEndOrQuote = SearchValues.Create(">\"'"u8);
    private static readonly SearchValues<byte> s_nameEnd = SearchValues.Create(" \t\r\n/>"u8);

    private readonly Stream _source;
    private readonly int _readSize;
    private readonly int _maxTagBytes;
    private byte[] _buffer;
    private int _pos;
    private int _end;
    private long _bufferOffset;
    private bool _eof;
    private bool _disposed;

    private int _tokenStart;
    private int _nameStart;
    private int _nameLength;
    private int _attributesStart;
    private int _attributesLength;
    private int _textStart;
    private int _textLength;
    private byte[]? _detachedName;

    /// <summary>Creates a lexer over <paramref name="source"/>, which must produce UTF-8.</summary>
    /// <param name="source">The stream to read. The lexer does not dispose it.</param>
    /// <param name="readSize">The maximum number of bytes requested per stream read.</param>
    /// <param name="maxTagBytes">The largest tag whose attributes stay available.</param>
    public XmlLexer(Stream source, int readSize = DefaultReadSize, int maxTagBytes = DefaultMaxTagBytes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(readSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTagBytes, 64);

        _source = source;
        _readSize = readSize;
        _maxTagBytes = maxTagBytes;
        _buffer = ArrayPool<byte>.Shared.Rent(Math.Max(Math.Min(readSize, DefaultReadSize), 4096));
    }

    /// <summary>Gets the kind of the current token.</summary>
    public XmlTokenKind Kind { get; private set; }

    /// <summary>
    /// Gets the element depth. A start tag increments it before it is reported, an end tag
    /// decrements it before it is reported, and an empty-element tag reports the depth of its
    /// content without changing it afterwards.
    /// </summary>
    public int Depth { get; private set; }

    /// <summary>Gets a value indicating whether the current start tag ends with <c>/&gt;</c>.</summary>
    public bool IsEmptyElement { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the attributes of the current start tag can be read.
    /// It is <see langword="false"/> when the tag exceeded the tag size limit.
    /// </summary>
    public bool AttributesAvailable { get; private set; }

    /// <summary>Gets a value indicating whether the current text token came from a CDATA section.</summary>
    /// <remarks>CDATA text is literal; callers must not decode entities in it.</remarks>
    public bool IsCData { get; private set; }

    /// <summary>Gets a value indicating whether the input ended inside markup.</summary>
    public bool IsTruncated { get; private set; }

    /// <summary>Gets the stream offset of the first byte of the current token.</summary>
    public long TokenPosition => _bufferOffset + _tokenStart;

    /// <summary>Gets the qualified name of the current start or end tag.</summary>
    public ReadOnlySpan<byte> Name =>
        _detachedName is not null
            ? _detachedName.AsSpan(0, _nameLength)
            : _buffer.AsSpan(_nameStart, _nameLength);

    /// <summary>Gets the prefix of <see cref="Name"/>, or an empty span when it has none.</summary>
    public ReadOnlySpan<byte> Prefix
    {
        get
        {
            ReadOnlySpan<byte> name = Name;
            int colon = name.IndexOf((byte)':');
            return colon < 0 ? default : name[..colon];
        }
    }

    /// <summary>Gets the local part of <see cref="Name"/>.</summary>
    public ReadOnlySpan<byte> LocalName
    {
        get
        {
            ReadOnlySpan<byte> name = Name;
            return name[(name.IndexOf((byte)':') + 1)..];
        }
    }

    /// <summary>Gets the raw bytes of the current text token. Entities are not decoded.</summary>
    public ReadOnlySpan<byte> Text => _buffer.AsSpan(_textStart, _textLength);

    /// <summary>Gets the raw attribute region of the current start tag.</summary>
    public XmlAttributeReader Attributes =>
        AttributesAvailable ? new XmlAttributeReader(_buffer.AsSpan(_attributesStart, _attributesLength)) : default;

    /// <summary>
    /// Finds an attribute by its exact qualified name and returns its raw value.
    /// </summary>
    /// <returns><see langword="false"/> when the attribute is absent or attributes are unavailable.</returns>
    public bool TryGetAttribute(ReadOnlySpan<byte> qualifiedName, out ReadOnlySpan<byte> rawValue)
    {
        XmlAttributeReader reader = Attributes;
        while (reader.MoveNext())
        {
            if (reader.Name.SequenceEqual(qualifiedName))
            {
                rawValue = reader.RawValue;
                return true;
            }
        }

        rawValue = default;
        return false;
    }

    /// <summary>Advances to the next token.</summary>
    /// <returns><see langword="false"/> at the end of the input.</returns>
    public bool Read()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // An empty element reports its content depth; the next token starts back at the parent depth.
        if (Kind == XmlTokenKind.StartElement && IsEmptyElement)
        {
            Depth--;
        }

        _detachedName = null;
        IsEmptyElement = false;
        AttributesAvailable = false;
        IsCData = false;

        while (true)
        {
            if (_pos >= _end && !Fill())
            {
                Kind = XmlTokenKind.None;
                return false;
            }

            if (_bufferOffset == 0 && _pos == 0 && SkipUtf8ByteOrderMark())
            {
                continue;
            }

            _tokenStart = _pos;
            if (_buffer[_pos] != (byte)'<')
            {
                ReadText();
                return true;
            }

            if (ReadMarkup())
            {
                return true;
            }
        }
    }

    // Reads the markup at _pos. Returns false when the markup produces no token, such as a
    // comment, a processing instruction or a declaration.
    private bool ReadMarkup()
    {
        if (!EnsureAvailable(2))
        {
            IsTruncated = true;
            _pos = _end;
            return false;
        }

        return _buffer[_pos + 1] switch
        {
            (byte)'/' => ReadEndTag(),
            (byte)'?' => SkipProcessingInstruction(),
            (byte)'!' => ReadBangConstruct(),
            _ => ReadStartTag(),
        };
    }

    private bool SkipProcessingInstruction()
    {
        SkipPast("?>"u8);
        return false;
    }

    /// <summary>
    /// Skips the content of the current start tag, leaving the lexer on its matching end tag.
    /// Does nothing for an empty-element tag.
    /// </summary>
    /// <exception cref="InvalidOperationException">The current token is not a start tag.</exception>
    public void SkipElement()
    {
        if (Kind != XmlTokenKind.StartElement)
        {
            throw new InvalidOperationException("SkipElement requires the lexer to be on a start tag.");
        }

        if (IsEmptyElement)
        {
            return;
        }

        int targetDepth = Depth - 1;
        while (Read())
        {
            if (Kind == XmlTokenKind.EndElement && Depth == targetDepth)
            {
                return;
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = [];
    }

    // Skips a UTF-8 byte order mark at the start of the stream. Returns true when it skipped one.
    private bool SkipUtf8ByteOrderMark()
    {
        if (!StartsWithAvailable([0xEF, 0xBB, 0xBF]))
        {
            return false;
        }

        _pos = 3;
        return true;
    }

    private void ReadText()
    {
        while (true)
        {
            ReadOnlySpan<byte> available = _buffer.AsSpan(_pos, _end - _pos);
            int lt = available.IndexOf((byte)'<');
            if (lt >= 0)
            {
                SetText(_pos, lt);
                return;
            }

            // Collect at least half a read before splitting, so text arrives in large chunks.
            if (!_eof && available.Length < Math.Max(_readSize, 4096) / 2 && Fill())
            {
                continue;
            }

            int length = available.Length;
            if (!_eof)
            {
                length = SafeTextSplit(available);
            }

            SetText(_pos, length);
            return;
        }
    }

    private void SetText(int start, int length)
    {
        Kind = XmlTokenKind.Text;
        _textStart = start;
        _textLength = length;
        _pos = start + length;
    }

    // Returns a split point that does not cut an entity reference in two.
    private static int SafeTextSplit(ReadOnlySpan<byte> text)
    {
        int window = Math.Min(text.Length, MaxEntityBytes);
        int amp = text[^window..].LastIndexOf((byte)'&');
        if (amp < 0)
        {
            return text.Length;
        }

        int ampIndex = text.Length - window + amp;
        if (text[ampIndex..].IndexOf((byte)';') >= 0 || ampIndex == 0)
        {
            return text.Length;
        }

        return ampIndex;
    }

    private bool ReadEndTag()
    {
        int nameOffset = 2;
        int gt = FindInMarkup((byte)'>', nameOffset);
        if (gt < 0)
        {
            IsTruncated = true;
            _pos = _end;
            return false;
        }

        ReadOnlySpan<byte> inner = _buffer.AsSpan(_pos + nameOffset, gt - nameOffset);
        int nameEnd = inner.IndexOfAny(s_nameEnd);
        _nameStart = _pos + nameOffset;
        _nameLength = nameEnd < 0 ? inner.Length : nameEnd;
        _pos += gt + 1;
        Depth--;
        Kind = XmlTokenKind.EndElement;
        return true;
    }

    private bool ReadStartTag()
    {
        int gt = FindTagEnd(out bool oversized);
        if (oversized)
        {
            return ReadOversizedStartTag();
        }

        if (gt < 0)
        {
            IsTruncated = true;
            _pos = _end;
            return false;
        }

        ReadOnlySpan<byte> inner = _buffer.AsSpan(_pos + 1, gt - 1);
        bool isEmpty = !inner.IsEmpty && inner[^1] == (byte)'/';
        if (isEmpty)
        {
            inner = inner[..^1];
        }

        int nameEnd = inner.IndexOfAny(s_nameEnd);
        int nameLength = nameEnd < 0 ? inner.Length : nameEnd;

        _nameStart = _pos + 1;
        _nameLength = nameLength;
        _attributesStart = _nameStart + nameLength;
        _attributesLength = inner.Length - nameLength;
        _pos += gt + 1;

        Depth++;
        IsEmptyElement = isEmpty;

        // A tag can fit in one large read and still exceed the limit. Apply the limit here too,
        // so the read size never changes what callers see.
        AttributesAvailable = gt + 1 <= _maxTagBytes;
        Kind = XmlTokenKind.StartElement;
        return true;
    }

    // Reports a start tag that exceeds the tag size limit. Keeps only its name and streams past
    // the rest, so the buffer never grows beyond the limit.
    private bool ReadOversizedStartTag()
    {
        ReadOnlySpan<byte> head = _buffer.AsSpan(_pos + 1, Math.Min(_end - _pos - 1, MaxNameBytes));
        int nameEnd = head.IndexOfAny(s_nameEnd);
        int nameLength = nameEnd < 0 ? head.Length : nameEnd;
        _detachedName = head[..nameLength].ToArray();
        _nameLength = nameLength;

        byte quote = 0;
        byte previous = 0;
        _pos += 1 + nameLength;
        while (true)
        {
            if (_pos >= _end)
            {
                _pos = _end;
                if (!Fill())
                {
                    IsTruncated = true;
                    return false;
                }
            }

            ReadOnlySpan<byte> chunk = _buffer.AsSpan(_pos, _end - _pos);
            for (int i = 0; i < chunk.Length; i++)
            {
                byte b = chunk[i];
                if (quote != 0)
                {
                    if (b == quote)
                    {
                        quote = 0;
                    }
                }
                else if (b is (byte)'"' or (byte)'\'')
                {
                    quote = b;
                }
                else if (b == (byte)'>')
                {
                    _pos += i + 1;
                    Depth++;
                    IsEmptyElement = previous == (byte)'/';
                    AttributesAvailable = false;
                    Kind = XmlTokenKind.StartElement;
                    return true;
                }

                previous = b;
            }

            _pos = _end;
        }
    }

    private bool ReadBangConstruct()
    {
        if (StartsWithAvailable("<!--"u8))
        {
            SkipPast("-->"u8);
            return false;
        }

        if (StartsWithAvailable("<![CDATA["u8))
        {
            int bodyOffset = "<![CDATA["u8.Length;
            int close = FindSequenceInMarkup("]]>"u8, bodyOffset);
            if (close < 0)
            {
                IsTruncated = true;
                _pos = _end;
                return false;
            }

            Kind = XmlTokenKind.Text;
            IsCData = true;
            _textStart = _pos + bodyOffset;
            _textLength = close - bodyOffset;
            _pos += close + 3;
            return true;
        }

        SkipDeclaration();
        return false;
    }

    // Skips <!DOCTYPE ...> and similar declarations, including an internal subset in brackets.
    // Entities declared there are never expanded, so a declaration cannot amplify the input.
    private void SkipDeclaration()
    {
        int bracketDepth = 0;
        int i = 2;
        while (true)
        {
            if (_pos + i >= _end)
            {
                if (!Fill())
                {
                    IsTruncated = true;
                    _pos = _end;
                    return;
                }

                continue;
            }

            byte b = _buffer[_pos + i];
            if (b == (byte)'[')
            {
                bracketDepth++;
            }
            else if (b == (byte)']')
            {
                bracketDepth--;
            }
            else if (b == (byte)'>' && bracketDepth <= 0)
            {
                _pos += i + 1;
                return;
            }

            i++;
        }
    }

    private void SkipPast(ReadOnlySpan<byte> terminator)
    {
        int index = FindSequenceInMarkup(terminator, 2);
        if (index < 0)
        {
            IsTruncated = true;
            _pos = _end;
            return;
        }

        _pos += index + terminator.Length;
    }

    private bool StartsWithAvailable(ReadOnlySpan<byte> prefix) =>
        EnsureAvailable(prefix.Length) && _buffer.AsSpan(_pos, prefix.Length).SequenceEqual(prefix);

    // Finds the closing '>' of the start tag at _pos, skipping quoted attribute values.
    // Returns the offset from _pos, or -1 at end of input. Sets oversized when the tag exceeds
    // the tag size limit before its end is found.
    private int FindTagEnd(out bool oversized)
    {
        oversized = false;
        int offset = 1;
        while (true)
        {
            ReadOnlySpan<byte> span = _buffer.AsSpan(_pos, _end - _pos);
            int i = offset;
            while (i < span.Length)
            {
                int hit = span[i..].IndexOfAny(s_tagEndOrQuote);
                if (hit < 0)
                {
                    i = span.Length;
                    break;
                }

                i += hit;
                byte b = span[i];
                if (b == (byte)'>')
                {
                    return i;
                }

                int close = span[(i + 1)..].IndexOf(b);
                if (close < 0)
                {
                    // Resume at the opening quote once more data arrives.
                    break;
                }

                i += close + 2;
                offset = i;
            }

            if (span.Length >= _maxTagBytes)
            {
                oversized = true;
                return -1;
            }

            if (!Fill())
            {
                return -1;
            }
        }
    }

    private int FindInMarkup(byte value, int offset)
    {
        while (true)
        {
            int index = _buffer.AsSpan(_pos + offset, _end - _pos - offset).IndexOf(value);
            if (index >= 0)
            {
                return offset + index;
            }

            offset = _end - _pos;
            if (!Fill())
            {
                return -1;
            }
        }
    }

    private int FindSequenceInMarkup(ReadOnlySpan<byte> value, int offset)
    {
        while (true)
        {
            int index = _buffer.AsSpan(_pos + offset, _end - _pos - offset).IndexOf(value);
            if (index >= 0)
            {
                return offset + index;
            }

            offset = Math.Max(offset, _end - _pos - value.Length + 1);
            if (!Fill())
            {
                return -1;
            }
        }
    }

    private bool EnsureAvailable(int count)
    {
        while (_end - _pos < count)
        {
            if (!Fill())
            {
                return false;
            }
        }

        return true;
    }

    // Reads more input after the unconsumed bytes at _pos. Compacts first, and grows the buffer
    // only while a single tag or construct is larger than the buffer.
    private bool Fill()
    {
        if (_eof)
        {
            return false;
        }

        if (_pos > 0)
        {
            int remaining = _end - _pos;
            _buffer.AsSpan(_pos, remaining).CopyTo(_buffer);
            _bufferOffset += _pos;
            _tokenStart -= _pos;
            _end = remaining;
            _pos = 0;
        }

        if (_end == _buffer.Length)
        {
            byte[] larger = ArrayPool<byte>.Shared.Rent(_buffer.Length * 2);
            _buffer.AsSpan(0, _end).CopyTo(larger);
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = larger;
        }

        int request = Math.Min(_buffer.Length - _end, _readSize);
        int read = _source.Read(_buffer, _end, request);
        if (read == 0)
        {
            _eof = true;
            return false;
        }

        _end += read;
        return true;
    }

    /// <summary>
    /// Returns a stream that produces UTF-8 for an XML part, transcoding UTF-16 input that
    /// starts with a byte order mark. OPC allows UTF-16 parts, but almost all are UTF-8.
    /// </summary>
    /// <remarks>The returned stream owns <paramref name="source"/>.</remarks>
    public static Stream OpenUtf8(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);

        Span<byte> bom = stackalloc byte[2];
        int read = source.ReadAtLeast(bom, 2, throwOnEndOfStream: false);
        Encoding? encoding = read == 2 ? DetectUtf16(bom) : null;
        if (encoding is not null)
        {
            // The byte order mark is consumed here; transcoding it would emit U+FEFF as text.
            return Encoding.CreateTranscodingStream(source, encoding, Encoding.UTF8, leaveOpen: false);
        }

        return new PrefixedStream(bom[..read].ToArray(), source);
    }

    private static Encoding? DetectUtf16(ReadOnlySpan<byte> bom) => bom switch
    {
        [0xFF, 0xFE] => Encoding.Unicode,
        [0xFE, 0xFF] => Encoding.BigEndianUnicode,
        _ => null,
    };
}

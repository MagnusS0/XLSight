using System.Buffers;

namespace Sight.Common.Xml;

/// <summary>
/// A forward-only, non-validating XML tokenizer over a UTF-8 byte stream.
/// </summary>
/// <remarks>
/// <para>
/// The lexer reports start tags, end tags and character data. It skips comments, processing
/// instructions and DOCTYPE declarations. It does not resolve namespaces, decode entities or check
/// that end tags match start tags. It reports the encoding named in the XML declaration (see
/// <see cref="DeclaredEncoding"/>) but does not act on it. Callers interpret names, decode
/// text with <see cref="Utf8XmlText"/>, and reject damage such as a DOCTYPE (see
/// <see cref="HasDocumentTypeDeclaration"/>) or an encoding other than UTF-8.
/// </para>
/// <para>
/// All spans returned by members stay valid only until the next call to <see cref="Read"/> or
/// <see cref="SkipElement"/>, because the lexer reuses one pooled buffer.
/// </para>
/// <para>
/// The token sequence does not depend on how the stream splits its data or on
/// <c>readSize</c>. Only the boundaries between consecutive <see cref="XmlTokenKind.Text"/>
/// chunks can differ. A text chunk never ends inside an entity reference or inside a UTF-8
/// sequence.
/// </para>
/// <para>
/// Memory stays bounded. <c>maxTagBytes</c> caps how large one start tag can be while its
/// attributes stay available. A larger tag is streamed past: the lexer still reports its name,
/// depth and empty-element flag, but <see cref="AttributesAvailable"/> is
/// <see langword="false"/>. This handles tags such as VML image data attributes, which can be
/// hundreds of kilobytes. Comments, processing instructions, DOCTYPE declarations, end tags and
/// CDATA sections of any size are streamed through the same buffer. Names longer than 1024 bytes
/// are cut to their first 1024 bytes.
/// </para>
/// <para>
/// Malformed input produces a best-effort token sequence. <see cref="Depth"/> becomes negative
/// after unmatched end tags, and a tag such as <c>&lt;e/ &gt;</c> is reported as a start tag that
/// is not empty.
/// </para>
/// </remarks>
internal sealed class XmlLexer : IDisposable
{
    /// <summary>The default number of bytes requested from the stream per read.</summary>
    public const int DefaultReadSize = 64 * 1024;

    /// <summary>
    /// The default size limit for a start tag whose attributes stay available. It equals the
    /// default buffer size, so well-formed WordprocessingML never makes the buffer grow.
    /// </summary>
    public const int DefaultMaxTagBytes = 64 * 1024;

    /// <summary>The longest name the lexer reports. Longer names are cut to this length.</summary>
    public const int MaxNameBytes = 1024;

    private const int MinBufferSize = 4096;

    // An XML declaration is a few dozen bytes. A longer one is treated as absent, so the lexer
    // never buffers more than this to read it.
    private const int MaxDeclarationBytes = 512;

    private static readonly SearchValues<byte> s_tagEndOrQuote = SearchValues.Create(">\"'"u8);
    private static readonly SearchValues<byte> s_nameEnd = SearchValues.Create(" \t\r\n/>"u8);

    private readonly Stream _source;
    private readonly int _readSize;
    private readonly int _maxTagBytes;

    // Text and CDATA are collected up to this many bytes before a chunk is returned. It is half
    // the initial buffer, so character data never makes the buffer grow.
    private readonly int _textChunkTarget;

    private byte[] _buffer;
    private int _pos;
    private int _end;
    private long _bufferOffset;
    private bool _eof;
    private bool _disposed;
    private bool _inCData;
    private bool _declarationRead;
    private bool _retain;
    private byte[]? _declaredEncoding;

    // Start-tag scan state. It survives Fill, which moves the unconsumed bytes to the start of
    // the buffer, because offsets are relative to _pos.
    private int _scanOffset;
    private byte _quote;

    private long _tokenPosition;
    private int _nameStart;
    private int _nameLength;
    private int _nameColon;
    private int _attributesStart;
    private int _attributesLength;
    private int _textStart;
    private int _textLength;
    private byte[]? _nameCopy;
    private bool _nameCopied;

    /// <summary>Creates a lexer over <paramref name="source"/>, which must produce UTF-8.</summary>
    /// <param name="source">The stream to read. The lexer does not dispose it.</param>
    /// <param name="readSize">The maximum number of bytes requested per stream read. At least 1.</param>
    /// <param name="maxTagBytes">
    /// The largest start tag, in bytes, whose attributes stay available. At least
    /// 2 × <see cref="MaxNameBytes"/>, so the name of an oversized tag is always in the buffer.
    /// </param>
    public XmlLexer(Stream source, int readSize = DefaultReadSize, int maxTagBytes = DefaultMaxTagBytes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(readSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTagBytes, 2 * MaxNameBytes);

        _source = source;
        _readSize = readSize;
        _maxTagBytes = maxTagBytes;

        int initialSize = Math.Clamp(readSize, MinBufferSize, DefaultReadSize);
        _buffer = ArrayPool<byte>.Shared.Rent(initialSize);
        _textChunkTarget = initialSize / 2;
    }

    /// <summary>Gets the kind of the current token.</summary>
    public XmlTokenKind Kind { get; private set; }

    /// <summary>
    /// Gets the element depth. A start tag increments it before it is reported, and an end tag
    /// decrements it before it is reported, so a root element is reported at depth 1 and its end
    /// tag at depth 0. An empty-element tag is reported at the depth of its content, and the
    /// next token is back at the parent's depth.
    /// </summary>
    public int Depth { get; private set; }

    /// <summary>Gets a value indicating whether the current start tag ends with <c>/&gt;</c>.</summary>
    public bool IsEmptyElement { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the attributes of the current start tag can be read.
    /// It is <see langword="false"/> when the tag is larger than the tag size limit.
    /// </summary>
    public bool AttributesAvailable { get; private set; }

    /// <summary>Gets a value indicating whether the current text token came from a CDATA section.</summary>
    /// <remarks>CDATA text is literal; callers must not decode entities in it.</remarks>
    public bool IsCData { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the input ended inside markup or a CDATA section.
    /// Once set, it stays set.
    /// </summary>
    public bool IsTruncated { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the input contained a DOCTYPE declaration. The lexer
    /// skips the declaration and never expands entities declared in it. Office Open XML parts
    /// must not contain one, so callers can treat it as damage.
    /// </summary>
    public bool HasDocumentTypeDeclaration { get; private set; }

    /// <summary>
    /// Gets the value of the <c>encoding</c> pseudo-attribute of the XML declaration, exactly as
    /// written (for example <c>UTF-8</c> or <c>utf-8</c>), or an empty span when the input has no
    /// declaration or the declaration has no <c>encoding</c>.
    /// </summary>
    /// <remarks>
    /// The lexer reads the declaration while it looks for the first token, so the value is
    /// available after the first successful call to <see cref="Read"/>. The lexer does not act on
    /// the value: it reads UTF-8 whatever the declaration says, so callers reject encodings they
    /// cannot supply. A declaration longer than 512 bytes is not read and sets
    /// <see cref="IsDeclarationUnreadable"/>. A declaration that is not the first thing in the input is ignored.
    /// </remarks>
    public ReadOnlySpan<byte> DeclaredEncoding => _declaredEncoding;

    /// <summary>
    /// Gets a value indicating whether the input starts with an XML declaration that the lexer did not read because it is
    /// longer than 512 bytes. <see cref="DeclaredEncoding"/> is then empty although the declaration can name an encoding.
    /// </summary>
    /// <remarks>Like <see cref="DeclaredEncoding"/>, the value is available after the first successful call to <see cref="Read"/>.</remarks>
    public bool IsDeclarationUnreadable { get; private set; }

    /// <summary>
    /// Gets the byte offset of the first byte of the current token in the stream given to the
    /// lexer. The offset counts a UTF-8 byte order mark. For a text token it is the offset of the
    /// chunk's first byte; for CDATA text that is after <c>&lt;![CDATA[</c>.
    /// </summary>
    public long TokenPosition => _tokenPosition;

    /// <summary>Gets the qualified name of the current start or end tag.</summary>
    public ReadOnlySpan<byte> Name
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _nameCopied ? _nameCopy!.AsSpan(0, _nameLength) : _buffer.AsSpan(_nameStart, _nameLength);
        }
    }

    /// <summary>Gets the prefix of <see cref="Name"/>, or an empty span when it has none.</summary>
    public ReadOnlySpan<byte> Prefix => _nameColon < 0 ? default : Name[.._nameColon];

    /// <summary>Gets the local part of <see cref="Name"/>.</summary>
    public ReadOnlySpan<byte> LocalName => Name[(_nameColon + 1)..];

    /// <summary>Gets the raw bytes of the current text token. Entities are not decoded.</summary>
    public ReadOnlySpan<byte> Text
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _buffer.AsSpan(_textStart, _textLength);
        }
    }

    /// <summary>Gets a reader over the attributes of the current start tag.</summary>
    /// <remarks>The reader is empty when <see cref="AttributesAvailable"/> is <see langword="false"/>.</remarks>
    public XmlAttributeReader Attributes
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return AttributesAvailable ? new XmlAttributeReader(_buffer.AsSpan(_attributesStart, _attributesLength)) : default;
        }
    }

    /// <summary>
    /// Gets the raw bytes of the attribute region of the current start tag: everything between
    /// the name and the closing <c>&gt;</c> or <c>/&gt;</c>. The span is empty when
    /// <see cref="AttributesAvailable"/> is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// Use it for a cheap test of the whole tag, such as
    /// <c>AttributeBytes.IndexOf("xmlns"u8) &gt;= 0</c>, before the attributes are enumerated. The span
    /// stays valid only until the next call to <see cref="Read"/> or <see cref="SkipElement"/>.
    /// </remarks>
    public ReadOnlySpan<byte> AttributeBytes
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return AttributesAvailable ? _buffer.AsSpan(_attributesStart, _attributesLength) : default;
        }
    }

    /// <summary>
    /// Gets a value indicating whether <see cref="TryRewind"/> can start the input again: retaining was requested and the bytes read so
    /// far still sit at the start of the buffer.
    /// </summary>
    public bool CanRewind => _retain;

    /// <summary>
    /// Keeps the bytes that the lexer has read in the buffer, so that <see cref="TryRewind"/> can read them again. Call it before the first
    /// <see cref="Read"/>. The buffer never moves its content while the lexer retains. When the input fills the buffer, the lexer stops retaining
    /// and goes on as usual, so memory stays bounded and <see cref="CanRewind"/> becomes <see langword="false"/>.
    /// </summary>
    public void RetainForRewind() => _retain = true;

    /// <summary>
    /// Starts reading the input again from its first byte, without reading the stream again for bytes that the buffer holds. The lexer is in
    /// the state of a new lexer: the same tokens follow, and the flags and the declared encoding are set again when the lexer meets them.
    /// </summary>
    /// <returns><see langword="false"/> when the lexer cannot rewind (see <see cref="CanRewind"/>). It is unchanged then.</returns>
    public bool TryRewind()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_retain)
        {
            return false;
        }

        _pos = 0;
        _tokenPosition = 0;
        _textStart = 0;
        _textLength = 0;
        _inCData = false;
        _nameCopied = false;
        _declarationRead = false;
        _declaredEncoding = null;
        Kind = XmlTokenKind.None;
        Depth = 0;
        IsEmptyElement = false;
        AttributesAvailable = false;
        IsCData = false;
        IsTruncated = false;
        HasDocumentTypeDeclaration = false;
        IsDeclarationUnreadable = false;
        return true;
    }

    /// <summary>Gets the capacity of the internal buffer, for tests of the memory bound.</summary>
    internal int BufferCapacity => _buffer.Length;

    /// <summary>
    /// Determines whether the current start or end tag has the given prefix and local name.
    /// The comparison is exact and does not resolve namespaces.
    /// </summary>
    /// <param name="prefix">The expected prefix. An empty span matches only an unprefixed name.</param>
    /// <param name="localName">The expected local name.</param>
    /// <returns>
    /// <see langword="false"/> when the current token is not a start or end tag, or when the
    /// name differs.
    /// </returns>
    public bool NameIs(ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> localName) =>
        Kind is XmlTokenKind.StartElement or XmlTokenKind.EndElement
        && Prefix.SequenceEqual(prefix)
        && LocalName.SequenceEqual(localName);

    /// <summary>
    /// Finds an attribute by prefix and local name and returns its raw value. When the tag
    /// repeats the attribute, the first occurrence wins. The comparison does not resolve namespaces.
    /// </summary>
    /// <param name="prefix">The expected prefix. An empty span matches only an unprefixed attribute.</param>
    /// <param name="localName">The expected local name.</param>
    /// <param name="rawValue">The raw value, valid until the next call to <see cref="Read"/>.</param>
    /// <returns><see langword="false"/> when the attribute is absent or attributes are unavailable.</returns>
    public bool TryGetAttribute(ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> localName, out ReadOnlySpan<byte> rawValue)
    {
        XmlAttributeReader reader = Attributes;
        while (reader.MoveNext())
        {
            if (reader.Prefix.SequenceEqual(prefix) && reader.LocalName.SequenceEqual(localName))
            {
                rawValue = reader.RawValue;
                return true;
            }
        }

        rawValue = default;
        return false;
    }

    /// <summary>
    /// Finds an attribute by its exact qualified name and returns its raw value. When the tag
    /// repeats the attribute, the first occurrence wins.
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

        _nameCopied = false;
        IsEmptyElement = false;
        AttributesAvailable = false;
        IsCData = false;

        while (true)
        {
            if (_inCData)
            {
                if (ReadCData())
                {
                    return true;
                }

                continue;
            }

            if (_pos >= _end && !Fill())
            {
                Kind = XmlTokenKind.None;
                return false;
            }

            if (_bufferOffset == 0 && _pos == 0 && SkipUtf8ByteOrderMark())
            {
                continue;
            }

            _tokenPosition = _bufferOffset + _pos;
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

    /// <summary>
    /// Skips the content of the current start tag, leaving the lexer on its matching end tag.
    /// Does nothing for an empty-element tag.
    /// </summary>
    /// <returns><see langword="false"/> when the input ended before the matching end tag.</returns>
    /// <exception cref="InvalidOperationException">The current token is not a start tag.</exception>
    public bool SkipElement()
    {
        if (Kind != XmlTokenKind.StartElement)
        {
            throw new InvalidOperationException("SkipElement requires the lexer to be on a start tag.");
        }

        if (IsEmptyElement)
        {
            return true;
        }

        int targetDepth = Depth - 1;
        while (Read())
        {
            if (Kind == XmlTokenKind.EndElement && Depth == targetDepth)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Searches the rest of the input for an element with the given local name, without tokenizing it. The search starts at the
    /// current read position and reads the stream on, so it costs about as much as inflating the input.
    /// </summary>
    /// <param name="localName">The local name to look for, such as <c>ph</c>. At least one byte.</param>
    /// <returns>
    /// <see langword="true"/> when the input holds <c>&lt;</c> or <c>:</c>, the name, and then a space, a tab, a line break, <c>/</c> or <c>&gt;</c>.
    /// That is every start tag and end tag with the name, with or without a prefix. It is also a comment, a CDATA section, text or an attribute
    /// value that holds the same bytes, so a <see langword="true"/> is a hint and not a proof. <see langword="false"/> is certain: the input
    /// has no element with the name.
    /// </returns>
    /// <remarks>
    /// The search does not check markup, so damage is not reported. The call moves the read position: call <see cref="TryRewind"/> afterwards,
    /// which succeeds when <see cref="RetainForRewind"/> was called and the input found the name or ended within the first buffer of the lexer.
    /// Memory stays bounded as for <see cref="Read"/>.
    /// </remarks>
    public bool ContainsElementName(ReadOnlySpan<byte> localName)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (localName.IsEmpty)
        {
            throw new ArgumentException("The name is empty.", nameof(localName));
        }

        while (true)
        {
            if (HasElementName(_buffer.AsSpan(_pos, _end - _pos), localName))
            {
                return true;
            }

            // Keep what may be the start of a match: the byte before the name and the name.
            _pos = Math.Max(_pos, _end - localName.Length - 1);
            if (!Fill())
            {
                _pos = _end;
                return false;
            }
        }
    }

    private static bool HasElementName(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> name)
    {
        int offset = 0;
        while (true)
        {
            int index = bytes[offset..].IndexOf(name);
            if (index < 0)
            {
                return false;
            }

            int at = offset + index;
            int after = at + name.Length;
            if (at > 0
                && bytes[at - 1] is (byte)'<' or (byte)':'
                && after < bytes.Length
                && bytes[after] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'/' or (byte)'>')
            {
                return true;
            }

            offset = at + 1;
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

        switch (_buffer[_pos + 1])
        {
            case (byte)'/':
                return ReadEndTag();
            case (byte)'?':
                if (!_declarationRead && Kind == XmlTokenKind.None && _tokenPosition <= 3)
                {
                    ReadXmlDeclaration();
                }

                SkipThrough("?>"u8, offset: 2);
                return false;
            case (byte)'!':
                return ReadBangConstruct();
            default:
                return ReadStartTag();
        }
    }

    // Records the encoding pseudo-attribute of an XML declaration at _pos without consuming it.
    // Only the first processing instruction of the input can be a declaration.
    private void ReadXmlDeclaration()
    {
        _declarationRead = true;
        while (true)
        {
            ReadOnlySpan<byte> available = _buffer.AsSpan(_pos, _end - _pos);
            int close = available.IndexOf("?>"u8);
            if (close >= 0)
            {
                if (close <= MaxDeclarationBytes)
                {
                    ParseXmlDeclaration(available[..close]);
                }
                else
                {
                    IsDeclarationUnreadable = IsDeclarationTarget(available);
                }

                return;
            }

            // Without a terminator in the first MaxDeclarationBytes + 2 bytes, "?>" cannot start at or before MaxDeclarationBytes.
            if (available.Length >= MaxDeclarationBytes + 2)
            {
                IsDeclarationUnreadable = IsDeclarationTarget(available);
                return;
            }

            if (!Fill())
            {
                return;
            }
        }
    }

    // The target must be exactly "xml": "<?xml-stylesheet" and other long instructions are not declarations.
    private static bool IsDeclarationTarget(ReadOnlySpan<byte> instruction) =>
        instruction.StartsWith("<?xml"u8) && instruction.Length > 5 && instruction[5] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'?';

    private void ParseXmlDeclaration(ReadOnlySpan<byte> declaration)
    {
        // The target must be exactly "xml": "<?xml-stylesheet" is a different instruction.
        if (!declaration.StartsWith("<?xml"u8)
            || declaration.Length == 5
            || declaration[5] is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
        {
            return;
        }

        var attributes = new XmlAttributeReader(declaration[5..]);
        while (attributes.MoveNext())
        {
            if (attributes.Name.SequenceEqual("encoding"u8))
            {
                _declaredEncoding = attributes.RawValue.ToArray();
                return;
            }
        }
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

            if (!_eof && available.Length < _textChunkTarget && Fill())
            {
                continue;
            }

            int length = _eof ? available.Length : SafeTextSplit(available);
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

    // Returns where to end a text chunk that is not the last one: before an entity reference
    // that may continue in the next read, or else before an incomplete UTF-8 sequence.
    private static int SafeTextSplit(ReadOnlySpan<byte> text)
    {
        int window = Math.Min(text.Length, Utf8XmlText.MaxReferenceBytes);
        int amp = text[^window..].LastIndexOf((byte)'&');
        if (amp >= 0)
        {
            int ampIndex = text.Length - window + amp;

            // A chunk must not be empty, so a reference at the very start is returned as is.
            if (ampIndex > 0 && !text[ampIndex..].Contains((byte)';'))
            {
                return ampIndex;
            }
        }

        return Utf8CompleteLength(text);
    }

    // Returns the length of the longest prefix of text that does not end inside a UTF-8 sequence.
    private static int Utf8CompleteLength(ReadOnlySpan<byte> text)
    {
        int start = text.Length - 1;
        while (start >= 0 && text.Length - start <= 3 && (text[start] & 0xC0) == 0x80)
        {
            start--;
        }

        if (start <= 0)
        {
            return text.Length;
        }

        byte lead = text[start];
        int needed = lead switch
        {
            >= 0xF0 => 4,
            >= 0xE0 => 3,
            >= 0xC0 => 2,
            _ => 1,
        };

        return text.Length - start < needed ? start : text.Length;
    }

    private bool ReadEndTag()
    {
        const int nameOffset = 2;
        int searched = nameOffset;
        while (true)
        {
            int gt = _buffer.AsSpan(_pos + searched, _end - _pos - searched).IndexOf((byte)'>');
            if (gt >= 0)
            {
                gt += searched;
                SetName(_buffer.AsSpan(_pos + nameOffset, gt - nameOffset), _pos + nameOffset);
                _pos += gt + 1;
                break;
            }

            searched = _end - _pos;
            if (searched > nameOffset + MaxNameBytes)
            {
                // A huge end tag: keep the name and stream past the rest.
                CopyName(_buffer.AsSpan(_pos + nameOffset, MaxNameBytes + 1));
                if (!SkipThrough(">"u8, offset: nameOffset + MaxNameBytes))
                {
                    return false;
                }

                break;
            }

            if (!Fill())
            {
                IsTruncated = true;
                _pos = _end;
                return false;
            }
        }

        Depth--;
        Kind = XmlTokenKind.EndElement;
        return true;
    }

    private bool ReadStartTag()
    {
        _scanOffset = 1;
        _quote = 0;
        while (true)
        {
            int gt = ScanTagEnd();
            if (gt >= 0)
            {
                ReportStartTag(gt);
                return true;
            }

            if (_end - _pos >= _maxTagBytes)
            {
                return ReadOversizedStartTag();
            }

            if (!Fill())
            {
                IsTruncated = true;
                _pos = _end;
                return false;
            }
        }
    }

    // Reports the complete start tag whose closing '>' is at _pos + gt.
    private void ReportStartTag(int gt)
    {
        ReadOnlySpan<byte> inner = _buffer.AsSpan(_pos + 1, gt - 1);
        bool isEmpty = !inner.IsEmpty && inner[^1] == (byte)'/';
        if (isEmpty)
        {
            inner = inner[..^1];
        }

        int nameLength = SetName(inner, _pos + 1);
        _attributesStart = _pos + 1 + nameLength;
        _attributesLength = inner.Length - nameLength;
        _pos += gt + 1;

        Depth++;
        IsEmptyElement = isEmpty;

        // A tag can arrive in one large read and still exceed the limit. Applying the limit by
        // tag size, not by buffer contents, keeps the result independent of the read size.
        AttributesAvailable = gt + 1 <= _maxTagBytes;
        Kind = XmlTokenKind.StartElement;
    }

    // Reports a start tag that exceeds the tag size limit. Keeps only its name and streams past
    // the rest with the same scan state, so the buffer never grows beyond the limit.
    private bool ReadOversizedStartTag()
    {
        // The constructor guarantees _maxTagBytes > MaxNameBytes + 1, so the name region is buffered.
        CopyName(_buffer.AsSpan(_pos + 1, MaxNameBytes + 1));
        while (true)
        {
            // Drop everything scanned except the last byte, which decides IsEmptyElement.
            _pos += _scanOffset - 1;
            _scanOffset = 1;
            if (!Fill())
            {
                IsTruncated = true;
                _pos = _end;
                return false;
            }

            int gt = ScanTagEnd();
            if (gt >= 0)
            {
                IsEmptyElement = _buffer[_pos + gt - 1] == (byte)'/';
                _pos += gt + 1;
                Depth++;
                AttributesAvailable = false;
                Kind = XmlTokenKind.StartElement;
                return true;
            }
        }
    }

    // Continues the quote-aware scan for the '>' that closes the start tag at _pos.
    // Returns its offset from _pos, or -1 when more input is needed.
    private int ScanTagEnd()
    {
        ReadOnlySpan<byte> span = _buffer.AsSpan(_pos, _end - _pos);
        int i = _scanOffset;
        while (i < span.Length)
        {
            if (_quote != 0)
            {
                int close = span[i..].IndexOf(_quote);
                if (close < 0)
                {
                    i = span.Length;
                    break;
                }

                i += close + 1;
                _quote = 0;
                continue;
            }

            int hit = span[i..].IndexOfAny(s_tagEndOrQuote);
            if (hit < 0)
            {
                i = span.Length;
                break;
            }

            i += hit;
            if (span[i] == (byte)'>')
            {
                _scanOffset = i;
                return i;
            }

            _quote = span[i];
            i++;
        }

        _scanOffset = i;
        return -1;
    }

    // Sets the name from the start of region, cut to MaxNameBytes. Returns the full name length.
    private int SetName(ReadOnlySpan<byte> region, int bufferIndex)
    {
        int nameEnd = region.IndexOfAny(s_nameEnd);
        int fullLength = nameEnd < 0 ? region.Length : nameEnd;
        _nameStart = bufferIndex;
        _nameLength = Math.Min(fullLength, MaxNameBytes);
        _nameColon = _buffer.AsSpan(_nameStart, _nameLength).IndexOf((byte)':');
        return fullLength;
    }

    // Copies the name at the start of region out of the buffer, cut to MaxNameBytes, so the
    // buffer can be reused while the rest of the tag streams past.
    private void CopyName(ReadOnlySpan<byte> region)
    {
        int nameEnd = region.IndexOfAny(s_nameEnd);
        ReadOnlySpan<byte> name = region[..Math.Min(nameEnd < 0 ? region.Length : nameEnd, MaxNameBytes)];
        _nameCopy ??= new byte[MaxNameBytes];
        name.CopyTo(_nameCopy);
        _nameLength = name.Length;
        _nameColon = name.IndexOf((byte)':');
        _nameCopied = true;
    }

    private bool ReadBangConstruct()
    {
        if (StartsWithAvailable("<!--"u8))
        {
            // Search after "<!--", so "<!-->" does not count as a complete comment.
            SkipThrough("-->"u8, offset: 4);
            return false;
        }

        if (StartsWithAvailable("<![CDATA["u8))
        {
            _pos += "<![CDATA["u8.Length;
            _inCData = true;
            return ReadCData();
        }

        SkipDeclaration();
        return false;
    }

    // Returns the next chunk of the CDATA section at _pos. Returns false when the section ends
    // without producing more text.
    private bool ReadCData()
    {
        while (true)
        {
            ReadOnlySpan<byte> available = _buffer.AsSpan(_pos, _end - _pos);
            int close = available.IndexOf("]]>"u8);
            if (close >= 0)
            {
                _inCData = false;
                if (close == 0)
                {
                    _pos += 3;
                    return false;
                }

                SetCData(close);
                _pos += 3;
                return true;
            }

            if (!_eof && available.Length < _textChunkTarget && Fill())
            {
                continue;
            }

            if (_eof)
            {
                _inCData = false;
                IsTruncated = true;
                if (available.IsEmpty)
                {
                    return false;
                }

                SetCData(available.Length);
                return true;
            }

            // Hold back two bytes that may start "]]>", and any incomplete UTF-8 sequence.
            SetCData(Utf8CompleteLength(available[..^2]));
            return true;
        }
    }

    private void SetCData(int length)
    {
        _tokenPosition = _bufferOffset + _pos;
        SetText(_pos, length);
        IsCData = true;
    }

    // Skips <!DOCTYPE ...> and similar declarations, including an internal subset in brackets.
    // Entities declared there are never expanded, so a declaration cannot amplify the input.
    private void SkipDeclaration()
    {
        HasDocumentTypeDeclaration = true;
        int bracketDepth = 0;
        int i = 2;
        while (true)
        {
            for (; _pos + i < _end; i++)
            {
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
            }

            // Drop the scanned bytes, so a huge declaration does not grow the buffer.
            _pos = _end;
            i = 0;
            if (!Fill())
            {
                IsTruncated = true;
                return;
            }
        }
    }

    // Advances _pos past the next occurrence of terminator at or after _pos + offset. Bytes
    // already searched are dropped before each refill, so the buffer does not grow.
    // Returns false and sets IsTruncated when the input ends first.
    private bool SkipThrough(ReadOnlySpan<byte> terminator, int offset)
    {
        while (true)
        {
            int start = Math.Min(_pos + offset, _end);
            int index = _buffer.AsSpan(start, _end - start).IndexOf(terminator);
            if (index >= 0)
            {
                _pos = start + index + terminator.Length;
                return true;
            }

            // Keep a tail that may hold the start of the terminator.
            _pos = Math.Max(start, _end - (terminator.Length - 1));
            offset = 0;
            if (!Fill())
            {
                IsTruncated = true;
                _pos = _end;
                return false;
            }
        }
    }

    private bool StartsWithAvailable(ReadOnlySpan<byte> prefix) =>
        EnsureAvailable(prefix.Length) && _buffer.AsSpan(_pos, prefix.Length).SequenceEqual(prefix);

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

    // Reads more input after the unconsumed bytes at _pos. Moves those bytes to the start of the
    // buffer first, and grows the buffer only while one start tag within the tag size limit is
    // larger than the buffer.
    private bool Fill()
    {
        if (_eof)
        {
            return false;
        }

        // While the lexer retains, the bytes stay where they are. A full buffer ends the retaining.
        if (_retain && _end == _buffer.Length)
        {
            _retain = false;
        }

        if (!_retain && _pos > 0)
        {
            int remaining = _end - _pos;
            _buffer.AsSpan(_pos, remaining).CopyTo(_buffer);
            _bufferOffset += _pos;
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
        int read = _source.Read(_buffer.AsSpan(_end, request));
        if (read == 0)
        {
            _eof = true;
            return false;
        }

        _end += read;
        return true;
    }
}

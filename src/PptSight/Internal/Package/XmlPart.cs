using System.Text;
using Sight.Common.Xml;

namespace PptSight.Internal.Package;

/// <summary>
/// An open XML part: a <see cref="XmlLexer"/> over the part's limited stream, converted to UTF-8.
/// </summary>
/// <remarks>
/// The first call to <see cref="Read"/> checks the encoding named in the XML declaration and
/// throws <see cref="PptSightException"/> with <see cref="PptSightErrorKind.InvalidPackage"/>
/// when the declaration is too long to read, or when the name does not match the bytes: the part must
/// be UTF-8 without a UTF-16 byte order mark, or UTF-16 with one. A UTF-16 part is transcoded by
/// <see cref="XmlEncoding.OpenUtf8(Stream, out bool)"/> before the lexer sees it. The part owns its stream and lexer.
/// </remarks>
internal sealed class XmlPart : IDisposable
{
    private readonly Stream _stream;
    private readonly string _path;
    private readonly bool _transcoded;
    private bool _encodingChecked;

    /// <summary>Creates a part over <paramref name="limitedStream"/>, which the part then owns.</summary>
    /// <param name="path">The part name, used in error messages.</param>
    /// <param name="limitedStream">The part's stream with its limits applied.</param>
    /// <param name="readSize">The number of bytes requested from the stream per read.</param>
    /// <param name="maxTagBytes">The largest start tag whose attributes stay available.</param>
    public XmlPart(string path, Stream limitedStream, int readSize = XmlLexer.DefaultReadSize, int maxTagBytes = XmlLexer.DefaultMaxTagBytes)
    {
        _path = path;
        _stream = XmlEncoding.OpenUtf8(limitedStream, out _transcoded);
        Source = limitedStream as LimitedPartStream;
        Lexer = new XmlLexer(_stream, readSize, maxTagBytes);
    }

    /// <summary>Gets the part name, as given to the constructor.</summary>
    public string PartPath => _path;

    /// <summary>Gets the limited stream that the part reads, or <see langword="null"/> when the part was created over another stream.</summary>
    public LimitedPartStream? Source { get; }

    /// <summary>Gets the lexer. Call <see cref="Read"/> instead of <see cref="XmlLexer.Read"/> for the first token.</summary>
    public XmlLexer Lexer { get; }

    /// <summary>Makes the part rewindable: the lexer keeps what it reads in its buffer. Call it before the first <see cref="Read"/>.</summary>
    public void RetainForRewind() => Lexer.RetainForRewind();

    /// <summary>Gets a value indicating whether <see cref="TryRewind"/> can succeed.</summary>
    public bool CanRewind => Lexer.CanRewind;

    /// <summary>
    /// Starts the part again from its first byte. The next <see cref="Read"/> checks the encoding again, as for a new part. The stream goes on from
    /// where it stopped, so bytes that were read are not inflated again.
    /// </summary>
    /// <returns><see langword="false"/> when the lexer's buffer no longer holds the start of the part.</returns>
    public bool TryRewind()
    {
        if (!Lexer.TryRewind())
        {
            return false;
        }

        _encodingChecked = false;
        return true;
    }

    /// <summary>Advances the lexer to the next token.</summary>
    /// <returns><see langword="false"/> at the end of the part.</returns>
    public bool Read()
    {
        bool result = Lexer.Read();
        if (!_encodingChecked)
        {
            _encodingChecked = true;
            ThrowIfEncodingUnsupported();
        }

        return result;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Lexer.Dispose();
        _stream.Dispose();
    }

    private void ThrowIfEncodingUnsupported()
    {
        if (Lexer.IsDeclarationUnreadable)
        {
            throw new PptSightException(
                PptSightErrorKind.InvalidPackage,
                $"The part '{_path}' has an XML declaration that is longer than PptSight reads, so its encoding is unknown.");
        }

        ReadOnlySpan<byte> encoding = Lexer.DeclaredEncoding;
        bool matches = encoding.IsEmpty
            || (_transcoded
                ? Ascii.EqualsIgnoreCase(encoding, "utf-16"u8)
                : Ascii.EqualsIgnoreCase(encoding, "utf-8"u8));
        if (matches)
        {
            return;
        }

        string reason = _transcoded
            ? "The part starts with a UTF-16 byte order mark."
            : "The part has no UTF-16 byte order mark, so PptSight reads it as UTF-8.";
        throw new PptSightException(
            PptSightErrorKind.InvalidPackage,
            $"The part '{_path}' declares the encoding '{Encoding.UTF8.GetString(encoding)}'. {reason}");
    }
}

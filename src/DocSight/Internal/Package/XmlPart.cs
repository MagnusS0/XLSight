using System.Text;
using Sight.Common.Xml;

namespace DocSight.Internal.Package;

/// <summary>
/// An open XML part: a <see cref="XmlLexer"/> over the part's limited stream, converted to UTF-8.
/// </summary>
/// <remarks>
/// The first call to <see cref="Read"/> checks the encoding named in the XML declaration and
/// throws <see cref="DocSightException"/> with <see cref="DocSightErrorKind.InvalidPackage"/>
/// when it is neither UTF-8 nor UTF-16. A UTF-16 part is transcoded by
/// <see cref="XmlEncoding.OpenUtf8"/> before the lexer sees it. The part owns its stream and lexer.
/// </remarks>
internal sealed class XmlPart : IDisposable
{
    private readonly Stream _stream;
    private readonly string _path;
    private bool _encodingChecked;

    /// <summary>Creates a part over <paramref name="limitedStream"/>, which the part then owns.</summary>
    /// <param name="path">The part name, used in error messages.</param>
    /// <param name="limitedStream">The part's stream with its limits applied.</param>
    /// <param name="readSize">The number of bytes requested from the stream per read.</param>
    public XmlPart(string path, Stream limitedStream, int readSize = XmlLexer.DefaultReadSize)
    {
        _path = path;
        _stream = XmlEncoding.OpenUtf8(limitedStream);
        Source = limitedStream as LimitedPartStream;
        Lexer = new XmlLexer(_stream, readSize);
    }

    /// <summary>Gets the part name, as given to the constructor.</summary>
    public string PartPath => _path;

    /// <summary>Gets the limited stream that the part reads, or <see langword="null"/> when the part was created over another stream.</summary>
    public LimitedPartStream? Source { get; }

    /// <summary>Gets the lexer. Call <see cref="Read"/> instead of <see cref="XmlLexer.Read"/> for the first token.</summary>
    public XmlLexer Lexer { get; }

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
        ReadOnlySpan<byte> encoding = Lexer.DeclaredEncoding;
        if (encoding.IsEmpty
            || Ascii.EqualsIgnoreCase(encoding, "utf-8"u8)
            || Ascii.EqualsIgnoreCase(encoding, "utf-16"u8))
        {
            return;
        }

        throw new DocSightException(
            DocSightErrorKind.InvalidPackage,
            $"The part '{_path}' declares the encoding '{Encoding.UTF8.GetString(encoding)}'. DocSight reads only UTF-8 and UTF-16 parts.");
    }
}

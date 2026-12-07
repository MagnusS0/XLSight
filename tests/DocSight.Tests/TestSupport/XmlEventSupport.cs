using System.Text;
using DocSight.Internal.Package;
using DocSight.Internal.Xml;

namespace DocSight.Tests.TestSupport;

/// <summary>Helpers that run <see cref="OoxmlReader"/> over XML text and render its events.</summary>
internal static class XmlEventSupport
{
    public const string W = DocxBuilder.TransitionalWordNamespace;
    public const string StrictW = DocxBuilder.StrictWordNamespace;
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    public const string Wps = "http://schemas.microsoft.com/office/word/2010/wordprocessingShape";
    public const string W14 = "http://schemas.microsoft.com/office/word/2010/wordml";

    /// <summary>Wraps <paramref name="body"/> in a <c>w:document</c> element with the <c>w</c> prefix bound.</summary>
    public static string Doc(string body, string extraNamespaces = "") =>
        $"""<w:document xmlns:w="{W}"{extraNamespaces}>{body}</w:document>""";

    /// <summary>Joins expected dump lines the way <see cref="OoxmlEventDump"/> ends each line.</summary>
    public static string Lines(params string[] lines) => string.Join('\n', lines) + "\n";

    public static XmlPart OpenPart(string xml, int? chunkSize = null)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(xml);
        Stream stream = chunkSize is { } size ? new ChunkedStream(bytes, size) : new MemoryStream(bytes);
        return new XmlPart("word/document.xml", stream);
    }

    public static string Dump(string xml, int? chunkSize = null) => Dump(xml, chunkSize, out _);

    public static string Dump(string xml, int? chunkSize, out OoxmlReader reader)
    {
        using XmlPart part = OpenPart(xml, chunkSize);
        reader = new OoxmlReader(part);
        return OoxmlEventDump.Create(reader);
    }

    /// <summary>A read-only stream that returns at most a fixed number of bytes per read.</summary>
    private sealed class ChunkedStream(byte[] data, int chunkSize) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int count = Math.Min(Math.Min(buffer.Length, chunkSize), data.Length - _position);
            data.AsSpan(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

using System.IO.Compression;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds small .docx packages in memory from XML strings, for package and reader tests.</summary>
internal sealed class DocxBuilder
{
    public const string TransitionalWordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    public const string StrictWordNamespace = "http://purl.oclc.org/ooxml/wordprocessingml/main";
    public const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    public const string StrictOfficeDocumentType = "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument";

    private readonly List<(string Name, byte[] Content, CompressionLevel Level)> _entries = [];

    /// <summary>The XML of a minimal Word document in the Transitional namespace.</summary>
    public static string DocumentXml(string wordNamespace = TransitionalWordNamespace, string body = "<w:p><w:r><w:t>Hello</w:t></w:r></w:p>") =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="{wordNamespace}"><w:body>{body}</w:body></w:document>""";

    /// <summary>The XML of a package relationships part that points to <paramref name="target"/> as the main document.</summary>
    public static string PackageRelationshipsXml(string target = "word/document.xml", string type = OfficeDocumentType) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{type}" Target="{target}"/></Relationships>""";

    /// <summary>Starts a package with a main part at <c>word/document.xml</c> and the matching package relationships.</summary>
    public static DocxBuilder Standard(string? documentXml = null) =>
        new DocxBuilder()
            .Add("_rels/.rels", PackageRelationshipsXml())
            .Add("word/document.xml", documentXml ?? DocumentXml());

    public DocxBuilder Add(string name, string content, CompressionLevel level = CompressionLevel.Optimal) =>
        Add(name, Encoding.UTF8.GetBytes(content), level);

    public DocxBuilder Add(string name, byte[] content, CompressionLevel level = CompressionLevel.Optimal)
    {
        _entries.Add((name, content, level));
        return this;
    }

    public DocxBuilder Replace(string name, string content)
    {
        _entries.RemoveAll(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
        return Add(name, content);
    }

    public DocxBuilder Remove(string name)
    {
        _entries.RemoveAll(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
        return this;
    }

    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content, CompressionLevel level) in _entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name, level);
                using Stream entryStream = entry.Open();
                entryStream.Write(content);
            }
        }

        return stream.ToArray();
    }

    public MemoryStream ToStream() => new(ToBytes());

    /// <summary>Returns a Compound File Binary file whose directory names the given stream, as an encrypted Word file does.</summary>
    /// <param name="streamName">The stream name to embed as UTF-16 text, or <see langword="null"/> for a CFB file with no marker.</param>
    /// <param name="markerOffset">The byte offset of the name, at least 512.</param>
    /// <param name="length">The total length of the file.</param>
    public static byte[] CompoundFile(string? streamName, int markerOffset = 512, int length = 2048)
    {
        byte[] bytes = new byte[Math.Max(length, markerOffset + 64)];
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(bytes, 0);
        if (streamName is not null)
        {
            Encoding.Unicode.GetBytes(streamName).CopyTo(bytes, markerOffset);
        }

        return bytes;
    }
}

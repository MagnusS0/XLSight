using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>
/// Builds a package for the image extraction tests: a main part, owner parts (headers, footers, notes, comments) with their own
/// relationships, and image entries whose bytes name the entry, so that a test can tell the entries apart.
/// </summary>
internal sealed class ImagePackage
{
    public const string MainPart = "word/document.xml";

    private readonly string _body;
    private readonly List<(string Name, byte[] Bytes)> _entries = [];
    private readonly Dictionary<string, StringBuilder> _relationships = new(StringComparer.Ordinal);
    private readonly List<(string Name, string Xml)> _parts = [];
    private int _ownerCount;

    public ImagePackage(string body = "<w:p/>")
    {
        _body = body;
    }

    /// <summary>The bytes that <see cref="Entry(string)"/> stores for an entry.</summary>
    public static byte[] BytesOf(string entryName) => Encoding.UTF8.GetBytes("bytes of " + entryName);

    /// <summary>Adds an owner part in <c>word/</c> with a relationship of <paramref name="kind"/> from the main part.</summary>
    /// <param name="kind"><c>header</c>, <c>footer</c>, <c>footnotes</c>, <c>endnotes</c> or <c>comments</c>.</param>
    /// <param name="fileName">The file name of the part in <c>word/</c>.</param>
    /// <param name="xml">The XML of the part.</param>
    public ImagePackage Owner(string kind, string fileName, string xml)
    {
        Relationship(MainPart, $"rIdOwner{_ownerCount++}", $"{Md.RelationshipNamespace}/{kind}", fileName, external: false);
        _parts.Add(("word/" + fileName, xml));
        return this;
    }

    /// <summary>Adds an image relationship to the relationships of <paramref name="ownerPart"/>.</summary>
    public ImagePackage Image(string ownerPart, string id, string target, bool external = false) =>
        Relationship(ownerPart, id, ImageXml.ImageType, target, external);

    public ImagePackage Relationship(string ownerPart, string id, string type, string target, bool external)
    {
        if (!_relationships.TryGetValue(ownerPart, out StringBuilder? xml))
        {
            xml = new StringBuilder();
            _relationships[ownerPart] = xml;
        }

        xml.Append(CultureInfo.InvariantCulture, $"<Relationship Id=\"{id}\" Type=\"{type}\" Target=\"{ImageXml.Attr(target)}\"{(external ? " TargetMode=\"External\"" : "")}/>");
        return this;
    }

    /// <summary>Adds a zip entry whose bytes are <see cref="BytesOf"/> its name.</summary>
    public ImagePackage Entry(string name) => Entry(name, BytesOf(name));

    public ImagePackage Entry(string name, byte[] bytes)
    {
        _entries.Add((name, bytes));
        return this;
    }

    public byte[] ToBytes()
    {
        DocxBuilder builder = DocxBuilder.Standard(Md.DocumentXml(_body));
        foreach ((string name, string xml) in _parts)
        {
            builder.Add(name, xml);
        }

        foreach ((string owner, StringBuilder xml) in _relationships)
        {
            string rels = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + xml + "</Relationships>";
            builder.Add(Sight.Common.Packaging.OpcPackage.BuildRelationshipsPath(owner), rels);
        }

        foreach ((string name, byte[] bytes) in _entries)
        {
            builder.Add(name, bytes, CompressionLevel.Optimal);
        }

        return builder.ToBytes();
    }

    public MemoryStream ToStream() => new(ToBytes());
}

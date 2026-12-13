using System.Globalization;
using System.Text;
using DocSight.Internal.Package;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds header, footer and comments parts, and documents that have them, for tests.</summary>
internal static class StoryXml
{
    private const string Namespaces =
        $"""xmlns:w="{DocxBuilder.TransitionalWordNamespace}" xmlns:r="{Md.RelationshipNamespace}" xmlns:w14="{Md.Word2010Namespace}" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:wps="http://schemas.microsoft.com/office/word/2010/wordprocessingShape" xmlns:wpg="http://schemas.microsoft.com/office/word/2010/wordprocessingGroup" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math" """;

    public static readonly DocxMarkdownOptions HeadersAndFooters = new() { IncludeHeadersAndFooters = true };
    public static readonly DocxMarkdownOptions Comments = new() { IncludeComments = true };
    public static readonly DocxMarkdownOptions Both = new() { IncludeHeadersAndFooters = true, IncludeComments = true };

    /// <summary>A header part with the given blocks.</summary>
    public static string Header(params string[] blocks) => $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:hdr {Namespaces}>{string.Concat(blocks)}</w:hdr>""";

    /// <summary>A footer part with the given blocks.</summary>
    public static string Footer(params string[] blocks) => $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:ftr {Namespaces}>{string.Concat(blocks)}</w:ftr>""";

    /// <summary>The comments part.</summary>
    public static string CommentsPart(params string[] comments) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:comments {Namespaces}>{string.Concat(comments)}</w:comments>""";

    /// <summary>A <c>w:comment</c>. A null author leaves out <c>w:author</c>.</summary>
    public static string Comment(int id, string? author, params string[] blocks)
    {
        string authorAttribute = author is null ? "" : $" w:author=\"{Md.Xml(author).Replace("\"", "&quot;", StringComparison.Ordinal)}\"";
        return string.Create(CultureInfo.InvariantCulture, $"<w:comment w:id=\"{id}\"{authorAttribute} w:date=\"2024-01-01T00:00:00Z\" w:initials=\"X\">{string.Concat(blocks)}</w:comment>");
    }

    /// <summary>A comment paragraph with a <c>w14:paraId</c>, for the threads of <c>commentsExtended</c>.</summary>
    public static string CommentParagraph(string paraId, string text) => $"<w:p w14:paraId=\"{paraId}\">{Md.R(text)}</w:p>";

    /// <summary>The <c>commentsExtended</c> part. Each entry names a paragraph and, for a reply, the paragraph of its parent.</summary>
    public static string Threads(params (string ParaId, string? Parent)[] entries)
    {
        var xml = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w15:commentsEx xmlns:w15="http://schemas.microsoft.com/office/word/2012/wordml">""");
        foreach ((string paraId, string? parent) in entries)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<w15:commentEx w15:paraId=\"{paraId}\"");
            if (parent is not null)
            {
                xml.Append(CultureInfo.InvariantCulture, $" w15:paraIdParent=\"{parent}\"");
            }

            xml.Append(" w15:done=\"0\"/>");
        }

        return xml.Append("</w15:commentsEx>").ToString();
    }

    /// <summary>A comment range around the runs, with the reference run after it, as Word writes it.</summary>
    public static string Commented(int id, params string[] runs) =>
        string.Create(CultureInfo.InvariantCulture, $"<w:commentRangeStart w:id=\"{id}\"/>{string.Concat(runs)}<w:commentRangeEnd w:id=\"{id}\"/>") + Ref(id);

    /// <summary>A run with a comment reference.</summary>
    public static string Ref(int id, string runProperties = "") =>
        string.Create(CultureInfo.InvariantCulture, $"<w:r>{(runProperties.Length > 0 ? $"<w:rPr>{runProperties}</w:rPr>" : "")}<w:commentReference w:id=\"{id}\"/></w:r>");

    /// <summary>
    /// A document with header, footer and comments parts. Each relationship of <paramref name="parts"/> names a part by its kind
    /// (<c>header</c>, <c>footer</c>, <c>comments</c>, <c>commentsExtended</c>) and its file name in <c>word/</c>. A part whose XML is null has a
    /// relationship but no part.
    /// </summary>
    public static byte[] Docx(string body, params (string Kind, string Name, string? Xml)[] parts) => Docx(body, null, null, null, parts);

    /// <summary>A document with header, footer and comments parts, and a footnotes part, a numbering part and a styles part when they are not null.</summary>
    public static byte[] Docx(string body, string? footnotes, string? numbering, string? styles, params (string Kind, string Name, string? Xml)[] parts)
    {
        DocxBuilder builder = DocxBuilder.Standard(Md.DocumentXml(body));
        var rels = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        int index = 0;
        foreach ((string kind, string name, string? xml) in parts)
        {
            if (kind.StartsWith("hyperlink:", StringComparison.Ordinal))
            {
                rels.Append(CultureInfo.InvariantCulture, $"<Relationship Id=\"{kind[10..]}\" Type=\"{Md.RelationshipNamespace}/hyperlink\" Target=\"{Md.Xml(name)}\" TargetMode=\"External\"/>");
                continue;
            }

            string type = string.Equals(kind, "commentsExtended", StringComparison.Ordinal) ? "http://schemas.microsoft.com/office/2011/relationships/commentsExtended" : $"{Md.RelationshipNamespace}/{kind}";
            rels.Append(CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdS{index++}\" Type=\"{type}\" Target=\"{name}\"/>");
            if (xml is not null)
            {
                builder.Add("word/" + name, xml);
            }
        }

        if (footnotes is not null)
        {
            rels.Append(CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdF\" Type=\"{Md.RelationshipNamespace}/footnotes\" Target=\"footnotes.xml\"/>");
            builder.Add("word/footnotes.xml", footnotes);
        }

        if (numbering is not null)
        {
            builder.Add("word/numbering.xml", numbering);
        }

        if (styles is not null)
        {
            builder.Add("word/styles.xml", styles);
        }

        builder.Add("word/_rels/document.xml.rels", rels.Append("</Relationships>").ToString());
        return builder.ToBytes();
    }

    public static (string Kind, string Name, string? Xml) H(string name, string xml) => ("header", name, xml);

    public static (string Kind, string Name, string? Xml) F(string name, string xml) => ("footer", name, xml);

    public static (string Kind, string Name, string? Xml) C(string xml) => ("comments", "comments.xml", xml);

    /// <summary>An external hyperlink relationship of the main part.</summary>
    public static (string Kind, string Name, string? Xml) Hyperlink(string id, string target) => ("hyperlink:" + id, target, null);

    public static (string Kind, string Name, string? Xml) X(string xml) => ("commentsExtended", "commentsExtended.xml", xml);

    /// <summary>Converts with the options and the limits.</summary>
    public static string Convert(byte[] docx, DocxMarkdownOptions options, DocxLimits? limits = null, long? maxOutputBytes = null) =>
        Md.Convert(docx, new DocxMarkdownOptions
        {
            IncludeHeadersAndFooters = options.IncludeHeadersAndFooters,
            IncludeComments = options.IncludeComments,
            Limits = limits,
            MaxOutputBytes = maxOutputBytes,
        });

    /// <summary>Converts with the options and returns the Markdown and the block count.</summary>
    public static (string Markdown, int BlockCount) Counted(byte[] docx, DocxMarkdownOptions options, DocxLimits? limits = null, long? maxOutputBytes = null)
    {
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        using var input = new MemoryStream(docx);
        DocxMarkdownResult result = DocxMarkdown.Convert(input, output, new DocxMarkdownOptions
        {
            IncludeHeadersAndFooters = options.IncludeHeadersAndFooters,
            IncludeComments = options.IncludeComments,
            Limits = limits,
            MaxOutputBytes = maxOutputBytes,
        });
        return (Encoding.UTF8.GetString(output.WrittenSpan), result.BlockCount);
    }
}

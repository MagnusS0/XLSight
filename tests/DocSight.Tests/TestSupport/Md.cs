using System.Buffers;
using System.Text;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds small documents from body XML and converts them to Markdown.</summary>
internal static class Md
{
    /// <summary>A run with one <c>w:t</c> element. <paramref name="properties"/> goes inside <c>w:rPr</c>.</summary>
    public static string R(string text, string properties = "") =>
        $"""<w:r>{(properties.Length > 0 ? $"<w:rPr>{properties}</w:rPr>" : "")}<w:t xml:space="preserve">{Xml(text)}</w:t></w:r>""";

    /// <summary>A paragraph of plain runs.</summary>
    public static string P(params string[] runs) => $"<w:p>{string.Concat(runs)}</w:p>";

    /// <summary>A paragraph with text in one run.</summary>
    public static string PT(string text) => P(R(text));

    /// <summary>A paragraph with paragraph properties.</summary>
    public static string PWith(string paragraphProperties, params string[] runs) =>
        $"<w:p><w:pPr>{paragraphProperties}</w:pPr>{string.Concat(runs)}</w:p>";

    public static string Xml(string text) => text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal);

    public const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string Word2010Namespace = "http://schemas.microsoft.com/office/word/2010/wordml";

    /// <summary>The XML of a document that declares the namespaces of the markup that the tests use.</summary>
    public static string DocumentXml(string body) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="{DocxBuilder.TransitionalWordNamespace}" xmlns:r="{RelationshipNamespace}" xmlns:w14="{Word2010Namespace}" xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:wps="http://schemas.microsoft.com/office/word/2010/wordprocessingShape" xmlns:wpg="http://schemas.microsoft.com/office/word/2010/wordprocessingGroup" xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:v="urn:schemas-microsoft-com:vml" xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math"><w:body>{body}</w:body></w:document>""";

    /// <summary>The XML of the relationships of the main part. Each hyperlink is an external relationship.</summary>
    public static string HyperlinkRelationships(params (string Id, string Target)[] links) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        + string.Concat(links.Select(static l => $"<Relationship Id=\"{l.Id}\" Type=\"{RelationshipNamespace}/hyperlink\" Target=\"{Xml(l.Target)}\" TargetMode=\"External\"/>"))
        + "</Relationships>";

    public static byte[] Docx(string body, string? styles = null, string? documentXml = null, string? relationships = null, string? numbering = null)
    {
        DocxBuilder builder = DocxBuilder.Standard(documentXml ?? DocumentXml(body));
        if (styles is not null)
        {
            builder.Add("word/styles.xml", styles);
        }

        if (relationships is not null)
        {
            builder.Add("word/_rels/document.xml.rels", relationships);
        }

        if (numbering is not null)
        {
            builder.Add("word/numbering.xml", numbering);
        }

        return builder.ToBytes();
    }

    public static string Convert(string body, string? styles = null, DocxMarkdownOptions? options = null, string? numbering = null) =>
        Convert(Docx(body, styles, numbering: numbering), options);

    /// <summary>Converts a body whose hyperlinks use the relationships <c>rId1</c> to <c>rIdN</c> for the given targets.</summary>
    public static string ConvertWithLinks(string body, params string[] targets) =>
        Convert(Docx(body, relationships: HyperlinkRelationships([.. targets.Select(static (t, i) => ($"rId{i + 1}", t))])));

    /// <summary>A hyperlink element with a relationship id.</summary>
    public static string Link(string id, params string[] content) => LinkWith(id, "", content);

    /// <summary>A hyperlink element with further attributes, such as <c> w:anchor="x"</c>.</summary>
    public static string LinkWith(string id, string attributes, params string[] content) => $"<w:hyperlink r:id=\"{id}\"{attributes}>{string.Concat(content)}</w:hyperlink>";

    /// <summary>A hyperlink element to a bookmark.</summary>
    public static string BookmarkLink(string bookmark, string content) => $"<w:hyperlink w:anchor=\"{Xml(bookmark).Replace("\"", "&quot;", StringComparison.Ordinal)}\">{content}</w:hyperlink>";

    /// <summary>A paragraph with an internal link to a bookmark. A bookmark that a later <c>bookmarkStart</c> names gets its anchor (MD-LNK-04).</summary>
    public static string RefTo(string bookmark) => P(BookmarkLink(bookmark, R("ref")));

    /// <summary>The Markdown of <see cref="RefTo"/>, with the blank line after it.</summary>
    public static string RefToLine(string bookmark) => $"[ref](#{bookmark})\n\n";

    /// <summary>A <c>bookmarkStart</c> element.</summary>
    public static string BookmarkStart(string name, int id = 1) => $"<w:bookmarkStart w:id=\"{id}\" w:name=\"{name}\"/>";

    public static string FldBegin => "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>";

    public static string FldSeparate => "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>";

    public static string FldEnd => "<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    public static string FldInstr(string instruction) => $"<w:r><w:instrText xml:space=\"preserve\">{Xml(instruction)}</w:instrText></w:r>";

    /// <summary>A complete field: begin, instruction, separate, result runs, end.</summary>
    public static string Field(string instruction, params string[] result) => FldBegin + FldInstr(instruction) + FldSeparate + string.Concat(result) + FldEnd;

    /// <summary>A content control at any level.</summary>
    public static string Sdt(string properties, string content) => $"<w:sdt><w:sdtPr>{properties}</w:sdtPr><w:sdtContent>{content}</w:sdtContent></w:sdt>";

    public static string Convert(byte[] docx, DocxMarkdownOptions? options = null)
    {
        using var stream = new MemoryStream(docx);
        return DocxMarkdown.ConvertToString(stream, options);
    }

    /// <summary>A UTF-8 encoding that throws on invalid bytes, so that output cut inside a character fails the test.</summary>
    public static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Converts a document with the given limits and output cap, and decodes the output with <see cref="StrictUtf8"/>.</summary>
    public static string ConvertStrict(byte[] docx, DocxLimits? limits, long maxOutputBytes = long.MaxValue)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        DocxMarkdown.Convert(stream, writer, Options(limits, maxOutputBytes));
        return StrictUtf8.GetString(writer.WrittenSpan);
    }

    /// <summary>Converts a document and returns the output written before a <see cref="DocSightException"/>, and the exception.</summary>
    public static (string Markdown, DocSightException? Error) TryConvert(byte[] docx, DocxMarkdownOptions? options = null)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        try
        {
            DocxMarkdown.Convert(stream, writer, options);
            return (StrictUtf8.GetString(writer.WrittenSpan), null);
        }
        catch (DocSightException error)
        {
            return (StrictUtf8.GetString(writer.WrittenSpan), error);
        }
    }

    /// <summary>The bytes that one conversion allocates on the calling thread. The output is discarded.</summary>
    public static long Allocated(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        return Allocated(stream);
    }

    /// <inheritdoc cref="Allocated(byte[])"/>
    public static long Allocated(Stream stream)
    {
        var sink = new DiscardingWriter();
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocxMarkdown.Convert(stream, sink);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    public static DocxMarkdownOptions Options(DocxLimits? limits = null, long maxOutputBytes = long.MaxValue, IBlockObserver? observer = null, DeviationRecorder? deviations = null) =>
        new() { MaxOutputBytes = maxOutputBytes, Limits = limits, BlockObserver = observer, Deviations = deviations };

    /// <summary>Converts with a deviation recorder and returns the Markdown and the sidecar lines.</summary>
    public static (string Markdown, string[] Deviations) ConvertWithDeviations(string body, string? styles = null, string? numbering = null)
    {
        using var sidecar = new MemoryStream();
        string markdown;
        using (var recorder = new DeviationRecorder(sidecar))
        {
            markdown = Convert(body, styles, Options(deviations: recorder), numbering);
        }

        string text = Encoding.UTF8.GetString(sidecar.ToArray());
        return (markdown, text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Converts a document with a recorder that also writes the <c>stats</c> line, and returns the Markdown and the sidecar lines.</summary>
    public static (string Markdown, string[] Sidecar) ConvertWithStats(byte[] docx, DocxLimits? limits = null)
    {
        using var sidecar = new MemoryStream();
        string markdown;
        using (var recorder = new DeviationRecorder(sidecar, writeStats: true))
        {
            markdown = Convert(docx, Options(limits, deviations: recorder));
        }

        string text = Encoding.UTF8.GetString(sidecar.ToArray());
        return (markdown, text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Converts a body with a recorder that writes the <c>stats</c> line.</summary>
    public static (string Markdown, string[] Sidecar) ConvertWithStats(string body, string? styles = null, string? numbering = null) =>
        ConvertWithStats(Docx(body, styles, numbering: numbering));

    /// <summary>
    /// Converts a document with a block observer and a recorder that writes the <c>stats</c> line. Returns the Markdown, the reported
    /// blocks as <c>ordinal:kind:offset</c> entries, and the sidecar text, so that two conversions can be compared as one value.
    /// </summary>
    public static (string Markdown, string Ordinals, string Sidecar) Observe(byte[] docx, DocxLimits limits, long maxOutputBytes = long.MaxValue)
    {
        var log = new BlockLog();
        using var sidecar = new MemoryStream();
        var output = new ArrayBufferWriter<byte>();
        using (var recorder = new DeviationRecorder(sidecar, writeStats: true))
        using (var input = new MemoryStream(docx))
        {
            DocxMarkdown.Convert(input, output, Options(limits, maxOutputBytes, log, recorder));
        }

        string ordinals = string.Join(';', log.Blocks.Select(static b => $"{b.Ordinal}:{b.Kind}:{b.Offset}"));
        return (Encoding.UTF8.GetString(output.WrittenSpan), ordinals, Encoding.UTF8.GetString(sidecar.ToArray()));
    }

    /// <summary>Collects the blocks that a conversion reports.</summary>
    public sealed class BlockLog : IBlockObserver
    {
        public List<(int Ordinal, BlockKind Kind, long Offset)> Blocks { get; } = [];

        public void OnBlock(int ordinal, BlockKind kind, long outputOffset) => Blocks.Add((ordinal, kind, outputOffset));
    }
}

using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Tests.TestSupport;

/// <summary>
/// Reads a body directly with <see cref="BodyReader"/>, so that a test sees the open stories, and builds the
/// runs that hold a text box.
/// </summary>
internal static class StoryHarness
{
    /// <summary>The result of one reading.</summary>
    /// <param name="Markdown">The Markdown.</param>
    /// <param name="MaxStoryDepth">The most stories that were open at the same time.</param>
    internal sealed record Result(string Markdown, int MaxStoryDepth);

    /// <summary>A run that holds a DrawingML text box with the given blocks.</summary>
    public static string Box(string blocks) => $"<w:r>{Drawing(blocks)}</w:r>";

    /// <summary>The <c>w:drawing</c> element of a text box.</summary>
    public static string Drawing(string blocks) =>
        $"<w:drawing><wp:anchor><a:graphic><a:graphicData><wps:wsp><wps:txbx><w:txbxContent>{blocks}</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing>";

    /// <summary>A run that holds a VML text box with the given blocks, outside any <c>mc:AlternateContent</c>.</summary>
    public static string VmlBox(string blocks) =>
        $"<w:r><w:pict><v:shape><v:textbox><w:txbxContent>{blocks}</w:txbxContent></v:textbox></v:shape></w:pict></w:r>";

    /// <summary>A run with a hidden-text property that holds a text box.</summary>
    public static string HiddenBox(string blocks) => $"<w:r><w:rPr><w:vanish/></w:rPr>{Drawing(blocks)}</w:r>";

    /// <summary>Reads the body and returns the Markdown.</summary>
    public static string Output(string body, string? numbering = null, DocxLimits? limits = null) => Read(body, numbering, limits).Markdown;

    /// <summary>Reads the body.</summary>
    public static Result Read(string body, string? numbering = null, DocxLimits? limits = null)
    {
        limits ??= DocxLimits.Default;
        var sink = new ArrayBufferWriter<byte>();
        int maxDepth = 0;
        using var gate = new OutputGate(long.MaxValue);
        gate.Attach(sink);
        using var buffer = new InlineBuffer(limits.ParagraphBufferBytes, limits.ParagraphBufferItems);
        using var cleaner = new TextCleaner();
        using var writer = new MarkdownBlockWriter(gate);
        NumberingTable table = NumberingTable.Empty;
        if (numbering is not null)
        {
            using var numberingPart = new XmlPart("word/numbering.xml", new MemoryStream(Encoding.UTF8.GetBytes(numbering)));
            table = NumberingTable.Read(numberingPart, limits, StyleTable.Empty);
        }

        var numbers = new ListNumbering(table, StyleTable.Empty);
        using var part = new XmlPart("word/document.xml", new MemoryStream(Encoding.UTF8.GetBytes(Md.DocumentXml(body))));
        var xml = new OoxmlReader(part);
        using var reader = new BodyReader(StyleTable.Empty, numbers, writer, buffer, cleaner, limits);
        reader.Bind(xml, RelationshipTable.Empty);
        while (!reader.Ended)
        {
            reader.Step();
            maxDepth = Math.Max(maxDepth, reader.StoryDepth);
        }

        gate.Finish();

        return new Result(Encoding.UTF8.GetString(sink.WrittenSpan), maxDepth);
    }
}

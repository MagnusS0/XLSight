using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Tests.TestSupport;

/// <summary>
/// Reads a body with a story seam: a <c>w:txbxContent</c> element that is a child of a run starts a story, as a text box will when the
/// reader reads drawings. This is the only way to start a story before the reader reads drawings.
/// </summary>
internal static class StoryHarness
{
    /// <summary>The result of one reading.</summary>
    /// <param name="Markdown">The Markdown.</param>
    /// <param name="MaxStoryDepth">The most stories that were open at the same time.</param>
    /// <param name="Deviations">The lines of the deviation sidecar, when a recorder was used.</param>
    internal sealed record Result(string Markdown, int MaxStoryDepth, string[] Deviations);

    /// <summary>A run that holds a story with the given blocks.</summary>
    public static string Box(string blocks) => $"<w:r><w:txbxContent>{blocks}</w:txbxContent></w:r>";

    /// <summary>A run with a hidden-text property that holds a story.</summary>
    public static string HiddenBox(string blocks) => $"<w:r><w:rPr><w:vanish/></w:rPr><w:txbxContent>{blocks}</w:txbxContent></w:r>";

    /// <summary>Reads the body and returns the Markdown.</summary>
    public static string Output(string body, string? numbering = null, DocxLimits? limits = null) => Read(body, numbering, limits).Markdown;

    /// <summary>Reads the body.</summary>
    public static Result Read(string body, string? numbering = null, DocxLimits? limits = null, bool withRecorder = false)
    {
        limits ??= DocxLimits.Default;
        var sink = new ArrayBufferWriter<byte>();
        using var sidecar = new MemoryStream();
        DeviationRecorder? recorder = withRecorder ? new DeviationRecorder(sidecar) : null;
        int maxDepth = 0;
        try
        {
            using var gate = new OutputGate(long.MaxValue, observer: null);
            gate.Attach(sink);
            using var buffer = new InlineBuffer(limits.ParagraphBufferBytes, limits.ParagraphBufferItems);
            using var cleaner = new TextCleaner();
            using var writer = new MarkdownBlockWriter(gate, recorder);
            NumberingTable table = NumberingTable.Empty;
            if (numbering is not null)
            {
                using var numberingPart = new XmlPart("word/numbering.xml", new MemoryStream(Encoding.UTF8.GetBytes(numbering)));
                table = NumberingTable.Read(numberingPart, limits, StyleTable.Empty);
            }

            var numbers = new ListNumbering(table, StyleTable.Empty);
            using var part = new XmlPart("word/document.xml", new MemoryStream(Encoding.UTF8.GetBytes(Md.DocumentXml(body))));
            var xml = new OoxmlReader(part);
            using var reader = new BodyReader(StyleTable.Empty, numbers, writer, buffer, cleaner, limits, recorder) { StorySeam = true };
            reader.Bind(xml, RelationshipTable.Empty);
            while (!reader.Ended)
            {
                reader.Step();
                maxDepth = Math.Max(maxDepth, reader.StoryDepth);
            }

            writer.ReportListShape();
            gate.Finish();
        }
        finally
        {
            recorder?.Dispose();
        }

        string[] lines = Encoding.UTF8.GetString(sidecar.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return new Result(Encoding.UTF8.GetString(sink.WrittenSpan), maxDepth, lines);
    }
}

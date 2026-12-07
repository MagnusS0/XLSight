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

    public static byte[] Docx(string body, string? styles = null, string? documentXml = null)
    {
        DocxBuilder builder = DocxBuilder.Standard(documentXml ?? DocxBuilder.DocumentXml(body: body));
        if (styles is not null)
        {
            builder.Add("word/styles.xml", styles);
        }

        return builder.ToBytes();
    }

    public static string Convert(string body, string? styles = null, DocxMarkdownOptions? options = null) =>
        Convert(Docx(body, styles), options);

    public static string Convert(byte[] docx, DocxMarkdownOptions? options = null)
    {
        using var stream = new MemoryStream(docx);
        return DocxMarkdown.ConvertToString(stream, options);
    }

    public static DocxMarkdownOptions Options(DocxLimits? limits = null, long maxOutputBytes = long.MaxValue, IBlockObserver? observer = null, DeviationRecorder? deviations = null) =>
        new() { MaxOutputBytes = maxOutputBytes, Limits = limits, BlockObserver = observer, Deviations = deviations };

    /// <summary>Converts with a deviation recorder and returns the Markdown and the sidecar lines.</summary>
    public static (string Markdown, string[] Deviations) ConvertWithDeviations(string body, string? styles = null)
    {
        using var sidecar = new MemoryStream();
        string markdown;
        using (var recorder = new DeviationRecorder(sidecar))
        {
            markdown = Convert(body, styles, Options(deviations: recorder));
        }

        string text = Encoding.UTF8.GetString(sidecar.ToArray());
        return (markdown, text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Collects the blocks that a conversion reports.</summary>
    public sealed class BlockLog : IBlockObserver
    {
        public List<(int Ordinal, BlockKind Kind, long Offset)> Blocks { get; } = [];

        public void OnBlock(int ordinal, BlockKind kind, long outputOffset) => Blocks.Add((ordinal, kind, outputOffset));
    }
}

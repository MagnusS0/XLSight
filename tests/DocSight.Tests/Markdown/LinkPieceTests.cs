using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// Links that are larger than the paragraph buffer (MD-LIM-02, MD-DOC-06).
public sealed partial class LinkPieceTests
{
    private const string Url = "https://example.com/very/long/link";
    private static readonly DocxLimits s_small = new() { ParagraphBufferBytes = 64 };
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly string s_relationships = HyperlinkRelationships(("rId1", Url), ("rId2", "https://example.com/second"));

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordPattern();

    private static string[] Words(string markdown) => [.. WordPattern().Matches(markdown).Select(static m => m.Value)];

    private static string Numbered(string prefix, int count) =>
        string.Join(' ', Enumerable.Range(0, count).Select(i => prefix + i.ToString(CultureInfo.InvariantCulture)));

    private static byte[] LongLinkDocument() => Docx(
        PT("intro text") + P(R("before "), Link("rId1", R(Numbered("one", 30)), R(" bold part", "<w:b/>"), R(" " + Numbered("two", 20))), R(" after")) + PT("middle") + P(Link("rId2", R(Numbered("link", 40)))) + PT("outro"),
        relationships: s_relationships);

    private static string Convert(byte[] docx, long maxBytes = long.MaxValue)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        DocxMarkdown.Convert(stream, writer, Options(s_small, maxBytes));
        return s_strictUtf8.GetString(writer.WrittenSpan);
    }

    [Fact]
    public void MD_LIM_02_LinkLargerThanTheBufferIsWrittenAsSeveralCompleteLinksToTheSameDestination()
    {
        string markdown = Convert(Docx(P(Link("rId1", R(Numbered("word", 60)))), relationships: s_relationships));

        List<string> destinations = LinkSyntax.AssertBalanced(markdown);

        Assert.True(destinations.Count > 2);
        Assert.All(destinations, static d => Assert.Equal(Url, d));
        Assert.Equal(Enumerable.Range(0, 60).Select(static i => "word" + i.ToString(CultureInfo.InvariantCulture)), Words(markdown.Replace(Url, string.Empty, StringComparison.Ordinal)).Where(static w => w.StartsWith("word", StringComparison.Ordinal)));
        Assert.DoesNotContain("\n\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_LIM_02_PieceEndsAtARunBoundaryOutsideLinkTextWhenOneIsAvailable()
    {
        string leading = Numbered("lead", 6);
        string markdown = Convert(Docx(P(R(leading + " "), Link("rId1", R(Numbered("link", 40)))), relationships: s_relationships));

        Assert.StartsWith(leading, markdown, StringComparison.Ordinal);
        Assert.Contains(leading + " [", markdown, StringComparison.Ordinal);
        LinkSyntax.AssertBalanced(markdown);
    }

    [Fact]
    public void MD_LIM_02_EmphasisInsideASplitLinkClosesAtEachPiece()
    {
        string markdown = Convert(Docx(P(Link("rId1", R(Numbered("em", 50), "<w:i/>"))), relationships: s_relationships));

        LinkSyntax.AssertBalanced(markdown);
        Assert.Equal(0, markdown.Count(static c => c == '*') % 2);
        Assert.True(markdown.Contains("*em", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_LIM_02_EveryItemCapPieceOfALinkIsAlsoBalanced()
    {
        // More link text items than the item cap holds: each run has its own style, so no two items merge.
        string runs = string.Concat(Enumerable.Range(0, 5000).Select(static i => R("x" + i.ToString(CultureInfo.InvariantCulture) + " ", i % 2 == 0 ? "<w:b/>" : string.Empty)));
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(Docx(P(Link("rId1", runs)), relationships: s_relationships));

        DocxMarkdown.Convert(stream, writer);

        LinkSyntax.AssertBalanced(Encoding.UTF8.GetString(writer.WrittenSpan));
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsLongLinksIntoCompleteLinksWithValidUtf8()
    {
        byte[] docx = LongLinkDocument();
        string full = Convert(docx);
        string notice = "> **[DocSight: output truncated at ";

        for (long limit = 0; limit <= full.Length + 80; limit++)
        {
            string output = Convert(docx, limit);

            Assert.True(Encoding.UTF8.GetByteCount(output) <= limit, $"limit {limit}");
            int noticeAt = output.IndexOf(notice, StringComparison.Ordinal);
            if (output.Length == 0)
            {
                continue;
            }

            if (noticeAt < 0)
            {
                Assert.Equal(full, output);
                continue;
            }

            string content = output[..noticeAt];
            LinkSyntax.AssertBalanced(content);
            if (content.Length > 0)
            {
                Assert.EndsWith("\n\n", content, StringComparison.Ordinal);
                Assert.StartsWith(content.TrimEnd('\n'), full, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void MD_DOC_06_CutInsideALongLinkEndsAfterACompletePieceNotInsideOne()
    {
        byte[] docx = LongLinkDocument();
        string full = Convert(docx);
        int firstLink = full.IndexOf("[one", StringComparison.Ordinal);
        int secondPiece = full.IndexOf("](" + Url + ")", firstLink, StringComparison.Ordinal) + Url.Length + 3;

        // A limit that leaves room for the first piece of the link, the blank line and the notice, but not the second piece.
        string output = Convert(docx, secondPiece + 60);

        Assert.Contains("\n\n> **[DocSight", output, StringComparison.Ordinal);
        List<string> destinations = LinkSyntax.AssertBalanced(output[..output.IndexOf("\n\n> **[DocSight", StringComparison.Ordinal)]);
        Assert.NotEmpty(destinations);
    }
}

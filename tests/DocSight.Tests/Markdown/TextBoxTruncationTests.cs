using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.Markdown.TruncationTests;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryHarness;

namespace DocSight.Tests.Markdown;

// MaxOutputBytes sweeps over documents whose text boxes split their anchor paragraphs (MD-DOC-06, MD-SPC-01). Every limit from 0 to the full
// size gives valid UTF-8 that is whole blocks of the full output, then the notice. The sweeps also check that the cuts reach the places that
// are special: inside a box, inside a nested box, right after the anchor text that a box wrote, and after a link that a box ended.
public sealed class TextBoxTruncationTests
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static byte[] Document(string body) => Docx(
        body,
        StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")),
        relationships: HyperlinkRelationships(("rId1", "https://example.com/a")));

    // The prefix of an output without its notice, for a cut that was made.
    private static string Content(byte[] bytes, long limit)
    {
        string text = s_strictUtf8.GetString(bytes);
        string notice = Notice(limit);
        return text.EndsWith(notice, StringComparison.Ordinal) ? text[..^notice.Length] : text;
    }

    // Sweeps every limit. Returns the distinct contents of the cut outputs.
    private static HashSet<string> Sweep(byte[] docx)
    {
        string full = Encoding.UTF8.GetString(Run(docx, long.MaxValue).Bytes);
        var cuts = new HashSet<string>(StringComparer.Ordinal);
        for (long limit = 0; limit <= Encoding.UTF8.GetByteCount(full) + 80; limit++)
        {
            (byte[] bytes, DocxMarkdownResult result) = Run(docx, limit);
            AssertCutAtFlushUnit(full, limit, bytes, result);
            Assert.Equal(limit < Encoding.UTF8.GetByteCount(full), result.IsTruncated);
            if (result.IsTruncated)
            {
                string content = Content(bytes, limit);
                AssertNoHalfWrittenConstruct(content, limit);
                cuts.Add(content);
            }
        }

        return cuts;
    }

    private static void AssertNoHalfWrittenConstruct(string content, long limit)
    {
        int emphasis = 0;
        for (int i = content.IndexOf("**", StringComparison.Ordinal); i >= 0; i = content.IndexOf("**", i + 2, StringComparison.Ordinal))
        {
            emphasis++;
        }

        Assert.True(emphasis % 2 == 0, $"limit {limit}: an emphasis marker is open in '{content}'");
        Assert.Equal(Count(content, "]("), Count(content, "["));
        Assert.Equal(Count(content, "]("), Count(content, ")"));
    }

    private static int Count(string text, string part)
    {
        int count = 0;
        for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    // Filler that makes each block longer than the notice, so that a cut can leave blocks and the notice together.
    private const string Pad = " lorem ipsum dolor sit amet consectetur";

    [Fact]
    public void MD_DOC_06_EveryLimitCutsWholeBlocksInsideBoxesAndNestedBoxesAndAfterTheAnchorSplit()
    {
        // A heading anchor with bold text, a box with a nested box, and the text of the anchor after both.
        string nested = P(R("MID" + Pad), Box(PT("DEEP" + Pad) + PT("DEEPER" + Pad)), R("TAIL" + Pad));
        string body = PWith("<w:pStyle w:val=\"Heading1\"/>", R("LEAD" + Pad, "<w:b/>"), Box(PT("ONE" + Pad) + nested + PT("TWO" + Pad)), R("AFTER" + Pad + Pad + Pad));

        HashSet<string> cuts = Sweep(Document(body));

        Assert.Contains(cuts, static c => c.Contains("LEAD", StringComparison.Ordinal) && !c.Contains("ONE", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("ONE", StringComparison.Ordinal) && !c.Contains("MID", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("MID", StringComparison.Ordinal) && !c.Contains("DEEP", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("DEEP ", StringComparison.Ordinal) && !c.Contains("DEEPER", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("DEEPER", StringComparison.Ordinal) && !c.Contains("TAIL", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("TAIL", StringComparison.Ordinal) && !c.Contains("TWO", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("TWO", StringComparison.Ordinal) && !c.Contains("AFTER", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsWholeBlocksWhenABoxEndsALinkAtTheSplit()
    {
        string body = P(Link("rId1", R("LINK" + Pad), Box(PT("INBOX" + Pad))), R("AFTERLINK" + Pad)) + PT("LAST" + Pad + Pad + Pad);

        HashSet<string> cuts = Sweep(Document(body));

        // The cut right after the anchor split has the link closed and nothing of the box.
        Assert.Contains(cuts, static c => c.Contains("[LINK", StringComparison.Ordinal) && c.Contains("](https://example.com/a)", StringComparison.Ordinal) && !c.Contains("INBOX", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("INBOX", StringComparison.Ordinal) && !c.Contains("AFTERLINK", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("AFTERLINK", StringComparison.Ordinal) && !c.Contains("LAST", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_DOC_06_EveryLimitCutsWholeBlocksWhenBoxesSitInAListItemAndATableCell()
    {
        string body = PWith(NumberingXml.NumPr(1, 0), R("ITEM" + Pad), Box(PT("BOXONE" + Pad) + Tbl.Table(Tbl.Row("a" + Pad, "b"))), R("MORE" + Pad))
            + Tbl.Table(Tbl.Tr(Tbl.Tc(P(R("CELL" + Pad), Box(PT("CELLBOX" + Pad)))), Tbl.Cell("x")))
            + PT("END" + Pad);
        byte[] docx = Docx(body, numbering: NumberingXml.BulletAndDecimal());

        HashSet<string> cuts = Sweep(docx);

        Assert.Contains(cuts, static c => c.Contains("- ITEM", StringComparison.Ordinal) && !c.Contains("BOXONE", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("BOXONE", StringComparison.Ordinal) && !c.Contains("MORE", StringComparison.Ordinal));
        Assert.Contains(cuts, static c => c.Contains("MORE", StringComparison.Ordinal) && !c.Contains("CELLBOX", StringComparison.Ordinal));
    }
}

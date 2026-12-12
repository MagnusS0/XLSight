using DocSight.Internal.Xml;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class NestingDepthTests
{
    // One level of nesting: a content control around a table whose single cell holds the next level.
    private const string Open = "<w:sdt><w:sdtContent><w:tbl><w:tr><w:tc>";
    private const string Close = "</w:tc></w:tr></w:tbl></w:sdtContent></w:sdt>";

    // The document and body elements take two levels, each nesting level takes five, and the paragraph, run and text take three.
    // 50 levels put the text element at the deepest level that the cap allows.
    private const int LevelsAtTheCap = (OoxmlReader.MaxElementDepth - 6) / 5;

    private static string Nested(int levels) =>
        string.Concat(Enumerable.Repeat(Open, levels)) + PT("deep") + string.Concat(Enumerable.Repeat(Close, levels));

    [Fact]
    public void Convert_OfContentControlsAndTablesNestedToTheDepthCap_KeepsTheText()
    {
        string markdown = Convert(Nested(LevelsAtTheCap));

        Assert.Equal("deep\n", markdown);
    }

    [Fact]
    public void Convert_OfContentControlsAndTablesNestedBeyondTheDepthCap_FailsWithLimitExceeded()
    {
        DocSightException ex = Assert.Throws<DocSightException>(() => Convert(Nested(LevelsAtTheCap + 1)));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
        Assert.Contains($"deeper than {OoxmlReader.MaxElementDepth} levels", ex.Message, StringComparison.Ordinal);
    }
}

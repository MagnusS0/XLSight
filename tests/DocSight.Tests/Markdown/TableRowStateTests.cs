using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Column placement, cut points and block form of tables at the buffer edges and in nested tables (MD-TBL-02, -03, -05, -08, MD-LIM-03).
public sealed class TableRowStateTests
{
    private const string HMergeRestart = "<w:hMerge w:val=\"restart\"/>";

    private static readonly string s_codeStyles = TestSupport.StyleXml.StylesPart(TestSupport.StyleXml.Style("Code", name: "Source Code"));

    // A one-cell layout table that holds the given cell content. Word ends a cell with a paragraph, so one follows a nested table.
    private static string Wrap(string content) => Table(Tr(Tc(content + "<w:p/>")));

    // ---- Code in a cell cut at the part size (MD-TBL-05, MD-DOC-03) ----

    public static TheoryData<string, int> WideCharacters => new()
    {
        { "é", 1 },
        { "é", 0 },
        { "€", 2 },
        { "€", 1 },
        { "€", 0 },
        { "\U0001F600", 3 },
        { "\U0001F600", 2 },
        { "\U0001F600", 1 },
        { "\U0001F600", 0 },
    };

    [Theory]
    [MemberData(nameof(WideCharacters))]
    public void MD_TBL_05_CellCodeLongerThanThePartSplitsOnACharacterBoundary(string character, int bytesBeforeCut)
    {
        // The character starts this many bytes before the end of the first part, so the part boundary falls inside it when bytesBeforeCut > 0.
        const int part = 64 * 1024;
        int prefix = part - bytesBeforeCut;
        string code = PWith("<w:pStyle w:val=\"Code\"/>", R(new string('a', prefix) + character));
        byte[] docx = Docx(Table(Tr(Tc(code), Cell("B"))), s_codeStyles);

        string markdown = ConvertStrict(docx, limits: null);

        Assert.Contains(character, markdown, StringComparison.Ordinal);
        Assert.Equal(prefix, markdown.Count(static c => c == 'a'));
    }
}

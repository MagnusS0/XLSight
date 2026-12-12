using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryHarness;

namespace DocSight.Tests.Markdown;

// Links and check boxes inside a text box that is not shown must write nothing (MD-SPC-01 rule 6, MD-DOC-05).
public sealed class SuppressedStoryTests
{
    private const string Secret = "https://secret.example/leak";

    private static string LegacyCheckbox =>
        "<w:r><w:fldChar w:fldCharType=\"begin\"><w:ffData><w:checkBox><w:default w:val=\"1\"/></w:checkBox></w:ffData></w:fldChar></w:r>"
        + "<w:r><w:instrText>FORMCHECKBOX</w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    private static string ControlCheckbox => Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒"));

    public static TheoryData<string> SuppressedContent => new()
    {
        { P(Link("rId1", R("label"))) },
        { P(Link("rId1", R("label", "<w:vanish/>"))) },
        { P(Field("HYPERLINK \"" + Secret + "\"", R("label"))) },
        { P(LegacyCheckbox + R("item")) },
        { P(ControlCheckbox + R("item")) },
        { P(Link("rId1", R("label")) + LegacyCheckbox + ControlCheckbox) },
    };

    [Theory]
    [MemberData(nameof(SuppressedContent))]
    public void MD_SPC_01_HyperlinkAndCheckboxInAHiddenTextBoxWriteNothing(string boxBlocks)
    {
        string markdown = ConvertWithLinks(P(R("before "), HiddenBox(boxBlocks), R("after")), Secret);

        Assert.Equal("before after\n", markdown);
    }

    [Fact]
    public void MD_SPC_01_HyperlinkAndCheckboxInATextBoxInADeletedRowWriteNothing()
    {
        string row = "<w:tr><w:trPr><w:del w:id=\"1\" w:author=\"a\"/></w:trPr><w:tc>"
            + P(Box(P(Link("rId1", R("label")) + LegacyCheckbox + ControlCheckbox))) + "</w:tc></w:tr>";

        string markdown = ConvertWithLinks("<w:tbl><w:tr><w:tc>" + PT("keep") + "</w:tc></w:tr>" + row + "</w:tbl>", Secret);

        Assert.DoesNotContain("secret", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("[", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_01_FieldInAHiddenTextBoxKeepsTheFieldsAfterTheBoxCorrect()
    {
        string body = P(HiddenBox(P(Field("HYPERLINK \"" + Secret + "\"", R("label")) + LegacyCheckbox)), Field("HYPERLINK \"https://ok.example\"", R("shown")));

        Assert.Equal("[shown](https://ok.example)\n", ConvertWithLinks(body, Secret));
    }
}

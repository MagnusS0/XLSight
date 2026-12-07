using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class ContentControlTests
{
    private static string CheckboxProperties(string state) =>
        $"<w14:checkbox><w14:checked w14:val=\"{state}\"/><w14:checkedState w14:val=\"2612\" w14:font=\"MS Gothic\"/><w14:uncheckedState w14:val=\"2610\" w14:font=\"MS Gothic\"/></w14:checkbox>";

    private static string Checkbox(string state, string glyph) => Sdt(CheckboxProperties(state), R(glyph));

    private static string LegacyCheckbox(string properties) =>
        "<w:r><w:fldChar w:fldCharType=\"begin\"><w:ffData><w:name w:val=\"Check1\"/><w:enabled/><w:checkBox>" + properties + "</w:checkBox></w:ffData></w:fldChar></w:r>"
        + FldInstr(" FORMCHECKBOX ") + FldSeparate + FldEnd;

    [Fact]
    public void MD_SPC_02_ContentControlIsTransparentAtInlineLevel()
    {
        Assert.Equal("a middle z\n", Convert(P(R("a "), Sdt("<w:alias w:val=\"x\"/><w:tag w:val=\"t\"/>", R("middle")), R(" z"))));
    }

    [Fact]
    public void MD_SPC_02_ContentControlIsTransparentAtBlockLevel()
    {
        Assert.Equal("one\n\ntwo\n", Convert(Sdt("<w:alias w:val=\"x\"/>", PT("one") + PT("two"))));
    }

    [Fact]
    public void MD_SPC_02_ContentControlIsTransparentAtCellLevel()
    {
        string table = "<w:tbl><w:tr>" + Sdt(string.Empty, "<w:tc>" + PT("cell") + "</w:tc>") + "</w:tr></w:tbl>";

        Assert.Equal("cell\n", Convert(table));
    }

    [Fact]
    public void MD_SPC_02_RowLevelContentControlKeepsItsRows()
    {
        string table = "<w:tbl>" + Sdt(string.Empty, "<w:tr><w:tc>" + PT("row one") + "</w:tc></w:tr><w:tr><w:tc>" + PT("row two") + "</w:tc></w:tr>") + "</w:tbl>";

        Assert.Equal("| row one |\n| --- |\n| row two |\n", Convert(table));
    }

    [Fact]
    public void MD_SPC_02_InlinePlaceholderControlKeepsItsText()
    {
        string body = P(R("Name: "), Sdt("<w:showingPlcHdr/>", R("Click here to enter text."))) + PT("next");

        Assert.Equal("Name: Click here to enter text.\n\nnext\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_02_BlockPlaceholderControlKeepsItsParagraph()
    {
        Assert.Equal("Choose an item.\n\nafter\n", Convert(Sdt("<w:showingPlcHdr/>", PT("Choose an item.")) + PT("after")));
    }

    [Fact]
    public void MD_SPC_02_CellPlaceholderControlKeepsItsText()
    {
        string table = "<w:tbl><w:tr>" + Sdt("<w:showingPlcHdr/>", "<w:tc>" + PT("Pick a date.") + "</w:tc>") + "</w:tr></w:tbl>";

        Assert.Equal("Pick a date.\n", Convert(table));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderControlKeepsTheFormattingOfItsRuns()
    {
        Assert.Equal("a **hint** b\n", Convert(P(R("a "), Sdt("<w:showingPlcHdr/>", R("hint", "<w:b/>")), R(" b"))));
    }

    [Theory]
    [InlineData("<w:showingPlcHdr w:val=\"0\"/>")]
    [InlineData("<w:alias w:val=\"x\"/>")]
    public void MD_SPC_02_FilledInControlKeepsItsContent(string properties)
    {
        Assert.Equal("kept\n", Convert(P(Sdt(properties, R("kept")))));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderControlIsNotReportedInTheSidecar()
    {
        (_, string[] sidecar) = ConvertWithDeviations(P(R("Name "), Sdt("<w:showingPlcHdr/>", R("Click here"))));

        Assert.Empty(sidecar);
    }

    [Theory]
    [InlineData("1", "[x] Terms accepted")]
    [InlineData("true", "[x] Terms accepted")]
    [InlineData("0", "[ ] Terms accepted")]
    public void MD_SPC_03_CheckboxContentControlWritesItsStateAndNotItsGlyph(string state, string expected)
    {
        string markdown = Convert(P(Checkbox(state, "☒"), R(" Terms accepted")));

        Assert.Equal(expected + "\n", markdown);
    }

    [Fact]
    public void MD_SPC_03_CheckboxWithoutCheckedElementIsUnchecked()
    {
        string body = P(Sdt("<w14:checkbox/>", R("☐")), R("Option"));

        Assert.Equal("[ ] Option\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_03_CheckboxFollowedByTextWithoutASpaceGetsOne()
    {
        Assert.Equal("[x] Done\n", Convert(P(Checkbox("1", "☒"), R("Done"))));
    }

    [Fact]
    public void MD_SPC_03_CheckboxAloneInAParagraphHasNoTrailingSpace()
    {
        Assert.Equal("[x]\n", Convert(P(Checkbox("1", "☒"))));
    }

    [Fact]
    public void MD_SPC_03_CheckboxWithBlockLevelContentWritesItsStateInTheFirstParagraph()
    {
        string body = Sdt(CheckboxProperties("1"), P(R("☒")));

        Assert.Equal("[x]\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_03_CheckboxStateInTheSidecarReplacesTheGlyph()
    {
        (_, string[] sidecar) = ConvertWithDeviations(P(Checkbox("1", "☒"), R(" Yes")));

        Assert.Contains(sidecar, static line => line.Contains("replaced-text", StringComparison.Ordinal) && line.Contains("\"with\":\"[x]\"", StringComparison.Ordinal) && line.Contains('☒'));
    }

    [Theory]
    [InlineData("<w:default w:val=\"1\"/>", "[x] Pick")]
    [InlineData("<w:default w:val=\"0\"/>", "[ ] Pick")]
    [InlineData("<w:default w:val=\"0\"/><w:checked/>", "[x] Pick")]
    [InlineData("<w:default w:val=\"1\"/><w:checked w:val=\"0\"/>", "[ ] Pick")]
    [InlineData("", "[ ] Pick")]
    public void MD_SPC_03_LegacyCheckboxUsesCheckedAndFallsBackToDefault(string properties, string expected)
    {
        Assert.Equal(expected + "\n", Convert(P(LegacyCheckbox(properties), R(" Pick"))));
    }

    [Fact]
    public void MD_SPC_03_LegacyCheckboxIsReportedAsAddedTextInTheSidecar()
    {
        (_, string[] sidecar) = ConvertWithDeviations(P(LegacyCheckbox("<w:default w:val=\"1\"/>"), R(" Pick")));

        Assert.Contains(sidecar, static line => line.Contains("added-text", StringComparison.Ordinal) && line.Contains("[x]", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_06_SmartTagAndCustomXmlAreTransparent()
    {
        string body = P(R("a "), "<w:smartTag w:uri=\"u\" w:element=\"place\">" + R("b ") + "</w:smartTag>", "<w:customXml w:uri=\"u\" w:element=\"x\">" + R("c") + "</w:customXml>")
            + "<w:customXml w:uri=\"u\" w:element=\"block\">" + PT("block text") + "</w:customXml>";

        Assert.Equal("a b c\n\nblock text\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_06_BidirectionalWrappersAreTransparent()
    {
        string body = P("<w:bdo w:val=\"rtl\">" + R("x") + "</w:bdo>", "<w:dir w:val=\"ltr\">" + R("y") + "</w:dir>");

        Assert.Equal("xy\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_06_RubyKeepsTheBaseTextAndDropsTheGuideText()
    {
        string ruby = "<w:r><w:ruby><w:rubyPr><w:rubyAlign w:val=\"center\"/></w:rubyPr><w:rt>" + R("kan") + "</w:rt><w:rubyBase>" + R("漢") + "</w:rubyBase></w:ruby></w:r>";

        Assert.Equal("a漢b\n", Convert(P(R("a"), ruby, R("b"))));
    }

    [Fact]
    public void MD_SPC_06_RubyBaseTextIsReportedAsTextThatAnydocDrops()
    {
        string ruby = "<w:r><w:ruby><w:rt>" + R("kan") + "</w:rt><w:rubyBase>" + R("漢") + "</w:rubyBase></w:ruby></w:r>";

        (_, string[] deviations) = ConvertWithDeviations(P(R("see "), ruby, R(" here")));

        Assert.Equal(["""{"rule":"MD-SPC-06","kind":"added-text","text":"漢"}"""], deviations);
    }
}

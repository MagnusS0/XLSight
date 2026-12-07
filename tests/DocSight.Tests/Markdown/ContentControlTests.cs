using DocSight.Tests.TestSupport;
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

    private const string Open = "<!-- placeholder -->";
    private const string Close = "<!-- /placeholder -->";

    [Fact]
    public void MD_SPC_02_InlinePlaceholderControlIsMarkedAroundItsText()
    {
        string body = P(R("Name: "), Sdt("<w:showingPlcHdr/>", R("Click here to enter text."))) + PT("next");

        Assert.Equal($"Name: {Open}Click here to enter text.{Close}\n\nnext\n", Convert(body));
    }

    [Fact]
    public void MD_SPC_02_BlockPlaceholderControlMarksEachOfItsParagraphs()
    {
        string markdown = Convert(Sdt("<w:showingPlcHdr/>", PT("Choose an item.") + PT("Or this one.")) + PT("after"));

        Assert.Equal($"{Open}\nChoose an item.{Close}\n\n{Open}\nOr this one.{Close}\n\nafter\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_BlockPlaceholderControlSkipsParagraphsWithoutVisibleText()
    {
        string markdown = Convert(Sdt("<w:showingPlcHdr/>", PT("Choose.") + PT("   ") + PT("Again.")));

        Assert.Equal($"{Open}\nChoose.{Close}\n\n{Open}\nAgain.{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderInATableThatHasOneCellIsAParagraphWithTheOwnLineMarker()
    {
        string table = "<w:tbl><w:tr>" + Sdt("<w:showingPlcHdr/>", "<w:tc>" + PT("Pick a date.") + "</w:tc>") + "</w:tr></w:tbl>";

        Assert.Equal($"{Open}\nPick a date.{Close}\n", Convert(table));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderInATableCellKeepsTheRowSyntax()
    {
        string table = "<w:tbl><w:tr><w:tc>" + PT("Field") + "</w:tc><w:tc>" + P(Sdt("<w:showingPlcHdr/>", R("Pick a date."))) + "</w:tc></w:tr><w:tr><w:tc>" + PT("a") + "</w:tc><w:tc>" + PT("b") + "</w:tc></w:tr></w:tbl>";

        Assert.Equal($"| Field | {Open}Pick a date.{Close} |\n| --- | --- |\n| a | b |\n", Convert(table));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderMarkersStayOutsideTheEmphasisOfItsRuns()
    {
        string markdown = Convert(P(R("a "), Sdt("<w:showingPlcHdr/>", R("hint", "<w:b/>")), R(" b")));

        Assert.Equal($"a {Open}**hint**{Close} b\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderWithMixedFormattingKeepsEveryRunInsideOnePair()
    {
        string markdown = Convert(P(Sdt("<w:showingPlcHdr/>", R("Click ", "<w:i/>") + R("here", "<w:b/>") + R(" now"))));

        Assert.Equal($"{Open}\n*Click* **here** now{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderEmphasisThatEndsInPunctuationIsRepairedLikeOtherText()
    {
        string markdown = Convert(P(Sdt("<w:showingPlcHdr/>", R("(hint)", "<w:b/>")), R("text")));

        Assert.Equal($"{Open}\n**(hint**){Close}text\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderPairDoesNotSpanATextBox()
    {
        string markdown = Convert(P(Sdt("<w:showingPlcHdr/>", R("before ") + StoryHarness.Box(PT("inside")) + R(" after"))));

        Assert.Equal($"{Open}\nbefore {Close}\n\n{Open}\ninside{Close}\n\n{Open}\nafter{Close}\n", markdown);
    }

    private const string Break = "<w:r><w:br/></w:r>";
    private static readonly string s_placeholderProperties = "<w:showingPlcHdr/>";

    [Fact]
    public void MD_SPC_02_PlaceholderThatStartsAParagraphGetsItsStartMarkerOnALineOfItsOwn()
    {
        string markdown = Convert(P(Sdt(s_placeholderProperties, R("Insert Project/Site Name"))));

        Assert.Equal($"{Open}\nInsert Project/Site Name{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderThatStartsAListItemKeepsItsLineInsideTheItem()
    {
        string item = PWith(NumberingXml.NumPr(2, 0), Sdt(s_placeholderProperties, R("Pick one")));

        string markdown = Md.Convert(item + PWith(NumberingXml.NumPr(2, 0), R("next")), numbering: NumberingXml.BulletAndDecimal());

        Assert.Equal($"1. {Open}\n   Pick one{Close}\n2. next\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderThatStartsABulletItemIsIndentedByTheMarkerWidth()
    {
        string item = PWith(NumberingXml.NumPr(1, 0), Sdt(s_placeholderProperties, R("Pick one")));

        Assert.Equal($"- {Open}\n  Pick one{Close}\n", Md.Convert(item, numbering: NumberingXml.BulletAndDecimal()));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderThatStartsAQuoteLineGetsTheQuotePrefixOnBothLines()
    {
        string markdown = Md.Convert(PWith(QuoteTests.UseQuote, Sdt(s_placeholderProperties, R("Quoted hint"))), QuoteTests.s_styles);

        Assert.Equal($"> {Open}\n> Quoted hint{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderAfterAHardBreakGoesBeforeTheBreakSoTheBreakStaysAHardBreak()
    {
        string markdown = Convert(P(R("Name"), Break, Sdt(s_placeholderProperties, R("Enter name"))));

        Assert.Equal($"Name{Open}\\\nEnter name{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderAfterAHardBreakInAListItemAndInAQuoteGoesBeforeTheBreak()
    {
        string item = PWith(NumberingXml.NumPr(1, 0), R("a"), Break, Sdt(s_placeholderProperties, R("b")));
        string quote = PWith(QuoteTests.UseQuote, R("a"), Break, Sdt(s_placeholderProperties, R("b")));

        Assert.Equal($"- a{Open}\\\n  b{Close}\n", Md.Convert(item, numbering: NumberingXml.BulletAndDecimal()));
        Assert.Equal($"> a{Open}\\\n> b{Close}\n", Md.Convert(quote, QuoteTests.s_styles));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderAfterAHardBreakAndWhiteSpaceGoesBeforeTheBreak()
    {
        string markdown = Convert(P(R("Name"), Break, R(" "), Sdt(s_placeholderProperties, R("Enter name"))));

        Assert.Equal($"Name{Open}\\\nEnter name{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderInTheMiddleOfALineStaysInline()
    {
        Assert.Equal($"Name: {Open}Enter{Close}\n", Convert(P(R("Name: "), Sdt(s_placeholderProperties, R("Enter")))));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderAfterWhiteSpaceThatStartsAParagraphGetsItsStartMarkerOnALineOfItsOwn()
    {
        Assert.Equal($"{Open}\nEnter{Close}\n", Convert(P(R("  "), Sdt(s_placeholderProperties, R("Enter")))));
    }

    [Fact]
    public void MD_SPC_02_BoldPlaceholderAtTheStartOfALineKeepsItsEmphasisOnTheTextLine()
    {
        string markdown = Convert(P(Sdt(s_placeholderProperties, R("Bold hint", "<w:b/>"))));

        Assert.Equal($"{Open}\n**Bold hint**{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_BackslashEscapeOnTheTextLineOfAPlaceholderIsKept()
    {
        Assert.Equal($"{Open}\n1\\. Name{Close}\n", Convert(P(Sdt(s_placeholderProperties, R("1. Name")))));
    }

    [Fact]
    public void MD_SPC_02_MarkerAtTheStartOfALineDoesNotChangeTheEscapingOfTheText()
    {
        string markdown = Convert(P(Sdt("<w:showingPlcHdr/>", R("1. Name"))));

        Assert.Equal($"{Open}\n1\\. Name{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderInACodeBlockGetsNoMarker()
    {
        string markdown = Convert(PWith(CodeTests.UseCode, Sdt("<w:showingPlcHdr/>", R("code hint"))), CodeTests.s_styles);

        Assert.Equal("```\ncode hint\n```\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderWithoutVisibleTextGetsNoMarker()
    {
        Assert.Equal("a\n", Convert(P(R("a")) + P(Sdt("<w:showingPlcHdr/>", R("  "))) + P(Sdt("<w:showingPlcHdr/>", string.Empty))));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderInALinkIsMarkedBesideTheLink()
    {
        string markdown = ConvertWithLinks(P(Sdt("<w:showingPlcHdr/>", Link("rId1", R("site")))), "https://example.com");

        Assert.Equal($"{Open}\n[site](https://example.com){Close}\n", markdown);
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
        string glyph = expected.StartsWith("[x]", StringComparison.Ordinal) ? "☒" : "☐";

        string markdown = Convert(P(Checkbox(state, glyph), R(" Terms accepted")));

        Assert.Equal(expected + "\n", markdown);
    }

    [Fact]
    public void MD_SPC_03_CheckedStateWithUncheckedGlyphWritesUnchecked()
    {
        Assert.Equal("[ ] Charity\n", Convert(P(Checkbox("1", "☐"), R(" Charity"))));
    }

    [Fact]
    public void MD_SPC_03_UncheckedStateWithCheckedGlyphWritesChecked()
    {
        Assert.Equal("[x] Charity\n", Convert(P(Checkbox("0", "☒"), R(" Charity"))));
    }

    [Fact]
    public void MD_SPC_03_CheckboxWithBlockLevelContentFollowsItsGlyph()
    {
        Assert.Equal("[ ]\n", Convert(Sdt(CheckboxProperties("1"), P(R("☐")))));
    }

    [Fact]
    public void MD_SPC_03_DeclaredStateSymbolsDecideTheState()
    {
        string properties = "<w14:checkbox><w14:checked w14:val=\"0\"/><w14:checkedState w14:val=\"2713\" w14:font=\"Segoe UI Symbol\"/><w14:uncheckedState w14:val=\"2717\" w14:font=\"Segoe UI Symbol\"/></w14:checkbox>";

        Assert.Equal("[x] Yes\n", Convert(P(Sdt(properties, R("✓")), R(" Yes"))));
        Assert.Equal("[ ] No\n", Convert(P(Sdt(properties.Replace("w14:val=\"0\"", "w14:val=\"1\"", StringComparison.Ordinal), R("✗")), R(" No"))));
    }

    [Fact]
    public void MD_SPC_03_GlyphOfASymbolElementDecidesTheState()
    {
        string properties = "<w14:checkbox><w14:checked w14:val=\"0\"/><w14:checkedState w14:val=\"2611\" w14:font=\"Wingdings\"/></w14:checkbox>";
        string symbol = "<w:r><w:sym w:font=\"Wingdings\" w:char=\"F0FE\"/></w:r>";

        Assert.Equal("[x] Yes\n", Convert(P(Sdt(properties, symbol), R(" Yes"))));
    }

    [Theory]
    [InlineData("1", "x", "[x]")]
    [InlineData("0", "x", "[ ]")]
    [InlineData("1", "☐☐", "[x]")]
    [InlineData("0", "☒☒", "[ ]")]
    [InlineData("1", "✓", "[x]")]
    public void MD_SPC_03_ContentThatMatchesNoStateKeepsTheCheckedElement(string state, string content, string expected)
    {
        Assert.Equal(expected + " Opt\n", Convert(P(Checkbox(state, content), R(" Opt"))));
    }

    [Theory]
    [InlineData("1", "[x]")]
    [InlineData("0", "[ ]")]
    public void MD_SPC_03_CheckboxWithoutContentKeepsTheCheckedElement(string state, string expected)
    {
        Assert.Equal(expected + " Opt\n", Convert(P(Sdt(CheckboxProperties(state), string.Empty), R(" Opt"))));
    }

    [Fact]
    public void MD_SPC_03_CheckboxWithoutDeclaredStatesUsesTheDefaultSymbols()
    {
        Assert.Equal("[ ] Opt\n", Convert(P(Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☐")), R(" Opt"))));
    }

    [Fact]
    public void MD_SPC_03_LegacyCheckboxIgnoresGlyphText()
    {
        Assert.Equal("[x] ☐ Pick\n", Convert(P(LegacyCheckbox("<w:checked/>"), R("☐ Pick"))));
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

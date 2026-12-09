using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class ContentControlTests
{
    private static string CheckboxProperties(string state) =>
        $"<w14:checkbox><w14:checked w14:val=\"{state}\"/><w14:checkedState w14:val=\"2612\" w14:font=\"MS Gothic\"/><w14:uncheckedState w14:val=\"2610\" w14:font=\"MS Gothic\"/></w14:checkbox>";

    private static string Checkbox(string state, string glyph) => Sdt(CheckboxProperties(state), R(glyph));

    // Declares a check mark and a cross of Segoe UI Symbol as the checked and the unchecked symbols.
    private static string DeclaredStates(string state) =>
        $"<w14:checkbox><w14:checked w14:val=\"{state}\"/><w14:checkedState w14:val=\"2713\" w14:font=\"Segoe UI Symbol\"/><w14:uncheckedState w14:val=\"2717\" w14:font=\"Segoe UI Symbol\"/></w14:checkbox>";

    private static string LegacyCheckbox(string properties) =>
        "<w:r><w:fldChar w:fldCharType=\"begin\"><w:ffData><w:name w:val=\"Check1\"/><w:enabled/><w:checkBox>" + properties + "</w:checkBox></w:ffData></w:fldChar></w:r>"
        + FldInstr(" FORMCHECKBOX ") + FldSeparate + FldEnd;

    public static TheoryData<string, string> TransparentCases => new()
    {
        // At inline level.
        { P(R("a "), Sdt("<w:alias w:val=\"x\"/><w:tag w:val=\"t\"/>", R("middle")), R(" z")), "a middle z\n" },
        // At block level.
        { Sdt("<w:alias w:val=\"x\"/>", PT("one") + PT("two")), "one\n\ntwo\n" },
        // At cell level.
        { "<w:tbl><w:tr>" + Sdt(string.Empty, "<w:tc>" + PT("cell") + "</w:tc>") + "</w:tr></w:tbl>", "cell\n" },
        // A row-level content control keeps its rows.
        { "<w:tbl>" + Sdt(string.Empty, "<w:tr><w:tc>" + PT("row one") + "</w:tc></w:tr><w:tr><w:tc>" + PT("row two") + "</w:tc></w:tr>") + "</w:tbl>", "| row one |\n| --- |\n| row two |\n" },
    };

    [Theory]
    [MemberData(nameof(TransparentCases))]
    public void MD_SPC_02_ContentControlIsTransparent(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    private const string Open = "<!-- placeholder -->";
    private const string Close = "<!-- /placeholder -->";
    private const string Break = "<w:r><w:br/></w:r>";
    private const string PlaceholderProperties = "<w:showingPlcHdr/>";

    public static TheoryData<string, string> PlaceholderCases => new()
    {
        // An inline placeholder control is marked around its text.
        { P(R("Name: "), Sdt(PlaceholderProperties, R("Click here to enter text."))) + PT("next"), $"Name: {Open}Click here to enter text.{Close}\n\nnext\n" },
        // A block placeholder control marks each of its paragraphs.
        { Sdt(PlaceholderProperties, PT("Choose an item.") + PT("Or this one.")) + PT("after"), $"{Open}\nChoose an item.{Close}\n\n{Open}\nOr this one.{Close}\n\nafter\n" },
        // A block placeholder control skips paragraphs without visible text.
        { Sdt(PlaceholderProperties, PT("Choose.") + PT("   ") + PT("Again.")), $"{Open}\nChoose.{Close}\n\n{Open}\nAgain.{Close}\n" },
        // A placeholder in a table that has one cell is a paragraph with the own-line marker.
        { "<w:tbl><w:tr>" + Sdt(PlaceholderProperties, "<w:tc>" + PT("Pick a date.") + "</w:tc>") + "</w:tr></w:tbl>", $"{Open}\nPick a date.{Close}\n" },
        // A placeholder in a table cell keeps the row syntax.
        {
            "<w:tbl><w:tr><w:tc>" + PT("Field") + "</w:tc><w:tc>" + P(Sdt(PlaceholderProperties, R("Pick a date."))) + "</w:tc></w:tr><w:tr><w:tc>" + PT("a") + "</w:tc><w:tc>" + PT("b") + "</w:tc></w:tr></w:tbl>",
            $"| Field | {Open}Pick a date.{Close} |\n| --- | --- |\n| a | b |\n"
        },
        // The placeholder markers stay outside the emphasis of its runs.
        { P(R("a "), Sdt(PlaceholderProperties, R("hint", "<w:b/>")), R(" b")), $"a {Open}**hint**{Close} b\n" },
        // A placeholder with mixed formatting keeps every run inside one pair.
        { P(Sdt(PlaceholderProperties, R("Click ", "<w:i/>") + R("here", "<w:b/>") + R(" now"))), $"{Open}\n*Click* **here** now{Close}\n" },
        // Placeholder emphasis that ends in punctuation is repaired like other text.
        { P(Sdt(PlaceholderProperties, R("(hint)", "<w:b/>")), R("text")), $"{Open}\n**(hint**){Close}text\n" },
        // A placeholder pair does not span a text box.
        { P(Sdt(PlaceholderProperties, R("before ") + StoryHarness.Box(PT("inside")) + R(" after"))), $"{Open}\nbefore {Close}\n\n{Open}\ninside{Close}\n\n{Open}\nafter{Close}\n" },
        // A placeholder that starts a paragraph gets its start marker on a line of its own.
        { P(Sdt(PlaceholderProperties, R("Insert Project/Site Name"))), $"{Open}\nInsert Project/Site Name{Close}\n" },
        // A placeholder after a hard break goes before the break, so the break stays a hard break.
        { P(R("Name"), Break, Sdt(PlaceholderProperties, R("Enter name"))), $"Name{Open}\\\nEnter name{Close}\n" },
        // A placeholder after a hard break and white space goes before the break.
        { P(R("Name"), Break, R(" "), Sdt(PlaceholderProperties, R("Enter name"))), $"Name{Open}\\\nEnter name{Close}\n" },
        // A placeholder in the middle of a line stays inline.
        { P(R("Name: "), Sdt(PlaceholderProperties, R("Enter"))), $"Name: {Open}Enter{Close}\n" },
        // A placeholder after white space that starts a paragraph gets its start marker on a line of its own.
        { P(R("  "), Sdt(PlaceholderProperties, R("Enter"))), $"{Open}\nEnter{Close}\n" },
        // A bold placeholder at the start of a line keeps its emphasis on the text line.
        { P(Sdt(PlaceholderProperties, R("Bold hint", "<w:b/>"))), $"{Open}\n**Bold hint**{Close}\n" },
        // A backslash escape on the text line of a placeholder is kept: the marker does not change the escaping of the text.
        { P(Sdt(PlaceholderProperties, R("1. Name"))), $"{Open}\n1\\. Name{Close}\n" },
        // A placeholder without visible text gets no marker.
        { P(R("a")) + P(Sdt(PlaceholderProperties, R("  "))) + P(Sdt(PlaceholderProperties, string.Empty)), "a\n" },
    };

    [Theory]
    [MemberData(nameof(PlaceholderCases))]
    public void MD_SPC_02_PlaceholderControlIsMarkedAroundItsVisibleText(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderThatStartsAListItemKeepsItsLineInsideTheItem()
    {
        string item = PWith(NumberingXml.NumPr(2, 0), Sdt(PlaceholderProperties, R("Pick one")));

        string markdown = Md.Convert(item + PWith(NumberingXml.NumPr(2, 0), R("next")), numbering: NumberingXml.BulletAndDecimal());

        Assert.Equal($"1. {Open}\n   Pick one{Close}\n2. next\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderThatStartsABulletItemIsIndentedByTheMarkerWidth()
    {
        string item = PWith(NumberingXml.NumPr(1, 0), Sdt(PlaceholderProperties, R("Pick one")));

        Assert.Equal($"- {Open}\n  Pick one{Close}\n", Md.Convert(item, numbering: NumberingXml.BulletAndDecimal()));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderThatStartsAQuoteLineGetsTheQuotePrefixOnBothLines()
    {
        string markdown = Md.Convert(PWith(QuoteTests.UseQuote, Sdt(PlaceholderProperties, R("Quoted hint"))), QuoteTests.s_styles);

        Assert.Equal($"> {Open}\n> Quoted hint{Close}\n", markdown);
    }

    [Fact]
    public void MD_SPC_02_PlaceholderAfterAHardBreakInAListItemAndInAQuoteGoesBeforeTheBreak()
    {
        string item = PWith(NumberingXml.NumPr(1, 0), R("a"), Break, Sdt(PlaceholderProperties, R("b")));
        string quote = PWith(QuoteTests.UseQuote, R("a"), Break, Sdt(PlaceholderProperties, R("b")));

        Assert.Equal($"- a{Open}\\\n  b{Close}\n", Md.Convert(item, numbering: NumberingXml.BulletAndDecimal()));
        Assert.Equal($"> a{Open}\\\n> b{Close}\n", Md.Convert(quote, QuoteTests.s_styles));
    }

    [Fact]
    public void MD_SPC_02_PlaceholderInACodeBlockGetsNoMarker()
    {
        string markdown = Convert(PWith(CodeTests.UseCode, Sdt("<w:showingPlcHdr/>", R("code hint"))), CodeTests.s_styles);

        Assert.Equal("```\ncode hint\n```\n", markdown);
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

    public static TheoryData<string, string> CheckboxStateCases => new()
    {
        // A checked state with an unchecked glyph writes unchecked.
        { P(Checkbox("1", "☐"), R(" Charity")), "[ ] Charity\n" },
        // An unchecked state with a checked glyph writes checked.
        { P(Checkbox("0", "☒"), R(" Charity")), "[x] Charity\n" },
        // A checkbox with block-level content follows its glyph and writes its state in the first paragraph.
        { Sdt(CheckboxProperties("1"), P(R("☐"))), "[ ]\n" },
        { Sdt(CheckboxProperties("1"), P(R("☒"))), "[x]\n" },
        // The declared state symbols decide the state.
        { P(Sdt(DeclaredStates("0"), R("✓")), R(" Yes")), "[x] Yes\n" },
        { P(Sdt(DeclaredStates("1"), R("✗")), R(" No")), "[ ] No\n" },
        // The glyph of a symbol element decides the state.
        {
            P(Sdt("<w14:checkbox><w14:checked w14:val=\"0\"/><w14:checkedState w14:val=\"2611\" w14:font=\"Wingdings\"/></w14:checkbox>", "<w:r><w:sym w:font=\"Wingdings\" w:char=\"F0FE\"/></w:r>"), R(" Yes")),
            "[x] Yes\n"
        },
        // A checkbox without declared states uses the default symbols.
        { P(Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☐")), R(" Opt")), "[ ] Opt\n" },
        // A legacy checkbox ignores glyph text.
        { P(LegacyCheckbox("<w:checked/>"), R("☐ Pick")), "[x] ☐ Pick\n" },
        // A checkbox without a checked element is unchecked.
        { P(Sdt("<w14:checkbox/>", R("☐")), R("Option")), "[ ] Option\n" },
        // A checkbox followed by text without a space gets one.
        { P(Checkbox("1", "☒"), R("Done")), "[x] Done\n" },
        // A checkbox alone in a paragraph has no trailing space.
        { P(Checkbox("1", "☒")), "[x]\n" },
    };

    [Theory]
    [MemberData(nameof(CheckboxStateCases))]
    public void MD_SPC_03_CheckboxWritesTheStateThatItsGlyphOrCheckedElementShows(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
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

    public static TheoryData<string, string> TransparentWrapperCases => new()
    {
        // Smart tags and custom XML are transparent.
        {
            P(R("a "), "<w:smartTag w:uri=\"u\" w:element=\"place\">" + R("b ") + "</w:smartTag>", "<w:customXml w:uri=\"u\" w:element=\"x\">" + R("c") + "</w:customXml>")
                + "<w:customXml w:uri=\"u\" w:element=\"block\">" + PT("block text") + "</w:customXml>",
            "a b c\n\nblock text\n"
        },
        // Bidirectional wrappers are transparent.
        { P("<w:bdo w:val=\"rtl\">" + R("x") + "</w:bdo>", "<w:dir w:val=\"ltr\">" + R("y") + "</w:dir>"), "xy\n" },
        // Ruby keeps the base text and drops the guide text.
        { P(R("a"), "<w:r><w:ruby><w:rubyPr><w:rubyAlign w:val=\"center\"/></w:rubyPr><w:rt>" + R("kan") + "</w:rt><w:rubyBase>" + R("漢") + "</w:rubyBase></w:ruby></w:r>", R("b")), "a漢b\n" },
    };

    [Theory]
    [MemberData(nameof(TransparentWrapperCases))]
    public void MD_SPC_06_WrapperElementsAreTransparent(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_SPC_06_RubyBaseTextIsReportedAsTextThatAnydocDrops()
    {
        string ruby = "<w:r><w:ruby><w:rt>" + R("kan") + "</w:rt><w:rubyBase>" + R("漢") + "</w:rubyBase></w:ruby></w:r>";

        (_, string[] deviations) = ConvertWithDeviations(P(R("see "), ruby, R(" here")));

        Assert.Equal(["""{"rule":"MD-SPC-06","kind":"added-text","text":"漢"}"""], deviations);
    }
}

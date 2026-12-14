using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class SlideHeadingTests
{
    private static string Markdown(DeckBuilder deck, PptxMarkdownOptions? options = null) => TestSupport.Convert.ToHeadings(deck, options);

    [Fact]
    public void PS_SLD_01_HeadingHasTheSlideNumberAndTheTitle()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("Quarterly revenue") + Pml.Body("Up"));

        Assert.Equal("# Slide 1: Quarterly revenue\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_01_SlideWithoutTitleHasTheNumberOnly()
    {
        var deck = new DeckBuilder().Slide(Pml.Body("Just text"));

        Assert.Equal("# Slide 1\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_01_HeadingsAreSeparatedByABlankLine()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Title("One"))
            .Slide(Pml.Body("No title"))
            .Slide(Pml.Title("Three", "ctrTitle"));

        Assert.Equal("# Slide 1: One\n\n# Slide 2\n\n# Slide 3: Three\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TitleThatIsNotTheFirstShapeStillGivesTheHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.TextBox("Logo text") + Pml.Body("Body") + Pml.Title("Late title"));

        Assert.Equal("# Slide 1: Late title\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_FirstTitleWithVisibleTextWins()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("First") + Pml.Title("Second", "ctrTitle"));

        Assert.Equal("# Slide 1: First\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_EmptyTitleIsSkippedForALaterTitleWithText()
    {
        var deck = new DeckBuilder().Slide(Pml.Title("   ") + Pml.Title("Real"));

        Assert.Equal("# Slide 1: Real\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_EmptyTitleLeavesTheSlideUntitled()
    {
        var deck = new DeckBuilder().Slide(Pml.Shape("type=\"title\"", "<p:txBody><a:bodyPr/><a:p><a:endParaRPr/></a:p></p:txBody>"));

        Assert.Equal("# Slide 1\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TitleInAGroupGivesTheHeading()
    {
        var deck = new DeckBuilder().Slide(Pml.Group(Pml.TextBox("Note"), Pml.Group(Pml.Title("Nested title"))));

        Assert.Equal("# Slide 1: Nested title\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TypelessPlaceholderTakesItsTypeFromTheLayout()
    {
        // The slide placeholder has idx 0 and no type. The layout placeholder with idx 0 is a title.
        var deck = new DeckBuilder().Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("Typeless title")));

        Assert.Equal("# Slide 1: Typeless title\n", Markdown(deck));
    }

    private static string Typeless(string text) => Pml.Shape("idx=\"0\"", Pml.TextBody(text));

    [Fact]
    public void PS_SLD_02_TitleWithATypeOfItsOwnBeatsAnEarlierTitleThatTheLayoutTyped()
    {
        var deck = new DeckBuilder().Slide(Typeless("From the layout") + Pml.Title("Explicit"));

        Assert.Equal("# Slide 1: Explicit\n", Markdown(deck));
        Assert.Equal("# Slide 1: Explicit\n\nFrom the layout\n", TestSupport.Convert.ToMarkdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TitleThatOnlyTheLayoutTypedIsTheHeadingWhenNoShapeHasATypeOfItsOwn()
    {
        var deck = new DeckBuilder().Slide(Typeless("First") + Typeless("Second") + Pml.Body("Body"));

        Assert.Equal("# Slide 1: First\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_FirstOfTwoTitlesWithATypeOfTheirOwnWinsOverALayoutTypedOne()
    {
        var deck = new DeckBuilder().Slide(Typeless("From the layout") + Pml.Title("One") + Pml.Title("Two", "ctrTitle"));

        Assert.Equal("# Slide 1: One\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TitleWithATypeOfItsOwnInAGroupBeatsAnEarlierTitleThatTheLayoutTyped()
    {
        var deck = new DeckBuilder().Slide(Typeless("From the layout") + Pml.Group(Pml.TextBox("Note"), Pml.Group(Pml.Title("Nested explicit"))));

        Assert.Equal("# Slide 1: Nested explicit\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_LayoutTypedTitleWithoutTextDoesNotHideATitleWithATypeOfItsOwn()
    {
        var deck = new DeckBuilder().Slide(Pml.Shape("idx=\"0\"", "<p:txBody><a:bodyPr/><a:p><a:endParaRPr/></a:p></p:txBody>") + Pml.Title("Explicit"));

        Assert.Equal("# Slide 1: Explicit\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_SlideRangeOfOneSlideFindsTheTitleWithATypeOfItsOwn()
    {
        var deck = new DeckBuilder()
            .Slide(Typeless("A layout") + Pml.Title("A explicit"))
            .Slide(Typeless("B layout") + Pml.Title("B explicit"))
            .Slide(Typeless("C layout"));

        Assert.Equal("# Slide 2: B explicit\n", Markdown(deck, new PptxMarkdownOptions { Slides = new SlideRange(2, 2) }));
        Assert.Equal("# Slide 3: C layout\n", Markdown(deck, new PptxMarkdownOptions { Slides = new SlideRange(3, 3) }));
    }

    [Fact]
    public void PS_SLD_02_HeadingCutInsideALayoutTypedTitleKeepsItsEllipsisWhileAnExplicitTitleWins()
    {
        string longText = new string('é', 600);

        Assert.Equal("# Slide 1: " + new string('é', 512) + "…\n", Markdown(new DeckBuilder().Slide(Typeless(longText) + Typeless("Other"))));
        Assert.Equal("# Slide 1: Short\n", Markdown(new DeckBuilder().Slide(Typeless(longText) + Pml.Title("Short"))));
        Assert.Equal("# Slide 1: " + new string('é', 512) + "…\n", Markdown(new DeckBuilder().Slide(Typeless("Short") + Pml.Title(longText))));
    }

    [Fact]
    public void PS_SLD_02_OutputCapInsideTheTitleShapesNeverWritesAHeadingTwiceOrBreaksTheOutput()
    {
        DeckBuilder Deck() => new DeckBuilder().Slide(Typeless("From the layout") + Pml.Title(new string('t', 300)) + Pml.Body("Body"));
        string full = TestSupport.Convert.ToMarkdown(Deck());
        int fullBytes = System.Text.Encoding.UTF8.GetByteCount(full);

        for (int limit = 0; limit <= fullBytes + 1; limit++)
        {
            string markdown = TestSupport.Convert.ToMarkdown(Deck(), new PptxMarkdownOptions { MaxOutputBytes = limit });

            Assert.True(System.Text.Encoding.UTF8.GetByteCount(markdown) <= limit);
            Assert.True(full.StartsWith(markdown, StringComparison.Ordinal) || markdown.Contains("PptSight:", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void PS_SLD_02_TypelessPlaceholderWithTheIndexOfABodyStaysBody()
    {
        var deck = new DeckBuilder().Slide(Pml.Shape("idx=\"1\"", Pml.TextBody("Body text")));

        Assert.Equal("# Slide 1\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_PlaceholderIndexThatIsTheSentinelNeverMatchesTheLayout()
    {
        var deck = new DeckBuilder().Slide(Pml.Shape("idx=\"4294967295\"", Pml.TextBody("Sentinel")));

        Assert.Equal("# Slide 1\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TypelessTitleNeedsTheLayoutOfItsOwnSlide()
    {
        // Layout 2 has a body at idx 0, so the same slide placeholder is not a title there.
        var deck = new DeckBuilder()
            .Layout(2, Pml.Body("Click").Replace("idx=\"1\"", "idx=\"0\"", StringComparison.Ordinal))
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("On layout one")), layout: 1)
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("On layout two")), layout: 2);

        Assert.Equal("# Slide 1: On layout one\n\n# Slide 2\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_ParagraphsAndLineBreaksAndFieldsBecomeSpaces()
    {
        string body = "<p:txBody><a:bodyPr/>"
            + Pml.P(Pml.R("Alpha"), "<a:br/>", Pml.R("Beta"))
            + Pml.P(Pml.R("Gamma"))
            + Pml.P("<a:r><a:t>Page </a:t></a:r><a:fld id=\"{1}\" type=\"slidenum\"><a:t>7</a:t></a:fld>")
            + "</p:txBody>";
        var deck = new DeckBuilder().Slide(Pml.Shape("type=\"title\"", body));

        Assert.Equal("# Slide 1: Alpha Beta Gamma Page 7\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TitleThatIsOnlyAFieldWritesTheFieldText()
    {
        string body = "<p:txBody><a:bodyPr/><a:p><a:fld id=\"{1}\" type=\"datetime1\"><a:t>12/14/2026</a:t></a:fld></a:p></p:txBody>";
        var deck = new DeckBuilder().Slide(Pml.Shape("type=\"title\"", body));

        Assert.Equal("# Slide 1: 12/14/2026\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_HeadingIsCutAtOneKibibyteAtACodePoint()
    {
        // 'é' takes two bytes, so 600 of them pass the limit of 1024 bytes after 512 characters.
        var deck = new DeckBuilder().Slide(Pml.Title(new string('é', 600)));

        string markdown = Markdown(deck);

        string heading = markdown["# Slide 1: ".Length..].TrimEnd('\n');
        Assert.Equal(new string('é', 512) + "…", heading);
    }

    [Fact]
    public void PS_SLD_02_HeadingThatFitsTheLimitHasNoEllipsis()
    {
        var deck = new DeckBuilder().Slide(Pml.Title(new string('a', 1024)));

        Assert.Equal("# Slide 1: " + new string('a', 1024) + "\n", Markdown(deck));
    }

    [Theory]
    [InlineData("Plan #1", "Plan #1")]
    [InlineData("Done #", @"Done \#")]
    [InlineData("a < b & c", "a < b & c")]
    [InlineData("Fish &amp; chips", "Fish &amp;amp; chips")]
    [InlineData("[link](x)", @"\[link](x)")]
    [InlineData("*loud*", @"\*loud*")]
    [InlineData("snake_case_name", "snake_case_name")]
    public void PS_SLD_02_HeadingTextIsEscaped(string title, string expected)
    {
        var deck = new DeckBuilder().Slide(Pml.Title(title));

        Assert.Equal($"# Slide 1: {expected}\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_HeadingIsPlainTextWithoutEmphasisOrLinks()
    {
        string body = "<p:txBody><a:bodyPr/><a:p><a:r><a:rPr b=\"1\" i=\"1\"><a:hlinkClick r:id=\"rId9\"/></a:rPr><a:t>Bold link</a:t></a:r></a:p></p:txBody>";
        var deck = new DeckBuilder().Slide(Pml.Shape("type=\"title\"", body));

        Assert.Equal("# Slide 1: Bold link\n", Markdown(deck));
    }

    [Theory]
    [InlineData("hidden=\"1\"")]
    [InlineData("hidden=\"true\"")]
    public void PS_SLD_02_HiddenTitleShapeIsNotTheHeading(string attribute)
    {
        var deck = new DeckBuilder().Slide(Pml.Shape("type=\"title\"", Pml.TextBody("Secret"), attribute) + Pml.Title("Shown"));

        Assert.Equal("# Slide 1: Shown\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_ShapesOfAHiddenGroupDoNotGiveTheHeading()
    {
        string hiddenGroup = Pml.Group(Pml.Title("In hidden group")).Replace("name=\"Group\"", "name=\"Group\" hidden=\"1\"", StringComparison.Ordinal);
        var deck = new DeckBuilder().Slide(hiddenGroup);

        Assert.Equal("# Slide 1\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_AlternateContentGivesTheChosenBranchOnly()
    {
        string choice = $"""<mc:AlternateContent><mc:Choice Requires="p14">{Pml.Title("From choice")}</mc:Choice><mc:Fallback>{Pml.Title("From fallback")}</mc:Fallback></mc:AlternateContent>""";
        string unknown = $"""<mc:AlternateContent><mc:Choice Requires="x" xmlns:x="urn:unknown">{Pml.Title("Unknown choice")}</mc:Choice><mc:Fallback>{Pml.Title("Fallback used")}</mc:Fallback></mc:AlternateContent>""";

        Assert.Equal("# Slide 1: From choice\n", Markdown(new DeckBuilder().Slide(choice)));
        Assert.Equal("# Slide 1: Fallback used\n", Markdown(new DeckBuilder().Slide(unknown)));
    }

    [Fact]
    public void PS_SLD_02_LayoutCacheSizeDoesNotChangeTheHeadings()
    {
        // Two layouts alternate, so a cache of one entry reads each layout again for every slide.
        var deck = new DeckBuilder()
            .Layout(2, Pml.Body("Click").Replace("idx=\"1\"", "idx=\"0\"", StringComparison.Ordinal))
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("A")), layout: 1)
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("B")), layout: 2)
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("C")), layout: 1)
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("D")), layout: 2);

        string normal = TestSupport.Convert.ToHeadings(deck);
        string tiny = TestSupport.Convert.ToHeadings(deck, limits: new Internal.Package.PptxLimits { MaxLayoutCacheEntries = 1 });

        Assert.Equal("# Slide 1: A\n\n# Slide 2\n\n# Slide 3: C\n\n# Slide 4\n", normal);
        Assert.Equal(normal, tiny);
    }

    [Fact]
    public void PS_SLD_02_MissingLayoutLeavesATypelessPlaceholderUntyped()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("No layout")))
            .Remove("ppt/slides/_rels/slide1.xml.rels");

        Assert.Equal("# Slide 1\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_DamagedLayoutDoesNotStopTheConversion()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Shape("idx=\"0\"", Pml.TextBody("Layout is broken")) + Pml.Title("Typed title"))
            .Part("ppt/slideLayouts/slideLayout1.xml", "not xml at all <<<");

        Assert.Equal("# Slide 1: Typed title\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_DateSlideNumberAndFooterPlaceholdersAreNotTitles()
    {
        var deck = new DeckBuilder().Slide(
            Pml.Shape("type=\"dt\" idx=\"10\"", Pml.TextBody("Dec 14"))
            + Pml.Shape("type=\"ftr\" idx=\"11\"", Pml.TextBody("Footer"))
            + Pml.Shape("type=\"sldNum\" idx=\"12\"", Pml.TextBody("5"))
            + Pml.Title("Real title"));

        Assert.Equal("# Slide 1: Real title\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_IndentedSlideXmlGivesTheSameHeading()
    {
        // Producers that indent their XML put white space between a shape tag and its first child.
        string title = "<p:sp>\n  <p:nvSpPr>\n    <p:cNvPr id=\"4\" name=\"Title\"/>\n    <p:cNvSpPr/>\n    <p:nvPr>\n      <p:ph type=\"title\"/>\n    </p:nvPr>\n  </p:nvSpPr>\n  <p:spPr/>\n  <p:txBody>\n    <a:p>\n      <a:r>\n        <a:t>Indented</a:t>\n      </a:r>\n    </a:p>\n  </p:txBody>\n</p:sp>";
        var deck = new DeckBuilder().Slide("\n" + Pml.TextBox("Other").Replace("<p:nvSpPr>", "\n<p:nvSpPr>", StringComparison.Ordinal) + "\n" + title);

        Assert.Equal("# Slide 1: Indented\n", Markdown(deck));
    }

    [Fact]
    public void PS_SLD_02_TitleEntitiesAndCDataAreDecoded()
    {
        string body = "<p:txBody><a:bodyPr/><a:p><a:r><a:t>R&amp;D &#65;<![CDATA[ <raw>]]></a:t></a:r></a:p></p:txBody>";
        var deck = new DeckBuilder().Slide(Pml.Shape("type=\"title\"", body));

        Assert.Equal("# Slide 1: R&D A \\<raw>\n", Markdown(deck));
    }
}

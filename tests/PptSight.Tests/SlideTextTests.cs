using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The text of the slide bodies: PS-TXT-*, PS-ORD-01 and the exclusions that apply to shapes (PS-EXC-03, -04, -07, -08).
public sealed class SlideTextTests
{
    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        TestSupport.Convert.ToMarkdown(deck, options, limits);

    private static string OneSlide(string shapes) => Convert(new DeckBuilder().Slide(shapes));

    private static DeckBuilder WithRelationships(DeckBuilder deck, int slide, params string[] relationships) =>
        deck.Part($"ppt/slides/_rels/slide{slide}.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), .. relationships]));

    [Fact]
    public void PS_TXT_01_ParagraphsAndRunsAreWrittenAsBlocksSeparatedByBlankLines()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("Hello "), Pml.R("world")), Pml.P(Pml.R("Second"))));

        Assert.Equal("# Slide 1\n\nHello world\n\nSecond\n", markdown);
    }

    [Fact]
    public void PS_TXT_01_ParagraphWithoutTextWritesNothing()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(), Pml.P(Pml.R("  ")), Pml.P(Pml.R("Kept"))));

        Assert.Equal("# Slide 1\n\nKept\n", markdown);
    }

    [Fact]
    public void PS_TXT_02_MarkdownSpecialTextIsEscaped()
    {
        string markdown = OneSlide(Pml.Box(
            Pml.P(Pml.R("# not a heading")),
            Pml.P(Pml.R("- not a list")),
            Pml.P(Pml.R("1. not numbered")),
            Pml.P(Pml.R("a_b*c [x](y) <b> | `code`"))));

        Assert.Equal(
            "# Slide 1\n\n\\# not a heading\n\n\\- not a list\n\n1\\. not numbered\n\na_b*c \\[x](y) \\<b> | \\`code`\n",
            markdown);
        Assert.DoesNotContain("\n# not", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_TXT_03_LineBreakIsAHardBreakAndDoesNotEndTheParagraph()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("first"), Pml.Br(), Pml.R("second"))));

        Assert.Equal("# Slide 1\n\nfirst\\\nsecond\n", markdown);
    }

    [Fact]
    public void PS_TXT_03_LineBreakAtTheEndOfAParagraphWritesNothing()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("first"), Pml.Br())));

        Assert.Equal("# Slide 1\n\nfirst\n", markdown);
    }

    [Fact]
    public void PS_TXT_04_DirectBoldItalicAndStrikeAreWrittenAsEmphasis()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(
            Pml.Run("bold", "b=\"1\""),
            Pml.R(" "),
            Pml.Run("italic", "i=\"1\""),
            Pml.R(" "),
            Pml.Run("struck", "strike=\"sngStrike\""),
            Pml.R(" "),
            Pml.Run("plain", "b=\"0\" i=\"0\" strike=\"noStrike\""))));

        Assert.Equal("# Slide 1\n\n**bold** *italic* ~~struck~~ plain\n", markdown);
    }

    [Fact]
    public void PS_TXT_05_SlideNumberFieldShowsThePositionPlusFirstSlideNumber()
    {
        DeckBuilder deck = new DeckBuilder().FirstSlideNumber(5)
            .Slide(Pml.Box(Pml.P(Pml.R("one"))))
            .Slide(Pml.Box(Pml.P(Pml.R("page "), Pml.Field("slidenum", "99"))));

        Assert.Equal("# Slide 1\n\none\n\n# Slide 2\n\npage 6\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_05_OtherFieldsWriteTheirCachedText()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.Field("datetime1", "12/14/2026"), Pml.R(" / "), Pml.Field("other", "cached"))));

        Assert.Equal("# Slide 1\n\n12/14/2026 / cached\n", markdown);
    }

    [Fact]
    public void PS_TXT_10_LineBreakNeverJoinsWordsAndParagraphsAreNeverMerged()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("foo"), Pml.Br(), Pml.R("bar")), Pml.P(Pml.R("baz")), Pml.P(Pml.R("qux"))));

        Assert.Equal("# Slide 1\n\nfoo\\\nbar\n\nbaz\n\nqux\n", markdown);
    }

    [Fact]
    public void PS_TXT_12_PrivateUseCodePointsAreWrittenAsStored()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("\uF0B7 point \uF0E0 next"))));

        Assert.Equal("# Slide 1\n\n\uF0B7 point \uF0E0 next\n", markdown);
    }

    [Fact]
    public void PS_TXT_06_ExternalLinkIsWrittenAroundTheTextOfItsRuns()
    {
        DeckBuilder deck = WithRelationships(
            new DeckBuilder().Slide(Pml.Box(Pml.P(
                Pml.R("see "),
                Pml.Run("the ", children: Pml.HlinkClick("rId2")),
                Pml.Run("site", "b=\"1\"", Pml.HlinkClick("rId2")),
                Pml.R(" now")))),
            1,
            Pml.ExternalRelationship("rId2", "https://example.com/a?b=1&c=2"));

        Assert.Equal("# Slide 1\n\nsee [the **site**](https://example.com/a?b=1&c=2) now\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_06_LinkWithAnUnknownRelationshipWritesTheTextOnly()
    {
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Box(Pml.P(Pml.Run("text", children: Pml.HlinkClick("rId77")))));

        Assert.Equal("# Slide 1\n\ntext\n", Convert(deck));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("  JavaScript:alert(1)")]
    [InlineData("vbscript:x")]
    [InlineData("data:text/html;base64,AAAA")]
    public void PS_TXT_06_LinkWithAnUnusableSchemeWritesTheTextOnly(string url)
    {
        DeckBuilder deck = WithRelationships(
            new DeckBuilder().Slide(Pml.Box(Pml.P(Pml.R("a "), Pml.Run("click", children: Pml.HlinkClick("rId2")), Pml.R(" b")))),
            1,
            Pml.ExternalRelationship("rId2", url));

        Assert.Equal("# Slide 1\n\na click b\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_06_LinkWithoutVisibleTextWritesNeitherLinkNorDestination()
    {
        DeckBuilder deck = WithRelationships(
            new DeckBuilder().Slide(Pml.Box(Pml.P(
                Pml.R("a"),
                Pml.Run(string.Empty, children: Pml.HlinkClick("rId2")),
                Pml.Run("  ", children: Pml.HlinkClick("rId2")),
                Pml.R("b")))),
            1,
            Pml.ExternalRelationship("rId2", "https://example.com/"));

        Assert.Equal("# Slide 1\n\na  b\n", Convert(deck));
    }

    [Theory]
    [InlineData("ppaction://hlinkshowjump?jump=nextslide")]
    [InlineData("ppaction://hlinkfile")]
    [InlineData("ppaction://program")]
    public void PS_TXT_06_OtherPresentationActionsWriteTheTextOnly(string action)
    {
        DeckBuilder deck = WithRelationships(
            new DeckBuilder().Slide(Pml.Box(Pml.P(Pml.Run("text", children: Pml.HlinkClick("rId2", action))))),
            1,
            Pml.ExternalRelationship("rId2", "file:///c:/x.docx"));

        Assert.Equal("# Slide 1\n\ntext\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_07_SlideJumpIsALinkToTheSlideAnchor()
    {
        DeckBuilder deck = WithRelationships(
            new DeckBuilder()
                .Slide(Pml.Box(Pml.P(Pml.Run("go", children: Pml.HlinkClick("rId2", "ppaction://hlinksldjump")))))
                .Slide(Pml.Title("Target")),
            1,
            Pml.SlideRelationship("rId2", "slide2.xml"));

        Assert.Equal("# Slide 1\n\n[go](#slide-2)\n\n# Slide 2: Target\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_07_SlideJumpToAPartThatIsNoSlideWritesTheTextOnly()
    {
        DeckBuilder deck = WithRelationships(
            new DeckBuilder().Slide(Pml.Box(Pml.P(Pml.Run("go", children: Pml.HlinkClick("rId2", "ppaction://hlinksldjump"))))),
            1,
            Pml.SlideRelationship("rId2", "missing.xml"));

        Assert.Equal("# Slide 1\n\ngo\n", Convert(deck));
    }

    [Fact]
    public void PS_TXT_08_BaselineWritesSuperscriptAndSubscript()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(
            Pml.R("E = mc"),
            Pml.Run("2", "baseline=\"30000\""),
            Pml.R(" and H"),
            Pml.Run("2", "baseline=\"-25000\""),
            Pml.R("O"),
            Pml.Run(" up", "baseline=\"30%\""),
            Pml.Run("level", "baseline=\"0\""))));

        Assert.Equal("# Slide 1\n\nE = mc<sup>2</sup> and H<sub>2</sub>O<sup> up</sup>level\n", markdown);
    }

    [Fact]
    public void PS_TXT_08_RunsWithTheSameBaselineShareOnePairOfTags()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.Run("a", "baseline=\"30000\""), Pml.Run("b", "baseline=\"30000\" b=\"1\""))));

        Assert.Equal("# Slide 1\n\n<sup>a**b**</sup>\n", markdown);
    }

    [Fact]
    public void PS_TXT_01_GroupsAreReadInPlaceAtAnyDepth()
    {
        string shapes = Pml.TextBox("before")
            + Pml.Group(Pml.TextBox("in group"), Pml.Group(Pml.TextBox("nested")), Pml.TextBox("after nested"))
            + Pml.TextBox("after");

        Assert.Equal("# Slide 1\n\nbefore\n\nin group\n\nnested\n\nafter nested\n\nafter\n", OneSlide(shapes));
    }

    [Fact]
    public void PS_ORD_01_ShapesComeInDocumentOrderAndTheTitleShapeIsNotWrittenAgain()
    {
        string shapes = Pml.TextBox("first") + Pml.Title("The title") + Pml.Body("second") + Pml.Title("Second title") + Pml.TextBox("last");

        Assert.Equal("# Slide 1: The title\n\nfirst\n\nsecond\n\nSecond title\n\nlast\n", OneSlide(shapes));
    }

    [Fact]
    public void PS_ORD_01_SlideWithoutATitleWritesEveryShape()
    {
        Assert.Equal("# Slide 1\n\nonly\n", OneSlide(Pml.TextBox("only")));
    }

    [Fact]
    public void PS_TXT_09_AlternateContentWritesTheFirstUnderstoodChoiceOrTheFallback()
    {
        const string A14 = "xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\"";
        string understood =
            $"<mc:AlternateContent><mc:Choice Requires=\"a14\" {A14}>{Pml.TextBox("choice")}</mc:Choice><mc:Fallback>{Pml.TextBox("fallback")}</mc:Fallback></mc:AlternateContent>";
        string unknown =
            $"<mc:AlternateContent><mc:Choice Requires=\"v\" xmlns:v=\"urn:schemas-microsoft-com:vml\">{Pml.TextBox("vml")}</mc:Choice><mc:Fallback>{Pml.TextBox("fallback")}</mc:Fallback></mc:AlternateContent>";

        Assert.Equal("# Slide 1\n\nchoice\n", OneSlide(understood));
        Assert.Equal("# Slide 1\n\nfallback\n", OneSlide(unknown));
    }

    [Fact]
    public void PS_EXC_07_EmptyShapesWriteNothing()
    {
        string shapes = Pml.Shape(null, "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody>")
            + Pml.Shape("type=\"body\" idx=\"1\"", "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></p:txBody>")
            + Pml.Shape(null, string.Empty);

        Assert.Equal(string.Empty, OneSlide(shapes).Replace("# Slide 1\n", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void PS_EXC_08_HiddenShapesAndHiddenGroupsWithTheirChildrenAreNotWritten()
    {
        string shapes = Pml.Shape(null, Pml.TextBody("secret"), "hidden=\"1\"")
            + Pml.Group(Pml.TextBox("hidden child")).Replace("name=\"Group\"", "name=\"Group\" hidden=\"1\"", StringComparison.Ordinal)
            + Pml.TextBox("visible");

        Assert.Equal("# Slide 1\n\nvisible\n", OneSlide(shapes));
    }

    [Fact]
    public void PS_EXC_03_PlaceholderWithoutATypeTakesTheTypeOfItsLayoutPlaceholder()
    {
        DeckBuilder deck = new DeckBuilder()
            .Layout(1, Pml.Title("t") + Pml.Shape("type=\"sldNum\" idx=\"12\"", Pml.TextBody("n")))
            .Slide(Pml.Shape("idx=\"12\"", Pml.TextBody("42")) + Pml.TextBox("kept"));

        Assert.Equal("# Slide 1\n\nkept\n", Convert(deck));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(257)]
    public void PS_TXT_01_ReadSizeAndParagraphBufferSizeDoNotChangeTheOutput(int readSize)
    {
        DeckBuilder deck = RichDeck();

        string reference = Convert(deck);
        string actual = Convert(deck, limits: new PptxLimits { LexerReadSize = readSize });

        Assert.Equal(reference, actual);
        Assert.Contains("<sup>2</sup>", reference, StringComparison.Ordinal);
        Assert.Contains("[link](<https://example.com/a b>)", reference, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_TXT_01_LongParagraphThatFillsTheBufferIsWrittenInPiecesOfOneBlock()
    {
        string words = string.Join(' ', Enumerable.Range(0, 300).Select(static i => "word" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        DeckBuilder deck = new DeckBuilder().Slide(Pml.Box(Pml.P(Pml.R(words)), Pml.P(Pml.R("next"))));

        string reference = Convert(deck);
        string pieces = Convert(deck, limits: new PptxLimits { ParagraphBufferBytes = 64, ParagraphBufferItems = 8 });

        Assert.Equal($"# Slide 1\n\n{words}\n\nnext\n", reference);
        Assert.Equal(reference, pieces);
    }

    [Fact]
    public void PS_SLD_05_RangeOfOneSlideIsTheSliceOfTheFullOutput()
    {
        DeckBuilder deck = RichDeck();
        string full = Convert(deck);
        string[] slides = full.Split("\n\n# Slide ", StringSplitOptions.None);
        Assert.Equal(3, slides.Length);

        for (int number = 1; number <= 3; number++)
        {
            string expected = (number == 1 ? slides[0] : "# Slide " + slides[number - 1]).TrimEnd('\n') + "\n";
            string actual = Convert(deck, new PptxMarkdownOptions { Slides = new SlideRange(number, number) });

            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void PS_TRN_01_NoticeNamesTheSlideOfTheFirstDroppedUnitAndTheDeckSize()
    {
        string a = new('a', 30);
        string b = new('b', 30);
        string c = new('c', 30);
        string d = new('d', 30);
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("One") + Pml.TextBox(a))
            .Slide(Pml.Title("Two") + Pml.TextBox(b) + Pml.TextBox(c))
            .Slide(Pml.Title("Three") + Pml.TextBox(d));
        using var document = PptxDocument.Open(deck.ToStream());
        using var output = new MemoryStream();

        PptxMarkdownResult result = document.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = 160 });

        Assert.Equal(
            $"# Slide 1: One\n\n{a}\n\n> **[PptSight: output truncated at 160 bytes in slide 2 of 3; continue from slide 2]**\n",
            System.Text.Encoding.UTF8.GetString(output.ToArray()));
        Assert.True(result.IsTruncated);
        Assert.Equal(1, result.SlidesWritten);
        Assert.Equal(1, result.LastCompleteSlide);
        Assert.Equal(output.Length, result.BytesWritten);
    }

    [Fact]
    public void PS_TRN_01_EveryLimitEndsAtAUnitAndNamesTheSlideOfTheFirstDroppedUnit()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("One") + Pml.TextBox(new string('a', 30)))
            .Slide(Pml.Title("Two") + Pml.TextBox(new string('b', 30)) + Pml.TextBox(new string('c', 30)))
            .Slide(Pml.Title("Three") + Pml.TextBox(new string('d', 30)));
        string full = Convert(deck);
        int withNotice = 0;

        for (int limit = 0; limit < full.Length; limit++)
        {
            using var document = PptxDocument.Open(deck.ToStream());
            using var output = new MemoryStream();
            PptxMarkdownResult result = document.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = limit });
            string markdown = System.Text.Encoding.UTF8.GetString(output.ToArray());

            Assert.True(markdown.Length <= limit, $"limit {limit}");
            Assert.True(result.IsTruncated, $"limit {limit}");
            if (markdown.Length == 0)
            {
                continue;
            }

            withNotice++;
            System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(markdown, @"in slide (\d) of 3; continue from slide (\d)\]\*\*\n$");
            Assert.True(match.Success, $"limit {limit}");
            int dropped = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(match.Groups[1].Value, match.Groups[2].Value);
            Assert.True(result.LastCompleteSlide < dropped, $"limit {limit}");
            Assert.True(result.SlidesWritten >= result.LastCompleteSlide && result.SlidesWritten <= dropped, $"limit {limit}");
        }

        Assert.True(withNotice > 50);
    }

    [Fact]
    public void PS_SLD_02_HeadingScanStopsInflatingAtTheTitle()
    {
        string padding = Pml.TextBox(new string('x', 200_000));
        DeckBuilder titleFirst = new DeckBuilder().Slide(Pml.Title("First") + padding);
        DeckBuilder titleLast = new DeckBuilder().Slide(padding + Pml.Title("Last"));

        var limits = new PptxLimits { LexerReadSize = 64 };
        long early = InflatedByHeadingScan(titleFirst, limits);
        long late = InflatedByHeadingScan(titleLast, limits);

        Assert.True(early < 20_000, $"{early} bytes were inflated");
        Assert.True(late > 200_000, $"{late} bytes were inflated");
    }

    private static long InflatedByHeadingScan(DeckBuilder deck, PptxLimits limits)
    {
        using PptxPackage package = PptxPackage.Open(deck.ToStream(), limits);
        var budget = new InflateBudget(limits.MaxInflateBytes);
        using var scanner = new Internal.Slides.HeadingScanner(package, budget, new Internal.Slides.LayoutCache(package, budget));
        Internal.Slides.HeadingScan scan = scanner.Scan(package.Presentation.Slides[0], stopIfHidden: false);

        Assert.True(scan.HasTitle);
        return scanner.InflatedBytes;
    }

    // Three slides with every kind of run content, a link and a jump, and a group.
    private static DeckBuilder RichDeck()
    {
        DeckBuilder deck = new DeckBuilder().FirstSlideNumber(3)
            .Slide(
                Pml.Title("Rich & <deck>")
                + Pml.Box(
                    Pml.P(Pml.R("Plain text, "), Pml.Run("bold", "b=\"1\""), Pml.Run(" italic é 😀", "i=\"1\""), Pml.Br(), Pml.R("after break")),
                    Pml.P(Pml.R("x"), Pml.Run("2", "baseline=\"30000\""), Pml.R(" "), Pml.Run("link", children: Pml.HlinkClick("rId2")), Pml.R(" "), Pml.Field("slidenum", "1"))))
            .Slide(Pml.Group(Pml.TextBox("grouped"), Pml.Box(Pml.P(Pml.Run("jump", children: Pml.HlinkClick("rId3", "ppaction://hlinksldjump"))))))
            .Slide(Pml.Title("Last") + Pml.TextBox("# escaped"));
        deck = WithRelationships(deck, 1, Pml.ExternalRelationship("rId2", "https://example.com/a b"));
        return WithRelationships(deck, 2, Pml.SlideRelationship("rId3", "slide3.xml"));
    }
}

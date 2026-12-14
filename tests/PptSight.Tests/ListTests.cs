using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// Bullets, numbering and nesting: PS-LST-*.
public sealed class ListTests
{
    private const string Chars = "<a:buChar char=\"-\"/>";

    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        TestSupport.Convert.ToMarkdown(deck, options, limits);

    private static string OneBox(params string[] paragraphs) => Convert(new DeckBuilder().Slide(Pml.Box(paragraphs)));

    private static string Levels(string bullet) => Pml.Level(1, bullet) + Pml.Level(2, bullet) + Pml.Level(3, bullet);

    // A deck with a master and one layout, and a slide with one body placeholder that has one paragraph.
    private static DeckBuilder BodyDeck(string? bodyStyle = null, string masterBodyLstStyle = "", string layoutLstStyle = "", string slideLstStyle = "", string paragraphBullet = "", string? other = null)
    {
        string styles = (bodyStyle is null ? string.Empty : Pml.Style("bodyStyle", bodyStyle)) + (other is null ? string.Empty : Pml.Style("otherStyle", other));
        return new DeckBuilder()
            .Master(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(masterBodyLstStyle)), styles)
            .Layout(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(layoutLstStyle)))
            .Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(slideLstStyle, Pml.Para("item", paragraphBullet))));
    }

    [Fact]
    public void PS_LST_01_ParagraphWithABulletIsAListItem()
    {
        Assert.Equal("# Slide 1\n\n- one\n- two\n", OneBox(Pml.Para("one", Pml.BulletChar), Pml.Para("two", Pml.BulletChar)));
    }

    [Fact]
    public void PS_LST_01_PictureBulletIsABullet()
    {
        Assert.Equal("# Slide 1\n\n- one\n", OneBox(Pml.Para("one", "<a:buBlip><a:blip r:embed=\"rId9\"/></a:buBlip>")));
    }

    [Fact]
    public void PS_LST_01_ParagraphWithoutABulletOrWithNoBulletIsAParagraph()
    {
        Assert.Equal("# Slide 1\n\nplain\n\nnone\n", OneBox(Pml.P(Pml.R("plain")), Pml.Para("none", Pml.NoBullet)));
    }

    [Fact]
    public void PS_LST_01_BulletFontAndColorElementsDoNotMakeABullet()
    {
        Assert.Equal("# Slide 1\n\ntext\n", OneBox(Pml.Para("text", "<a:buClr><a:srgbClr val=\"FF0000\"/></a:buClr><a:buFont typeface=\"Arial\"/>")));
    }

    [Fact]
    public void PS_LST_01_ListItemKeepsEmphasisLinksAndBreaks()
    {
        string markdown = OneBox($"<a:p><a:pPr>{Pml.BulletChar}</a:pPr>{Pml.Run("bold", "b=\"1\"")}{Pml.Br()}{Pml.R("next")}</a:p>");

        Assert.Equal("# Slide 1\n\n- **bold**\\\n  next\n", markdown);
    }

    [Fact]
    public void PS_LST_01_ListItemTextIsEscaped()
    {
        Assert.Equal("# Slide 1\n\n- 1\\. not a number\n", OneBox(Pml.Para("1. not a number", Pml.BulletChar)));
    }

    [Fact]
    public void PS_LST_01_EmptyListItemWritesNothing()
    {
        Assert.Equal("# Slide 1\n\n- kept\n", OneBox(Pml.Para(" ", Pml.BulletChar), Pml.Para("kept", Pml.BulletChar)));
    }

    // The tiers of the cascade (PS-LST-02), one at a time.
    [Fact]
    public void PS_LST_02_BulletFromTheParagraphProperties()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(BodyDeck(paragraphBullet: Pml.BulletChar)));
    }

    [Fact]
    public void PS_LST_02_BulletFromTheListStyleOfTheShape()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(BodyDeck(slideLstStyle: Pml.Level(1, Pml.BulletChar))));
    }

    [Fact]
    public void PS_LST_02_BulletFromTheLayoutPlaceholder()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(BodyDeck(layoutLstStyle: Pml.Level(1, Pml.BulletChar))));
    }

    [Fact]
    public void PS_LST_02_BulletFromTheMasterPlaceholder()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(BodyDeck(masterBodyLstStyle: Pml.Level(1, Pml.BulletChar))));
    }

    [Fact]
    public void PS_LST_02_BulletFromTheBodyStyleOfTheMaster()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(BodyDeck(bodyStyle: Pml.Level(1, Pml.BulletChar))));
    }

    [Fact]
    public void PS_LST_02_BulletFromTheDefaultTextStyleOfThePresentation()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(BodyDeck().DefaultTextStyle(Pml.Level(1, Pml.BulletChar))));
    }

    [Fact]
    public void PS_LST_02_BodyPlaceholderWithoutAnyBulletIsAParagraph()
    {
        Assert.Equal("# Slide 1\n\nitem\n", Convert(BodyDeck(bodyStyle: Pml.Level(1))));
    }

    [Fact]
    public void PS_LST_02_EachTierOverridesTheTiersBelowIt()
    {
        string bullet = Pml.Level(1, Pml.BulletChar);
        string none = Pml.Level(1, Pml.NoBullet);
        string number = Pml.Level(1, Pml.AutoNum());

        // The master style has a bullet, the master placeholder turns it off, the layout turns it on as a number, the shape turns it off and the paragraph turns it on.
        Assert.Equal("# Slide 1\n\nitem\n", Convert(BodyDeck(bodyStyle: bullet, masterBodyLstStyle: none)));
        Assert.Equal("# Slide 1\n\n1. item\n", Convert(BodyDeck(bodyStyle: bullet, masterBodyLstStyle: none, layoutLstStyle: number)));
        Assert.Equal("# Slide 1\n\nitem\n", Convert(BodyDeck(bodyStyle: bullet, masterBodyLstStyle: none, layoutLstStyle: number, slideLstStyle: none)));
        Assert.Equal("# Slide 1\n\n- item\n", Convert(BodyDeck(bodyStyle: bullet, masterBodyLstStyle: none, layoutLstStyle: number, slideLstStyle: none, paragraphBullet: Pml.BulletChar)));
    }

    [Fact]
    public void PS_LST_02_TheTiersAreReadPerLevel()
    {
        // The master gives bullets to level 1 only. The paragraph at level 2 has none, and so has a paragraph at level 3 whose own bullet is off.
        DeckBuilder deck = new DeckBuilder()
            .Master(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Style("bodyStyle", Pml.Level(1, Pml.BulletChar)))
            .Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty, Pml.Para("a", properties: "lvl=\"0\""), Pml.Para("b", properties: "lvl=\"1\""))));

        Assert.Equal("# Slide 1\n\n- a\n\nb\n", Convert(deck));
    }

    [Fact]
    public void PS_LST_02_TextBoxIgnoresTheBodyStyleAndFollowsTheOtherStyleOfTheMaster()
    {
        DeckBuilder body = new DeckBuilder()
            .Master(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Style("bodyStyle", Pml.Level(1, Pml.BulletChar)))
            .Slide(Pml.TextBox("box"));
        DeckBuilder other = new DeckBuilder()
            .Master(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), Pml.Style("otherStyle", Pml.Level(1, Pml.BulletChar)))
            .Slide(Pml.TextBox("box"));

        Assert.Equal("# Slide 1\n\nbox\n", Convert(body));
        Assert.Equal("# Slide 1\n\n- box\n", Convert(other));
    }

    [Fact]
    public void PS_LST_02_TextBoxFollowsTheDefaultTextStyleWhenTheMasterSaysNothing()
    {
        DeckBuilder deck = new DeckBuilder().Master(1, string.Empty).DefaultTextStyle(Pml.Level(1, Pml.BulletChar)).Slide(Pml.TextBox("box"));

        Assert.Equal("# Slide 1\n\n- box\n", Convert(deck));
    }

    [Fact]
    public void PS_LST_02_TitleStyleOfTheMasterGivesTheBulletOfATitlePlaceholderThatIsNotTheHeading()
    {
        DeckBuilder deck = new DeckBuilder()
            .Master(1, string.Empty, Pml.Style("titleStyle", Pml.Level(1, Pml.BulletChar)))
            .Slide(Pml.Title("Heading") + Pml.Title("Second title"));

        Assert.Equal("# Slide 1: Heading\n\n- Second title\n", Convert(deck));
    }

    [Fact]
    public void PS_LST_02_SubtitleUsesTheBodyStyle()
    {
        DeckBuilder deck = new DeckBuilder()
            .Master(1, string.Empty, Pml.Style("bodyStyle", Pml.Level(1, Pml.BulletChar)))
            .Slide(Pml.Shape("type=\"subTitle\" idx=\"1\"", Pml.TextBody("sub")));

        Assert.Equal("# Slide 1\n\n- sub\n", Convert(deck));
    }

    // Rule B: the layout placeholder with the same index, else the first with the same class of type (PS-LST-02).
    private static DeckBuilder MatchDeck(string slidePlaceholder, string before = "")
    {
        string layout =
            Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(Pml.Level(1, Pml.BulletChar)))
            + Pml.Shape("type=\"body\" idx=\"2\"", Pml.BodyOf(Pml.Level(1, Pml.NoBullet)))
            + Pml.Shape("type=\"title\"", Pml.BodyOf(Pml.Level(1, Pml.AutoNum())));
        return new DeckBuilder().Layout(1, layout).Slide(before + Pml.Shape(slidePlaceholder, Pml.TextBody("item")));
    }

    [Fact]
    public void PS_LST_02_PlaceholderMatchesTheLayoutPlaceholderWithTheSameIndex()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(MatchDeck("type=\"body\" idx=\"1\"")));
        Assert.Equal("# Slide 1\n\nitem\n", Convert(MatchDeck("type=\"body\" idx=\"2\"")));
    }

    [Fact]
    public void PS_LST_02_IndexMatchesBeforeTypeEvenWhenTheTypesDiffer()
    {
        Assert.Equal("# Slide 1\n\nitem\n", Convert(MatchDeck("type=\"obj\" idx=\"2\"")));
    }

    [Fact]
    public void PS_LST_02_PlaceholderWithAnIndexThatNoLayoutPlaceholderHasMatchesTheFirstOfItsClass()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(MatchDeck("type=\"body\" idx=\"7\"")));
        Assert.Equal("# Slide 1\n\n- item\n", Convert(MatchDeck("type=\"subTitle\" idx=\"7\"")));
    }

    [Fact]
    public void PS_LST_02_SentinelIndexMatchesNothingSoTheClassDecides()
    {
        Assert.Equal("# Slide 1\n\n- item\n", Convert(MatchDeck("type=\"body\" idx=\"4294967295\"")));
        Assert.Equal("# Slide 1: head\n\n1. item\n", Convert(MatchDeck("type=\"title\" idx=\"4294967295\"", Pml.Title("head"))));
    }

    [Fact]
    public void PS_LST_02_PlaceholderWithoutATypeTakesTheTypeAndTheStyleOfTheLayoutPlaceholderWithItsIndex()
    {
        Assert.Equal("# Slide 1\n\nitem\n", Convert(MatchDeck("idx=\"2\"")));
        Assert.Equal("# Slide 1\n\n- item\n", Convert(MatchDeck("idx=\"1\"")));
    }

    [Fact]
    public void PS_LST_02_PlaceholderWithoutAMatchingLayoutPlaceholderUsesTheTiersOfTheMaster()
    {
        DeckBuilder deck = new DeckBuilder()
            .Master(1, string.Empty, Pml.Style("bodyStyle", Pml.Level(1, Pml.BulletChar)))
            .Layout(1, Pml.Shape("type=\"title\"", Pml.BodyOf(string.Empty)))
            .Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.TextBody("item")));

        Assert.Equal("# Slide 1\n\n- item\n", Convert(deck));
    }

    [Fact]
    public void PS_LST_02_LayoutPlaceholderUsesTheMasterPlaceholderOfItsClass()
    {
        // The layout placeholder is a subtitle, and the master has a body placeholder: they are the same class.
        DeckBuilder deck = new DeckBuilder()
            .Master(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(Pml.Level(1, Pml.BulletChar))))
            .Layout(1, Pml.Shape("type=\"subTitle\" idx=\"1\"", Pml.BodyOf(string.Empty)))
            .Slide(Pml.Shape("idx=\"1\"", Pml.TextBody("item")));

        Assert.Equal("# Slide 1\n\n- item\n", Convert(deck));
    }

    [Fact]
    public void PS_LST_02_MissingOrDamagedLayoutOrMasterGiveNoInheritedBullets()
    {
        DeckBuilder missingMaster = BodyDeck(bodyStyle: Pml.Level(1, Pml.BulletChar)).Remove("ppt/slideMasters/slideMaster1.xml");
        DeckBuilder damagedMaster = BodyDeck(bodyStyle: Pml.Level(1, Pml.BulletChar)).Part("ppt/slideMasters/slideMaster1.xml", "<<< not xml");
        DeckBuilder damagedLayout = BodyDeck(bodyStyle: Pml.Level(1, Pml.BulletChar)).Part("ppt/slideLayouts/slideLayout1.xml", "<<< not xml");
        DeckBuilder missingLayout = BodyDeck(bodyStyle: Pml.Level(1, Pml.BulletChar)).Remove("ppt/slides/_rels/slide1.xml.rels");

        Assert.Equal("# Slide 1\n\nitem\n", Convert(missingMaster));
        Assert.Equal("# Slide 1\n\nitem\n", Convert(damagedMaster));
        Assert.Equal("# Slide 1\n\nitem\n", Convert(damagedLayout));
        Assert.Equal("# Slide 1\n\nitem\n", Convert(missingLayout));
    }

    [Fact]
    public void PS_LST_02_OwnBulletNeedsNoLayoutSoADamagedLayoutKeepsIt()
    {
        DeckBuilder deck = BodyDeck(paragraphBullet: Pml.BulletChar).Part("ppt/slideLayouts/slideLayout1.xml", "<<< not xml");

        Assert.Equal("# Slide 1\n\n- item\n", Convert(deck));
    }

    [Fact]
    public void PS_LST_02_CacheSizesDoNotChangeTheOutput()
    {
        // Two layouts on two masters alternate, so caches of one entry read each part again for every slide.
        DeckBuilder deck = new DeckBuilder()
            .Master(1, string.Empty, Pml.Style("bodyStyle", Pml.Level(1, Pml.BulletChar)))
            .Master(2, string.Empty, Pml.Style("bodyStyle", Pml.Level(1, Pml.AutoNum())))
            .Layout(1, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), master: 1)
            .Layout(2, Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty)), master: 2);
        for (int i = 0; i < 6; i++)
        {
            deck.Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.TextBody("item")), layout: (i % 2) + 1);
        }

        string normal = Convert(deck);
        string tiny = Convert(deck, limits: new PptxLimits { MaxLayoutCacheEntries = 1, MaxMasterCacheEntries = 1 });

        Assert.Contains("- item", normal, StringComparison.Ordinal);
        Assert.Contains("1. item", normal, StringComparison.Ordinal);
        Assert.Equal(normal, tiny);
    }

    // Numbering (PS-LST-03).
    [Fact]
    public void PS_LST_03_AutoNumberedParagraphsCountFromOne()
    {
        string markdown = OneBox(Pml.Para("a", Pml.AutoNum()), Pml.Para("b", Pml.AutoNum()), Pml.Para("c", Pml.AutoNum()));

        Assert.Equal("# Slide 1\n\n1. a\n2. b\n3. c\n", markdown);
    }

    [Fact]
    public void PS_LST_03_StartAtGivesTheFirstNumber()
    {
        string markdown = OneBox(Pml.Para("a", Pml.AutoNum(startAt: 5)), Pml.Para("b", Pml.AutoNum(startAt: 5)));

        Assert.Equal("# Slide 1\n\n5. a\n6. b\n", markdown);
    }

    [Theory]
    [InlineData("arabicPlain")]
    [InlineData("arabicParenR")]
    [InlineData("arabicParenBoth")]
    [InlineData("romanLcPeriod")]
    [InlineData("romanUcPeriod")]
    [InlineData("alphaLcPeriod")]
    [InlineData("alphaUcParenR")]
    [InlineData("circleNumDbPlain")]
    [InlineData("arabic1Minus")]
    public void PS_LST_03_EveryNumberingSchemeIsWrittenAsADecimalNumber(string scheme)
    {
        string markdown = OneBox(Pml.Para("a", Pml.AutoNum(scheme)), Pml.Para("b", Pml.AutoNum(scheme)));

        Assert.Equal("# Slide 1\n\n1. a\n2. b\n", markdown);
    }

    [Fact]
    public void PS_LST_03_ARunOfNumbersEndsWhenTheSchemeOrTheStartValueChanges()
    {
        string markdown = OneBox(
            Pml.Para("a", Pml.AutoNum()),
            Pml.Para("b", Pml.AutoNum()),
            Pml.Para("c", Pml.AutoNum("arabicPeriod", 4)),
            Pml.Para("d", Pml.AutoNum("arabicPeriod", 4)),
            Pml.Para("e", Pml.AutoNum("romanLcPeriod", 4)),
            Pml.Para("f", Pml.AutoNum("romanLcPeriod", 4)));

        Assert.Equal("# Slide 1\n\n1. a\n2. b\n4. c\n5. d\n4. e\n5. f\n", markdown);
    }

    [Fact]
    public void PS_LST_03_AParagraphWithoutANumberAtTheSameLevelEndsTheRun()
    {
        string markdown = OneBox(Pml.Para("a", Pml.AutoNum()), Pml.Para("b", Pml.AutoNum()), Pml.Para("bullet", Pml.BulletChar), Pml.Para("c", Pml.AutoNum()));

        Assert.Equal("# Slide 1\n\n1. a\n2. b\n\n- bullet\n\n1. c\n", markdown);
    }

    [Fact]
    public void PS_LST_03_AParagraphAtADeeperLevelDoesNotEndTheRun()
    {
        string markdown = OneBox(
            Pml.Para("a", Pml.AutoNum()),
            Pml.Para("sub", Pml.BulletChar, "lvl=\"1\""),
            Pml.Para("b", Pml.AutoNum()));

        Assert.Equal("# Slide 1\n\n1. a\n   - sub\n2. b\n", markdown);
    }

    [Fact]
    public void PS_LST_03_AParagraphAtAShallowerLevelRestartsTheNumbersBelowIt()
    {
        string markdown = OneBox(
            Pml.Para("a", Pml.AutoNum()),
            Pml.Para("a1", Pml.AutoNum(), "lvl=\"1\""),
            Pml.Para("a2", Pml.AutoNum(), "lvl=\"1\""),
            Pml.Para("b", Pml.AutoNum()),
            Pml.Para("b1", Pml.AutoNum(), "lvl=\"1\""));

        Assert.Equal("# Slide 1\n\n1. a\n   1. a1\n   2. a2\n2. b\n   1. b1\n", markdown);
    }

    [Fact]
    public void PS_LST_03_ParagraphWithoutTextDoesNotEndTheRunOrTakeANumber()
    {
        string markdown = OneBox(Pml.Para("a", Pml.AutoNum()), Pml.Para(" ", Pml.AutoNum()), Pml.Para("c", Pml.AutoNum()), Pml.Para(" "), Pml.Para("d", Pml.AutoNum()));

        Assert.Equal("# Slide 1\n\n1. a\n2. c\n3. d\n", markdown);
    }

    [Fact]
    public void PS_LST_03_NumbersAreCountedForEachTextBody()
    {
        string markdown = Convert(new DeckBuilder().Slide(
            Pml.Box(Pml.Para("a", Pml.AutoNum()), Pml.Para("b", Pml.AutoNum()))
            + Pml.Box(Pml.Para("c", Pml.AutoNum()))));

        Assert.Equal("# Slide 1\n\n1. a\n2. b\n\n1) c\n", markdown);
    }

    [Fact]
    public void PS_LST_03_InheritedNumberingCountsLikeOwnNumbering()
    {
        DeckBuilder deck = BodyDeck(bodyStyle: Pml.Level(1, Pml.AutoNum("romanLcPeriod", 3)));
        deck.Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty, Pml.Para("a"), Pml.Para("b"), Pml.Para("c", Pml.NoBullet), Pml.Para("d"))));

        Assert.Equal("# Slide 1\n\n3. item\n\n# Slide 2\n\n3. a\n4. b\n\nc\n\n3. d\n", Convert(deck));
    }

    // Levels (PS-LST-04).
    [Fact]
    public void PS_LST_04_LevelNestsTheItem()
    {
        string markdown = OneBox(
            Pml.Para("a", Pml.BulletChar),
            Pml.Para("a1", Pml.BulletChar, "lvl=\"1\""),
            Pml.Para("a11", Pml.BulletChar, "lvl=\"2\""),
            Pml.Para("b", Pml.BulletChar));

        Assert.Equal("# Slide 1\n\n- a\n  - a1\n    - a11\n- b\n", markdown);
    }

    [Fact]
    public void PS_LST_04_LevelAboveEightIsLevelEight()
    {
        string markdown = OneBox(
            Pml.Para("top", Pml.BulletChar),
            Pml.Para("eight", Pml.BulletChar, "lvl=\"8\""),
            Pml.Para("nine", Pml.BulletChar, "lvl=\"9\""),
            Pml.Para("huge", Pml.BulletChar, "lvl=\"4000000000\""));

        Assert.Equal("# Slide 1\n\n- top\n  - eight\n  - nine\n  - huge\n", markdown);
    }

    [Fact]
    public void PS_LST_04_ListStyleLevelsFollowTheLevelOfTheParagraph()
    {
        string lst = Pml.Level(1, Pml.BulletChar) + Pml.Level(2, Pml.AutoNum());
        string markdown = Convert(new DeckBuilder().Slide(Pml.Shape(null, Pml.BodyOf(lst, Pml.Para("a"), Pml.Para("b", properties: "lvl=\"1\""), Pml.Para("c", properties: "lvl=\"1\"")))));

        Assert.Equal("# Slide 1\n\n- a\n  1. b\n  2. c\n", markdown);
    }

    // Lists and slides (PS-LST-05).
    [Fact]
    public void PS_LST_05_ListsOfTwoShapesAreTwoLists()
    {
        string markdown = Convert(new DeckBuilder().Slide(
            Pml.Box(Pml.Para("a", Pml.BulletChar), Pml.Para("b", Pml.BulletChar))
            + Pml.Box(Pml.Para("c", Pml.BulletChar))));

        Assert.Equal("# Slide 1\n\n- a\n- b\n\n* c\n", markdown);
    }

    [Fact]
    public void PS_LST_05_AListDoesNotContinueIntoTheNextSlide()
    {
        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Box(Pml.Para("a", Pml.BulletChar), Pml.Para("a1", Pml.BulletChar, "lvl=\"1\"")))
            .Slide(Pml.Box(Pml.Para("b1", Pml.BulletChar, "lvl=\"1\""), Pml.Para("b", Pml.BulletChar)));

        Assert.Equal("# Slide 1\n\n- a\n  - a1\n\n# Slide 2\n\n- b1\n- b\n", Convert(deck));
    }

    [Fact]
    public void PS_LST_05_AListInAGroupIsWrittenWhereTheGroupStands()
    {
        string shapes = Pml.Box(Pml.Para("before", Pml.BulletChar))
            + Pml.Group(Pml.Group(Pml.Box(Pml.Para("deep", Pml.BulletChar))), Pml.Box(Pml.Para("after", Pml.NoBullet)))
            + Pml.Box(Pml.P(Pml.R("last")));

        Assert.Equal("# Slide 1\n\n- before\n\n* deep\n\nafter\n\nlast\n", Convert(new DeckBuilder().Slide(shapes)));
    }

    [Fact]
    public void PS_LST_05_SlideRangeWritesTheBytesOfTheSlideInTheFullConversion()
    {
        DeckBuilder deck = new DeckBuilder()
            .Master(1, string.Empty, Pml.Style("bodyStyle", Pml.Level(1, Pml.BulletChar) + Pml.Level(2, Pml.AutoNum())))
            .Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty, Pml.Para("a"), Pml.Para("a1", properties: "lvl=\"1\""))))
            .Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty, Pml.Para("b1", properties: "lvl=\"1\""), Pml.Para("b2", properties: "lvl=\"1\""), Pml.Para("b"))))
            .Slide(Pml.Box(Pml.Para("c", Pml.AutoNum())));

        string all = Convert(deck);
        string second = Convert(deck, new PptxMarkdownOptions { Slides = new SlideRange(2, 2) });
        string third = Convert(deck, new PptxMarkdownOptions { Slides = new SlideRange(3, 3) });

        Assert.Contains("# Slide 2\n\n1. b1\n2. b2\n\n- b\n", all, StringComparison.Ordinal);
        Assert.Contains(second.TrimEnd('\n'), all, StringComparison.Ordinal);
        Assert.Contains(third.TrimEnd('\n'), all, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(64)]
    public void PS_LST_05_ReadSizeDoesNotChangeTheLists(int readSize)
    {
        DeckBuilder deck = BodyDeck(bodyStyle: Pml.Level(1, Pml.AutoNum("alphaUcParenR", 2)) + Pml.Level(2, Pml.BulletChar));
        deck.Slide(Pml.Shape("type=\"body\" idx=\"1\"", Pml.BodyOf(string.Empty, Pml.Para("a"), Pml.Para("b", properties: "lvl=\"1\""), Pml.Para("c"))));

        string reference = Convert(deck);

        Assert.Contains("2. a", reference, StringComparison.Ordinal);
        Assert.Equal(reference, Convert(deck, limits: new PptxLimits { LexerReadSize = readSize }));
    }
}

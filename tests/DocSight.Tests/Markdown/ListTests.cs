using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;

namespace DocSight.Tests.Markdown;

public sealed class ListTests
{
    // numId 1 is the bullet list of the standard part and numId 2 is the decimal list.
    private const int Bullets = 1;
    private const int Decimals = 2;

    private static string Item(int numId, int ilvl, string text) => PWith(NumPr(numId, ilvl), R(text));

    private static string Convert(string body, string? numbering = null, string? styles = null) =>
        Md.Convert(body, styles, numbering: numbering ?? BulletAndDecimal());

    // One definition with the given levels and one numbering instance, numId 1, for it.
    private static string One(string levels) => Part(Abstract(0, levels) + Num(1, 0));

    // ---- MD-LST-01 ----

    [Fact]
    public void MD_LST_01_BulletLevelRendersADashAndDecimalLevelRendersANumber()
    {
        string markdown = Convert(Item(Bullets, 0, "bullet") + Item(Bullets, 0, "second") + PT("break") + Item(Decimals, 0, "one") + Item(Decimals, 0, "two"));

        Assert.Equal("- bullet\n- second\n\nbreak\n\n1. one\n2. two\n", markdown);
    }

    [Fact]
    public void MD_LST_01_NoneFormatIsAParagraph()
    {
        string markdown = Convert(Item(1, 0, "plain") + Item(1, 1, "marked"), One(Level(0, "none") + Level(1, "bullet")));

        Assert.Equal("plain\n\n- marked\n", markdown);
    }

    [Fact]
    public void MD_LST_01_UnknownFormatRendersAsDecimal()
    {
        string markdown = Convert(Item(1, 0, "a") + Item(1, 0, "b"), One(Level(0, "ordinal", "%1.")));

        Assert.Equal("1. a\n2. b\n", markdown);
    }

    [Fact]
    public void MD_LST_01_NumberingInstanceThatIsNotDefinedIsAParagraph()
    {
        string markdown = Convert(Item(9, 0, "text") + PWith(NumPr(0, 0), R("zero")));

        Assert.Equal("text\n\nzero\n", markdown);
    }

    [Fact]
    public void MD_LST_01_NumberingInstanceWithoutItsDefinitionIsAParagraph()
    {
        string markdown = Convert(Item(1, 0, "text"), Part(Num(1, 7)));

        Assert.Equal("text\n", markdown);
    }

    [Fact]
    public void MD_LST_01_DocumentWithoutANumberingPartHasNoLists()
    {
        string markdown = Md.Convert(Item(1, 0, "text"));

        Assert.Equal("text\n", markdown);
    }

    // ---- MD-LST-02 ----

    [Fact]
    public void MD_LST_02_ListAfterAnInterruptionContinuesTheCount()
    {
        string markdown = Convert(Item(Decimals, 0, "One") + PT("Interrupting paragraph.") + Item(Decimals, 0, "Two continues"));

        Assert.Equal("1. One\n\nInterrupting paragraph.\n\n2. Two continues\n", markdown);
    }

    [Fact]
    public void MD_LST_02_DeeperLevelsRestartWhenAHigherLevelIsUsed()
    {
        string markdown = Convert(Item(Decimals, 0, "A") + Item(Decimals, 1, "a1") + Item(Decimals, 1, "a2") + Item(Decimals, 0, "B") + Item(Decimals, 1, "b1"));

        Assert.Equal("1. A\n   1. a1\n   2. a2\n2. B\n   1. b1\n", markdown);
    }

    [Fact]
    public void MD_LST_02_RestartValueZeroNeverRestartsTheLevel()
    {
        string numbering = One(Level(0) + Level(1, restart: 0));

        string markdown = Convert(Item(1, 0, "A") + Item(1, 1, "a1") + Item(1, 0, "B") + Item(1, 1, "b1"), numbering);

        Assert.Equal("1. A\n   1. a1\n2. B\n\n   2. b1\n", markdown);
    }

    [Fact]
    public void MD_LST_02_RestartValueCountsFromOneAndIgnoresLevelsBelowIt()
    {
        // Level 2 restarts only when level 1 is used (lvlRestart 1). Using level 2 (index 1) does not restart level 3.
        string numbering = One(Level(0) + Level(1) + Level(2, restart: 1));

        string markdown = Convert(Item(1, 0, "A") + Item(1, 1, "a") + Item(1, 2, "x") + Item(1, 1, "b") + Item(1, 2, "y") + Item(1, 0, "B") + Item(1, 1, "c") + Item(1, 2, "z"), numbering);

        Assert.Equal("1. A\n   1. a\n      1. x\n   2. b\n\n      2. y\n2. B\n   1. c\n      1. z\n", markdown);
    }

    // CommonMark, list items: an ordered item that interrupts a paragraph must start at 1, and an empty item cannot interrupt one. The first item of a
    // nested list directly follows the text of its parent item, so it needs a blank line when it breaks that rule.
    [Fact]
    public void MD_LST_07_NestedOrderedListThatDoesNotStartAtOneFollowsABlankLine()
    {
        string numbering = One(Level(0, "bullet") + Level(1, start: 3));

        string markdown = Convert(Item(1, 0, "parent") + Item(1, 1, "third") + Item(1, 1, "fourth"), numbering);

        Assert.Equal("- parent\n\n  3. third\n  4. fourth\n", markdown);
    }

    [Fact]
    public void MD_LST_07_NestedOrderedListThatStartsAtOneNeedsNoBlankLine()
    {
        string markdown = Convert(Item(1, 0, "parent") + Item(1, 1, "first"), One(Level(0, "bullet") + Level(1)));

        Assert.Equal("- parent\n  1. first\n", markdown);
    }

    [Fact]
    public void MD_LST_07_NestedEmptyItemFollowsABlankLine()
    {
        string markdown = Convert(Item(1, 0, "parent") + PWith(NumberingXml.NumPr(1, 1)), One(Level(0, "bullet") + Level(1, "bullet")));

        Assert.Equal("- parent\n\n  -\n", markdown);
    }

    [Fact]
    public void MD_LST_02_StartValueOfTheLevelIsTheFirstNumber()
    {
        string markdown = Convert(Item(1, 0, "a") + Item(1, 0, "b"), One(Level(0, start: 5)));

        Assert.Equal("5. a\n6. b\n", markdown);
    }

    [Fact]
    public void MD_LST_02_StartOverrideResetsTheCounterWhenTheNumIsFirstUsed()
    {
        string numbering = Part(Abstract(0, Level(0, "lowerRoman")) + Num(4, 0) + Num(5, 0, Override(0, 4)));

        // numId 5 starts at four. numId 4 shares the counters of the definition, so it continues with five (anydoc writes I).
        string markdown = Convert(Item(5, 0, "Roman starting at four") + Item(4, 0, "Roman five") + Item(5, 0, "Roman six"), numbering);

        Assert.Equal("- iv. Roman starting at four\n\n* v. Roman five\n\n- vi. Roman six\n", markdown);
    }

    [Fact]
    public void MD_LST_02_StartOverrideAppliesOnlyOnceForEachNumAndLevel()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0, Override(0, 7)));

        string markdown = Convert(Item(1, 0, "a") + Item(1, 0, "b"), numbering);

        Assert.Equal("7. a\n8. b\n", markdown);
    }

    [Fact]
    public void MD_LST_02_CountersBelongToTheDefinitionAndNotToTheNum()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0) + Num(2, 0));

        string markdown = Convert(Item(1, 0, "a") + Item(2, 0, "b") + Item(1, 0, "c"), numbering);

        Assert.Equal("1. a\n\n2) b\n\n3. c\n", markdown);
    }

    // ---- MD-LST-03 ----

    [Theory]
    [InlineData("lowerRoman", 4, "- iv. text")]
    [InlineData("upperRoman", 9, "- IX. text")]
    [InlineData("lowerLetter", 2, "- b. text")]
    [InlineData("upperLetter", 26, "- Z. text")]
    [InlineData("lowerLetter", 27, "- aa. text")]
    [InlineData("upperLetter", 703, "- AAA. text")]
    [InlineData("lowerRoman", 3999, "- mmmcmxcix. text")]
    [InlineData("lowerRoman", 4000, "- 4000\\. text")]
    public void MD_LST_03_RomanAndAlphabeticLevelsAreBulletsWithTheLiteralMarker(string format, int start, string expected)
    {
        string markdown = Convert(Item(1, 0, "text"), One(Level(0, format, start: start)));

        Assert.Equal(expected + "\n", markdown);
    }

    // ---- MD-LST-04 ----

    [Fact]
    public void MD_LST_04_CompositeMarkerShowsTheNumbersOfTheHigherLevels()
    {
        string numbering = One(Level(0) + Level(1, text: "%1.%2"));

        string markdown = Convert(Item(1, 0, "A") + Item(1, 1, "x") + Item(1, 1, "y") + Item(1, 0, "B") + Item(1, 1, "z"), numbering);

        Assert.Equal("1. A\n   - 1.1 x\n   - 1.2 y\n2. B\n   - 2.1 z\n", markdown);
    }

    [Fact]
    public void MD_LST_04_MarkerThatDiffersFromTheDefaultIsALiteralBullet()
    {
        string numbering = One(Level(0, text: "(%1)") + Level(1, "lowerLetter", "(%2)"));

        string markdown = Convert(Item(1, 0, "A") + Item(1, 1, "x"), numbering);

        Assert.Equal("- (1) A\n  - (a) x\n", markdown);
    }

    [Fact]
    public void MD_LST_04_LegalNumberingShowsHigherLevelsAsDecimal()
    {
        string numbering = One(Level(0, "upperRoman", "%1.") + Level(1, "decimal", "%1.%2", legal: true) + Level(2, "decimal", "%1.%2.%3"));

        string markdown = Convert(Item(1, 0, "A") + Item(1, 0, "B") + Item(1, 1, "x") + Item(1, 2, "y"), numbering);

        Assert.Equal("- I. A\n- II. B\n  - 2.1 x\n    - II.1.1 y\n", markdown);
    }

    [Fact]
    public void MD_LST_04_MarkerIsEscapedLikeTextAndLosesControlCharacters()
    {
        string numbering = One(Level(0, text: "*%1*&#9;"));

        string markdown = Convert(Item(1, 0, "text"), numbering);

        Assert.Equal("- \\*1\\* text\n", markdown);
    }

    [Fact]
    public void MD_LST_04_LevelTextWithoutPlaceholderIsTheLiteralMarker()
    {
        string markdown = Convert(Item(1, 0, "text"), One(Level(0, text: "Step")));

        Assert.Equal("- Step text\n", markdown);
    }

    [Fact]
    public void MD_LST_04_TextOfABulletLevelIsNotAMarker()
    {
        string markdown = Convert(Item(1, 0, "text"), One(Level(0, "bullet", "o")));

        Assert.Equal("- text\n", markdown);
    }

    // ---- MD-LST-05 ----

    [Fact]
    public void MD_LST_05_FirstItemIsTheRootWhateverItsLevel()
    {
        string markdown = Convert(Item(Decimals, 2, "First (ilvl 2)") + Item(Decimals, 0, "Later (ilvl 0)") + Item(Decimals, 1, "Child"));

        Assert.Equal("1. First (ilvl 2)\n1. Later (ilvl 0)\n   1. Child\n", markdown);
    }

    [Fact]
    public void MD_LST_05_ItemThatSkipsLevelsNestsOneStep()
    {
        string markdown = Convert(Item(Bullets, 0, "a") + Item(Bullets, 3, "b") + Item(Bullets, 1, "c"));

        Assert.Equal("- a\n  - b\n  - c\n", markdown);
    }

    [Fact]
    public void MD_LST_05_ContinuationLinesAreIndentedByTheWidthOfTheMarkers()
    {
        string hardBreak = "<w:r><w:br/></w:r>";

        string markdown = Convert(PWith(NumPr(Decimals, 0), R("one"), hardBreak, R("two")) + PWith(NumPr(Decimals, 1), R("child"), hardBreak, R("more")));

        Assert.Equal("1. one\\\n   two\n   1. child\\\n      more\n", markdown);
    }

    [Fact]
    public void MD_LST_05_WideMarkerWidensTheIndentOfItsChildren()
    {
        string numbering = One(Level(0, start: 10) + Level(1, "bullet"));

        string markdown = Convert(Item(1, 0, "ten") + Item(1, 1, "child"), numbering);

        Assert.Equal("10. ten\n    - child\n", markdown);
    }

    [Fact]
    public void MD_LST_05_ChildOfALiteralMarkerItemIndentsByTheBulletAndNotByTheLabel()
    {
        string numbering = One(Level(0, "lowerRoman", "%1)", start: 4) + Level(1, "bullet"));
        string hardBreak = "<w:r><w:br/></w:r>";

        string markdown = Convert(PWith(NumPr(1, 0), R("one"), hardBreak, R("two")) + Item(1, 1, "child"), numbering);

        Assert.Equal("- iv) one\\\n  two\n  - child\n", markdown);
    }

    [Fact]
    public void MD_LST_05_LevelAboveEightCountsAsLevelEight()
    {
        string markdown = Convert(Item(Bullets, 0, "a") + Item(Bullets, 99, "deep"));

        Assert.Equal("- a\n  - deep\n", markdown);
    }

    // ---- MD-LST-07 ----

    [Fact]
    public void MD_LST_07_ItemsOfOneListAreTightAndNestedListsDoNotMakeThemLoose()
    {
        string markdown = Convert(Item(Bullets, 0, "a") + Item(Bullets, 1, "b") + Item(Bullets, 0, "c"));

        Assert.Equal("- a\n  - b\n- c\n", markdown);
    }

    // ---- MD-LST-08 ----

    [Fact]
    public void MD_LST_08_UnnumberedParagraphEndsTheListEvenWhenItIsIndented()
    {
        string markdown = Convert(Item(Bullets, 0, "a") + PWith("<w:ind w:left=\"720\"/>", R("indented")) + Item(Bullets, 0, "b"));

        Assert.Equal("- a\n\nindented\n\n- b\n", markdown);
    }

    [Fact]
    public void MD_LST_08_ParagraphWithoutTextIsNoBlockAndDoesNotEndTheList()
    {
        string markdown = Convert(Item(Bullets, 0, "a") + "<w:p/>" + PT("   ") + Item(Bullets, 0, "b"));

        Assert.Equal("- a\n- b\n", markdown);
    }

    [Fact]
    public void MD_LST_08_TableEndsTheListAndListAfterItStartsFresh()
    {
        string table = Tbl.Table(Tbl.Row("cell", "two"));

        string markdown = Convert(Item(Bullets, 0, "a") + Item(Bullets, 1, "child") + table + Item(Bullets, 1, "after"));

        Assert.Equal("- a\n  - child\n\n|  |  |\n| --- | --- |\n| cell | two |\n\n- after\n", markdown);
    }

    [Fact]
    public void MD_LST_08_HeadingEndsTheList()
    {
        string markdown = Convert(Item(Bullets, 0, "a") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Title")) + Item(Bullets, 0, "b"), styles: StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")));

        Assert.Equal("- a\n\n# Title\n\n- b\n", markdown);
    }

    // ---- MD-LST-09 ----

    [Fact]
    public void MD_LST_09_AdjacentBulletListsOfDifferentNumsAlternateTheBulletCharacter()
    {
        string numbering = Part(Abstract(0, Levels("bullet")) + Num(1, 0) + Num(2, 0) + Num(3, 0));

        string markdown = Convert(Item(1, 0, "a") + Item(1, 0, "b") + Item(2, 0, "c") + Item(3, 0, "d"), numbering);

        Assert.Equal("- a\n- b\n\n* c\n\n- d\n", markdown);
    }

    [Fact]
    public void MD_LST_09_AdjacentOrderedListsAlternateTheDelimiter()
    {
        string numbering = Part(Abstract(0, Level(0)) + Abstract(1, Level(0, start: 10)) + Num(1, 0) + Num(2, 1));

        string markdown = Convert(Item(1, 0, "Two-one") + Item(2, 0, "Ten-start"), numbering);

        Assert.Equal("1. Two-one\n\n10) Ten-start\n", markdown);
    }

    [Fact]
    public void MD_LST_09_BulletListNextToAnOrderedListNeedsNoAlternation()
    {
        string markdown = Convert(Item(Bullets, 0, "a") + Item(Decimals, 0, "b"));

        Assert.Equal("- a\n\n1. b\n", markdown);
    }

    [Fact]
    public void MD_LST_09_NestedListsOfDifferentNumsAlternateToo()
    {
        string numbering = Part(Abstract(0, Levels("bullet")) + Num(1, 0) + Num(2, 0));

        string markdown = Convert(Item(1, 0, "root") + Item(1, 1, "a") + Item(2, 1, "b"), numbering);

        Assert.Equal("- root\n  - a\n\n  * b\n", markdown);
    }

    // ---- MD-LST-10 ----

    [Fact]
    public void MD_LST_10_EmptyItemKeepsItsMarkerAndItsNumber()
    {
        string markdown = Convert(Item(Decimals, 0, "a") + PWith(NumPr(Decimals, 0)) + Item(Decimals, 0, " ") + Item(Decimals, 0, "d") + Item(Bullets, 0, "") + Item(Bullets, 0, "e"));

        Assert.Equal("1. a\n2.\n3.\n4. d\n\n-\n- e\n", markdown);
    }

    // ---- MD-LST-11 ----

    [Theory]
    [InlineData(999_999_999, "999999999. text")]
    [InlineData(1_000_000_000, "- 1000000000\\. text")]
    [InlineData(int.MaxValue, "- 2147483647\\. text")]
    public void MD_LST_11_NumberAboveNineDigitsIsALiteralMarker(int start, string expected)
    {
        string markdown = Convert(Item(1, 0, "text"), One(Level(0, start: start)));

        Assert.Equal(expected + "\n", markdown);
    }

    [Fact]
    public void MD_LST_11_CounterStaysAtTheLargestNumberAndNeverOverflows()
    {
        string markdown = Convert(Item(1, 0, "a") + Item(1, 0, "b") + Item(1, 0, "c"), One(Level(0, start: int.MaxValue)));

        Assert.Equal("- 2147483647\\. a\n- 2147483647\\. b\n- 2147483647\\. c\n", markdown);
    }

    // ---- MD-LST-13 ----

    private static string NumberedStyles() => StyleXml.StylesPart(
        StyleXml.Style("Normal", isDefault: true, name: "Normal")
        + StyleXml.Style("ListA", name: "List A", paragraphProperties: NumPr(1))
        + StyleXml.Style("ListB", name: "List B", paragraphProperties: NumPr(1, 3))
        + StyleXml.Style("ListChild", name: "List Child", basedOn: "ListA")
        + StyleXml.Style("Off", name: "Off", basedOn: "ListA", paragraphProperties: NumPr(0))
        + StyleXml.Style("Heading1", name: "heading 1", paragraphProperties: NumPr(1)));

    private static string StyledItem(string style, string text, string direct = "") => PWith($"<w:pStyle w:val=\"{style}\"/>{direct}", R(text));

    [Fact]
    public void MD_LST_13_ParagraphStyleCarriesTheNumbering()
    {
        string numbering = One(Level(0) + Level(1, "bullet", pStyle: "ListChild"));

        string markdown = Convert(StyledItem("ListA", "a") + StyledItem("ListChild", "child") + StyledItem("ListA", "b"), numbering, NumberedStyles());

        Assert.Equal("1. a\n   - child\n2. b\n", markdown);
    }

    [Fact]
    public void MD_LST_13_IlvlOfTheStyleIsIgnored()
    {
        string markdown = Convert(StyledItem("ListB", "a") + StyledItem("ListB", "b"), One(Level(0) + Level(3, "bullet")), NumberedStyles());

        Assert.Equal("1. a\n2. b\n", markdown);
    }

    [Fact]
    public void MD_LST_13_StyleBasedOnABoundStyleKeepsItsLevel()
    {
        string styles = StyleXml.StylesPart(
            StyleXml.Style("Normal", isDefault: true, name: "Normal")
            + StyleXml.Style("ListA", name: "List A", paragraphProperties: NumPr(1))
            + StyleXml.Style("ListChild", name: "List Child", basedOn: "ListA")
            + StyleXml.Style("ListChildBold", name: "List Child Bold", basedOn: "ListChild"));
        string numbering = One(Level(0) + Level(1, "bullet", pStyle: "ListChild"));

        string markdown = Convert(StyledItem("ListA", "a") + StyledItem("ListChildBold", "child") + StyledItem("ListA", "b"), numbering, styles);

        Assert.Equal("1. a\n   - child\n2. b\n", markdown);
    }

    [Fact]
    public void MD_LST_13_DirectNumPrMergesWithTheStyleProperty()
    {
        // A direct ilvl keeps the style's numId. A direct numId replaces it and the level comes from the style binding or 0.
        string numbering = Part(Abstract(0, Levels()) + Abstract(1, Levels("bullet")) + Num(1, 0) + Num(2, 1));

        string markdown = Convert(
            StyledItem("ListA", "a", "<w:numPr><w:ilvl w:val=\"1\"/></w:numPr>") + StyledItem("ListA", "b", "<w:numPr><w:numId w:val=\"2\"/></w:numPr>"),
            numbering,
            NumberedStyles());

        Assert.Equal("1. a\n\n- b\n", markdown);
    }

    [Fact]
    public void MD_LST_13_NumIdZeroOfTheStyleOrOfTheParagraphSwitchesNumberingOff()
    {
        string markdown = Convert(StyledItem("Off", "off") + StyledItem("ListA", "direct off", "<w:numPr><w:numId w:val=\"0\"/></w:numPr>"), One(Levels()), NumberedStyles());

        Assert.Equal("off\n\ndirect off\n", markdown);
    }

    [Fact]
    public void MD_LST_13_StyleThatInheritsNumberingGetsItFromTheBasedOnChain()
    {
        string markdown = Convert(StyledItem("ListChild", "a") + StyledItem("ListChild", "b"), One(Levels()), NumberedStyles());

        Assert.Equal("1. a\n2. b\n", markdown);
    }

    [Fact]
    public void MD_BLK_13_ParagraphWithoutStyleUsesTheNumberingOfTheDefaultStyle()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", isDefault: true, name: "Normal", paragraphProperties: NumPr(1)));

        string markdown = Convert(PT("a") + PT("b"), One(Levels()), styles);

        Assert.Equal("1. a\n2. b\n", markdown);
    }

    // ---- MD-LST-14 ----

    [Fact]
    public void MD_LST_14_NumStyleLinkTakesTheLevelsOfTheLinkedDefinition()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Outline", type: "numbering", name: "Outline", paragraphProperties: NumPr(2)));
        string numbering = Part(
            Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"Outline\"/>")
            + Abstract(1, Levels(), "<w:styleLink w:val=\"Outline\"/>")
            + Num(1, 0)
            + Num(2, 1));

        string markdown = Convert(Item(1, 0, "a") + Item(1, 0, "b"), numbering, styles);

        Assert.Equal("1. a\n2. b\n", markdown);
    }

    [Fact]
    public void MD_LST_14_NumStyleLinkWithoutNumberingStyleKeepsItsOwnLevels()
    {
        string numbering = Part(Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"Missing\"/>") + Num(1, 0));

        string markdown = Convert(Item(1, 0, "a"), numbering);

        Assert.Equal("- a\n", markdown);
    }

    [Fact]
    public void MD_LST_14_NumStyleLinkCycleKeepsTheOwnLevelsAndDoesNotThrow()
    {
        string styles = StyleXml.StylesPart(
            StyleXml.Style("A", type: "numbering", name: "A", paragraphProperties: NumPr(2))
            + StyleXml.Style("B", type: "numbering", name: "B", paragraphProperties: NumPr(1)));
        string numbering = Part(
            Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"A\"/>")
            + Abstract(1, Levels(), "<w:numStyleLink w:val=\"B\"/>")
            + Num(1, 0)
            + Num(2, 1));

        string markdown = Convert(Item(1, 0, "a") + PT("gap") + Item(2, 0, "b"), numbering, styles);

        Assert.Equal("- a\n\ngap\n\n1. b\n", markdown);
    }

    [Fact]
    public void MD_LST_14_LevelOverrideReplacesTheLevelAndIgnoresItsStart()
    {
        string replacement = Level(0, "upperLetter", "%1)", start: 9);
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0, Override(0, startOverride: 3, replacement: replacement)));

        string markdown = Convert(Item(1, 0, "a") + Item(1, 0, "b"), numbering);

        Assert.Equal("- C) a\n- D) b\n", markdown);
    }

    [Fact]
    public void MD_LST_14_LevelOverrideWithoutStartOverrideStartsAtOneAndNotAtTheStartOfTheReplacement()
    {
        string replacement = Level(0, "lowerLetter", "%1.", start: 5);
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0, Override(0, replacement: replacement)));

        string markdown = Convert(Item(1, 0, "a"), numbering);

        Assert.Equal("- a. a\n", markdown);
    }

    [Fact]
    public void MD_LST_14_LevelOverrideIgnoresTheRestartOfTheReplacement()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0, Override(1, replacement: Level(1, restart: 0))));

        string markdown = Convert(Item(1, 0, "A") + Item(1, 1, "a") + Item(1, 0, "B") + Item(1, 1, "b"), numbering);

        Assert.Equal("1. A\n   1. a\n2. B\n   1. b\n", markdown);
    }

    [Fact]
    public void MD_LST_14_LaterDefinitionWithTheSameIdWins()
    {
        string numbering = Part(Abstract(0, Levels("bullet")) + Abstract(0, Levels()) + Num(1, 0));

        string markdown = Convert(Item(1, 0, "a"), numbering);

        Assert.Equal("1. a\n", markdown);
    }

    // ---- MD-BLK-04 ----

    [Fact]
    public void MD_BLK_04_NumberedHeadingKeepsItsLevelAndShowsTheNumberLabel()
    {
        string numbering = One(Level(0, text: "%1", pStyle: "Heading1") + Level(1, text: "%1.%2", pStyle: "Heading2"));
        string styles = StyleXml.StylesPart(
            StyleXml.Style("Heading1", name: "heading 1", paragraphProperties: NumPr(1, 0)) + StyleXml.Style("Heading2", name: "heading 2", paragraphProperties: NumPr(1, 1)));

        string markdown = Convert(
            PWith("<w:pStyle w:val=\"Heading1\"/>", R("Intro")) + PWith("<w:pStyle w:val=\"Heading2\"/>", R("Scope")) + PWith("<w:pStyle w:val=\"Heading2\"/>", R("Goal")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Method")),
            numbering,
            styles);

        Assert.Equal("# 1 Intro\n\n## 1.1 Scope\n\n## 1.2 Goal\n\n# 2 Method\n", markdown);
    }

    [Fact]
    public void MD_BLK_04_HeadingLabelOfADefaultFormatKeepsItsDot()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1", paragraphProperties: NumPr(1)));

        string markdown = Convert(PWith("<w:pStyle w:val=\"Heading1\"/>", R("Intro")), One(Levels()), styles);

        Assert.Equal("# 1. Intro\n", markdown);
    }

    [Fact]
    public void MD_BLK_04_HeadingWithBulletNumberingGetsNoLabel()
    {
        string markdown = Convert(PWith("<w:pStyle w:val=\"Heading1\"/>" + NumPr(Bullets, 0), R("Intro")), styles: StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")));

        Assert.Equal("# Intro\n", markdown);
    }

    [Fact]
    public void MD_BLK_04_HeadingWithoutTextWritesNoLabelButStillAdvancesTheCounter()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1", paragraphProperties: NumPr(1)));

        string markdown = Convert(PWith("<w:pStyle w:val=\"Heading1\"/>") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Real")), One(Levels()), styles);

        Assert.Equal("# 2. Real\n", markdown);
    }

    // ---- Limits (MD-LIM-07) ----

    [Fact]
    public void MD_LIM_07_PartWithMoreAbstractDefinitionsThanTheLimitFailsWithALimitError()
    {
        string numbering = Part(string.Concat(Enumerable.Range(0, 100_000).Select(static i => Abstract(i, Level(0)))));

        DocSightException error = Assert.Throws<DocSightException>(() => Convert(Item(1, 0, "a"), numbering));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void MD_LIM_07_PartWithMoreInstancesOrOverridesThanTheLimitFailsWithALimitError()
    {
        string instances = Part(Abstract(0, Level(0)) + string.Concat(Enumerable.Range(1, 5000).Select(static i => Num(i, 0))));
        string overrides = Part(Abstract(0, Level(0)) + string.Concat(Enumerable.Range(1, 20).Select(static i => Num(i, 0, Override(0, 1, Level(0))))));
        DocxLimits small = new() { MaxLevelOverrides = 10 };

        Assert.Equal(DocSightErrorKind.LimitExceeded, Assert.Throws<DocSightException>(() => Convert(Item(1, 0, "a"), instances)).Kind);
        Assert.Equal(
            DocSightErrorKind.LimitExceeded,
            Assert.Throws<DocSightException>(() => Md.Convert(Item(1, 0, "a"), options: Options(small), numbering: overrides)).Kind);
    }

    [Fact]
    public void MD_LIM_07_PartWithMoreLevelTextThanTheArenaHoldsFailsWithALimitError()
    {
        string levels = string.Concat(Enumerable.Range(0, 9).Select(static i => Level(i, text: new string('x', 90) + "%1")));
        string numbering = Part(string.Concat(Enumerable.Range(0, 1000).Select(i => Abstract(i, levels))));

        DocSightException error = Assert.Throws<DocSightException>(() => Convert(Item(1, 0, "a"), numbering));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void MD_LIM_07_LevelTextWithTenThousandPlaceholdersGivesAMarkerOfBoundedLength()
    {
        string numbering = One(Level(0, text: string.Concat(Enumerable.Repeat("%1", 10_000))));

        string markdown = Convert(Item(1, 0, "text"), numbering);

        Assert.StartsWith("- 1111", markdown, StringComparison.Ordinal);
        Assert.True(markdown.Length < 100, markdown);
    }

    [Fact]
    public void MD_LIM_07_LevelTextLongerThanTheCapIsCutAtACharacterBoundary()
    {
        string numbering = One(Level(0, text: new string('é', 200)));

        string markdown = Convert(Item(1, 0, "text"), numbering);

        Assert.Equal("- " + new string('é', 32) + " text\n", markdown);
    }

    // ---- Block ordinals (MD-ORD-02) ----

    [Fact]
    public void MD_ORD_02_EveryListItemAtAnyDepthIsABlockOfItsOwn()
    {
        var log = new BlockLog();

        string markdown = Md.Convert(PT("p") + Item(Decimals, 0, "a") + Item(Decimals, 1, "b") + Item(Decimals, 0, "c") + PT("q"), options: Options(observer: log), numbering: BulletAndDecimal());

        Assert.Equal("p\n\n1. a\n   1. b\n2. c\n\nq\n", markdown);
        Assert.Equal(
            [(0, "Paragraph"), (1, "ListItem"), (2, "ListItem"), (3, "ListItem"), (4, "Paragraph")],
            log.Blocks.Select(static b => (b.Ordinal, b.Kind.ToString())));
        Assert.Equal(markdown.IndexOf("1. a", StringComparison.Ordinal), log.Blocks[1].Offset);
    }

    [Fact]
    public void MD_ORD_02_EmptyListItemIsABlockAndAListItemInATableCellIsNot()
    {
        var log = new BlockLog();
        string cell = Tbl.Table(Tbl.Tr(Tbl.Tc(Item(Bullets, 0, "in cell")), Tbl.Tc(PT("x"))));

        Md.Convert(Item(Decimals, 0, "a") + PWith(NumPr(Decimals, 0)) + cell + PT("after"), options: Options(observer: log), numbering: BulletAndDecimal());

        Assert.Equal(
            [(0, "ListItem"), (1, "ListItem"), (2, "Table"), (3, "Paragraph")],
            log.Blocks.Select(static b => (b.Ordinal, b.Kind.ToString())));
    }

    // ---- Deviation sidecar ----

    [Fact]
    public void MD_LST_02_SidecarReportsTheMarkerThatAnydocWritesFromItsCountersPerNum()
    {
        string numbering = Part(Abstract(0, Level(0, "lowerRoman")) + Num(4, 0) + Num(5, 0, Override(0, 4)));

        (string markdown, string[] sidecar) = ConvertWithDeviations(Item(5, 0, "Roman starting at four") + Item(4, 0, "Roman five"), numbering: numbering);

        Assert.Equal("- iv. Roman starting at four\n\n* v. Roman five\n", markdown);
        Assert.Equal(["""{"rule":"MD-LST-02","kind":"replaced-text","text":"i. Roman five","with":"v. Roman five"}"""], sidecar);
    }

    [Fact]
    public void MD_LST_02_SidecarReportsTheNumberLabelOfAHeadingThatAnydocCountsPerNum()
    {
        string numbering = Part(Abstract(0, Level(0, text: "%1.")) + Num(1, 0) + Num(2, 0));
        string heading = "<w:pStyle w:val=\"Heading1\"/>";
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

        (string markdown, string[] sidecar) = ConvertWithDeviations(
            PWith(heading + NumPr(1, 0), R("First")) + PWith(heading + NumPr(2, 0), R("Second")), styles, numbering);

        Assert.Equal("# 1. First\n\n# 2. Second\n", markdown);
        Assert.Equal(["""{"rule":"MD-LST-02","kind":"replaced-text","text":"1. Second","with":"2. Second"}"""], sidecar);
    }

    [Fact]
    public void MD_LST_14_SidecarReportsTheMarkerOfADefinitionThatAnydocDoesNotLink()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Outline", type: "numbering", name: "Outline"));
        string numbering = Part(
            Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"Outline\"/>")
            + Abstract(1, Level(0, text: "%1"), "<w:styleLink w:val=\"Outline\"/>")
            + Num(1, 0));

        (string markdown, string[] sidecar) = ConvertWithDeviations(Item(1, 0, "First item"), styles, numbering);

        Assert.Equal("- 1 First item\n", markdown);
        Assert.Equal(["""{"rule":"MD-LST-14","kind":"replaced-text","text":"First item","with":"1 First item"}"""], sidecar);
    }

    [Fact]
    public void MD_LST_05_SidecarReportsTheItemsThatAnydocLosesBelowALiteralMarker()
    {
        string numbering = One(Level(0, "lowerRoman", "%1)", start: 4) + Level(1, "bullet") + Level(2, "bullet"));

        (string markdown, string[] sidecar) = ConvertWithDeviations(Item(1, 0, "one") + Item(1, 1, "child") + Item(1, 2, "grandchild") + Item(1, 0, "two") + Item(1, 1, "child two"), numbering: numbering);

        Assert.Equal("- iv) one\n  - child\n    - grandchild\n- v) two\n  - child two\n", markdown);
        Assert.Equal(
            [
                """{"rule":"MD-LST-05","kind":"structure","feature":"list_items_unordered","delta":2}""",
                """{"rule":"MD-LST-05","kind":"structure","feature":"list_max_depth","delta":1}""",
            ],
            sidecar);
    }

    [Fact]
    public void MD_LST_05_SidecarReportsTheEmptyParentItemThatAnydocAddsForAFirstItemThatIsDeeperThanTheRun()
    {
        (string markdown, string[] sidecar) = ConvertWithDeviations(Item(Bullets, 2, "deep first") + Item(Bullets, 0, "shallow"), numbering: BulletAndDecimal());

        Assert.Equal("- deep first\n- shallow\n", markdown);
        Assert.Equal(
            [
                """{"rule":"MD-LST-05","kind":"structure","feature":"list_items_unordered","delta":-1}""",
                """{"rule":"MD-LST-05","kind":"structure","feature":"list_max_depth","delta":-1}""",
            ],
            sidecar);
    }

    [Fact]
    public void MD_LST_05_SidecarReportsNothingForAShortLiteralMarker()
    {
        string numbering = One(Level(0, "lowerLetter", "%1.") + Level(1, "bullet"));

        (_, string[] sidecar) = ConvertWithDeviations(Item(1, 0, "one") + Item(1, 1, "child"), numbering: numbering);

        Assert.Empty(sidecar);
    }

    [Fact]
    public void MD_TBL_08_SidecarCountsTheListItemsOfAnUnwrappedLayoutTable()
    {
        (string markdown, string[] sidecar) = ConvertWithDeviations(Tbl.Table(Tbl.Tr(Tbl.Tc(Item(Bullets, 0, "a") + Item(Decimals, 0, "b")))), numbering: BulletAndDecimal());

        Assert.Equal("- a\n\n1. b\n", markdown);
        Assert.Equal(
            [
                """{"rule":"MD-TBL-08","kind":"structure","feature":"list_items_unordered","delta":1}""",
                """{"rule":"MD-TBL-08","kind":"structure","feature":"list_items_ordered","delta":1}""",
                """{"rule":"MD-TBL-08","kind":"structure","feature":"tables","delta":-1}""",
                """{"rule":"MD-TBL-08","kind":"structure","feature":"table_cells","delta":-2}""",
                """{"rule":"MD-TBL-08","kind":"structure","feature":"table_header_rows","delta":-1}""",
            ],
            sidecar);
    }

    // ---- Malicious input ----

    [Fact]
    public void MD_LIM_07_LevelIndexNinetyNineAndAMaximumStartDoNotBreakTheOutput()
    {
        string numbering = One(string.Concat(Enumerable.Range(0, 9).Select(static i => Level(i, start: int.MaxValue))));

        string markdown = Convert(Item(1, 99, "a") + Item(1, 0, "b") + Item(1, 8, "c"), numbering);

        Assert.Equal("- 2147483647\\. a\n- 2147483647\\. b\n" + new string((char)32, 2) + "- 2147483647\\. c\n", markdown);
    }
}

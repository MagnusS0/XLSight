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

    private const string Heading1 = "<w:pStyle w:val=\"Heading1\"/>";

    private static string Item(int numId, int ilvl, string text) => PWith(NumPr(numId, ilvl), R(text));

    // A null numbering uses the standard part with the bullet and the decimal list.
    private static string Convert(string body, string? numbering = null, string? styles = null) =>
        Md.Convert(body, styles, numbering: numbering ?? BulletAndDecimal());

    // One definition with the given levels and one numbering instance, numId 1, for it.
    private static string One(string levels) => Part(Abstract(0, levels) + Num(1, 0));

    // A styles part where Heading1 is bound to numId 1 at level 0.
    private static string NumberedHeading1() => StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1", paragraphProperties: NumPr(1)));

    // ---- MD-LST-01 ----

    public static TheoryData<string, string?, string> ListKindCases => new()
    {
        // A bullet level renders a dash and a decimal level renders a number.
        {
            Item(Bullets, 0, "bullet") + Item(Bullets, 0, "second") + PT("break") + Item(Decimals, 0, "one") + Item(Decimals, 0, "two"),
            null,
            "- bullet\n- second\n\nbreak\n\n1. one\n2. two\n"
        },
        // The none format is a paragraph.
        { Item(1, 0, "plain") + Item(1, 1, "marked"), One(Level(0, "none") + Level(1, "bullet")), "plain\n\n- marked\n" },
        // An unknown format renders as decimal.
        { Item(1, 0, "a") + Item(1, 0, "b"), One(Level(0, "ordinal", "%1.")), "1. a\n2. b\n" },
        // A numbering instance that is not defined is a paragraph.
        { Item(9, 0, "text") + PWith(NumPr(0, 0), R("zero")), null, "text\n\nzero\n" },
        // A numbering instance without its definition is a paragraph.
        { Item(1, 0, "text"), Part(Num(1, 7)), "text\n" },
    };

    [Theory]
    [MemberData(nameof(ListKindCases))]
    public void MD_LST_01_NumberFormatDecidesBetweenBulletNumberAndParagraph(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering));
    }

    [Fact]
    public void MD_LST_01_DocumentWithoutANumberingPartHasNoLists()
    {
        string markdown = Md.Convert(Item(1, 0, "text"));

        Assert.Equal("text\n", markdown);
    }

    // ---- MD-LST-02 ----

    public static TheoryData<string, string?, string> CounterCases => new()
    {
        // A list after an interruption continues the count.
        { Item(Decimals, 0, "One") + PT("Interrupting paragraph.") + Item(Decimals, 0, "Two continues"), null, "1. One\n\nInterrupting paragraph.\n\n2. Two continues\n" },
        // Deeper levels restart when a higher level is used.
        {
            Item(Decimals, 0, "A") + Item(Decimals, 1, "a1") + Item(Decimals, 1, "a2") + Item(Decimals, 0, "B") + Item(Decimals, 1, "b1"),
            null,
            "1. A\n   1. a1\n   2. a2\n2. B\n   1. b1\n"
        },
        // A restart value of zero never restarts the level.
        { Item(1, 0, "A") + Item(1, 1, "a1") + Item(1, 0, "B") + Item(1, 1, "b1"), One(Level(0) + Level(1, restart: 0)), "1. A\n   1. a1\n2. B\n\n   2. b1\n" },
        // A restart value counts from one and ignores the levels below it: level 2 restarts only when level 1 is used (lvlRestart 1),
        // so using level 2 (index 1) does not restart level 3.
        {
            Item(1, 0, "A") + Item(1, 1, "a") + Item(1, 2, "x") + Item(1, 1, "b") + Item(1, 2, "y") + Item(1, 0, "B") + Item(1, 1, "c") + Item(1, 2, "z"),
            One(Level(0) + Level(1) + Level(2, restart: 1)),
            "1. A\n   1. a\n      1. x\n   2. b\n\n      2. y\n2. B\n   1. c\n      1. z\n"
        },
        // The start value of the level is the first number.
        { Item(1, 0, "a") + Item(1, 0, "b"), One(Level(0, start: 5)), "5. a\n6. b\n" },
        // A start override resets the counter when the num is first used. numId 5 starts at four. numId 4 shares the counters of the
        // definition, so it continues with five (anydoc writes I).
        {
            Item(5, 0, "Roman starting at four") + Item(4, 0, "Roman five") + Item(5, 0, "Roman six"),
            Part(Abstract(0, Level(0, "lowerRoman")) + Num(4, 0) + Num(5, 0, Override(0, 4))),
            "- iv. Roman starting at four\n\n* v. Roman five\n\n- vi. Roman six\n"
        },
        // A start override applies only once for each num and level.
        { Item(1, 0, "a") + Item(1, 0, "b"), Part(Abstract(0, Levels()) + Num(1, 0, Override(0, 7))), "7. a\n8. b\n" },
        // The counters belong to the definition and not to the num.
        { Item(1, 0, "a") + Item(2, 0, "b") + Item(1, 0, "c"), Part(Abstract(0, Levels()) + Num(1, 0) + Num(2, 0)), "1. a\n\n2) b\n\n3. c\n" },
    };

    [Theory]
    [MemberData(nameof(CounterCases))]
    public void MD_LST_02_CountersFollowTheDefinitionLevelStartsAndRestarts(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering));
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

    public static TheoryData<string, string, string> MarkerCases => new()
    {
        // A composite marker shows the numbers of the higher levels.
        {
            Item(1, 0, "A") + Item(1, 1, "x") + Item(1, 1, "y") + Item(1, 0, "B") + Item(1, 1, "z"),
            One(Level(0) + Level(1, text: "%1.%2")),
            "1. A\n   - 1.1 x\n   - 1.2 y\n2. B\n   - 2.1 z\n"
        },
        // A marker that differs from the default is a literal bullet.
        { Item(1, 0, "A") + Item(1, 1, "x"), One(Level(0, text: "(%1)") + Level(1, "lowerLetter", "(%2)")), "- (1) A\n  - (a) x\n" },
        // Legal numbering shows the higher levels as decimal.
        {
            Item(1, 0, "A") + Item(1, 0, "B") + Item(1, 1, "x") + Item(1, 2, "y"),
            One(Level(0, "upperRoman", "%1.") + Level(1, "decimal", "%1.%2", legal: true) + Level(2, "decimal", "%1.%2.%3")),
            "- I. A\n- II. B\n  - 2.1 x\n    - II.1.1 y\n"
        },
        // A marker is escaped like text and loses control characters.
        { Item(1, 0, "text"), One(Level(0, text: "*%1*&#9;")), "- \\*1\\* text\n" },
        // A level text without a placeholder is the literal marker.
        { Item(1, 0, "text"), One(Level(0, text: "Step")), "- Step text\n" },
        // The text of a bullet level is not a marker.
        { Item(1, 0, "text"), One(Level(0, "bullet", "o")), "- text\n" },
    };

    [Theory]
    [MemberData(nameof(MarkerCases))]
    public void MD_LST_04_LevelTextThatIsNotTheDefaultMarkerIsWrittenAsALiteralBullet(string body, string numbering, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering));
    }

    // ---- MD-LST-05 ----

    public static TheoryData<string, string?, string> NestingCases => new()
    {
        // The first item is the root whatever its level.
        {
            Item(Decimals, 2, "First (ilvl 2)") + Item(Decimals, 0, "Later (ilvl 0)") + Item(Decimals, 1, "Child"),
            null,
            "1. First (ilvl 2)\n1. Later (ilvl 0)\n   1. Child\n"
        },
        // An item that skips levels nests one step.
        { Item(Bullets, 0, "a") + Item(Bullets, 3, "b") + Item(Bullets, 1, "c"), null, "- a\n  - b\n  - c\n" },
        // Continuation lines are indented by the width of the markers.
        {
            PWith(NumPr(Decimals, 0), R("one"), "<w:r><w:br/></w:r>", R("two")) + PWith(NumPr(Decimals, 1), R("child"), "<w:r><w:br/></w:r>", R("more")),
            null,
            "1. one\\\n   two\n   1. child\\\n      more\n"
        },
        // A wide marker widens the indent of its children.
        { Item(1, 0, "ten") + Item(1, 1, "child"), One(Level(0, start: 10) + Level(1, "bullet")), "10. ten\n    - child\n" },
        // The child of a literal-marker item indents by the bullet and not by the label.
        {
            PWith(NumPr(1, 0), R("one"), "<w:r><w:br/></w:r>", R("two")) + Item(1, 1, "child"),
            One(Level(0, "lowerRoman", "%1)", start: 4) + Level(1, "bullet")),
            "- iv) one\\\n  two\n  - child\n"
        },
        // A level above eight counts as level eight.
        { Item(Bullets, 0, "a") + Item(Bullets, 99, "deep"), null, "- a\n  - deep\n" },
    };

    [Theory]
    [MemberData(nameof(NestingCases))]
    public void MD_LST_05_ItemsNestOneStepAtATimeAndIndentByTheirMarkers(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering));
    }

    // ---- MD-LST-07 ----

    // CommonMark, list items: an ordered item that interrupts a paragraph must start at 1, and an empty item cannot interrupt one. The first item of a
    // nested list directly follows the text of its parent item, so it needs a blank line when it breaks that rule.
    public static TheoryData<string, string?, string> TightnessCases => new()
    {
        // A nested ordered list that does not start at one follows a blank line.
        { Item(1, 0, "parent") + Item(1, 1, "third") + Item(1, 1, "fourth"), One(Level(0, "bullet") + Level(1, start: 3)), "- parent\n\n  3. third\n  4. fourth\n" },
        // A nested ordered list that starts at one needs no blank line.
        { Item(1, 0, "parent") + Item(1, 1, "first"), One(Level(0, "bullet") + Level(1)), "- parent\n  1. first\n" },
        // A nested empty item follows a blank line.
        { Item(1, 0, "parent") + PWith(NumPr(1, 1)), One(Level(0, "bullet") + Level(1, "bullet")), "- parent\n\n  -\n" },
        // The items of one list are tight, and nested lists do not make them loose.
        { Item(Bullets, 0, "a") + Item(Bullets, 1, "b") + Item(Bullets, 0, "c"), null, "- a\n  - b\n- c\n" },
    };

    [Theory]
    [MemberData(nameof(TightnessCases))]
    public void MD_LST_07_ListsAreTightAndANestedListThatCannotInterruptFollowsABlankLine(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering));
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
        string markdown = Convert(Item(Bullets, 0, "a") + PWith(Heading1, R("Title")) + Item(Bullets, 0, "b"), styles: StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")));

        Assert.Equal("- a\n\n# Title\n\n- b\n", markdown);
    }

    // ---- MD-LST-09 ----

    public static TheoryData<string, string?, string> AlternationCases => new()
    {
        // Adjacent bullet lists of different nums alternate the bullet character.
        {
            Item(1, 0, "a") + Item(1, 0, "b") + Item(2, 0, "c") + Item(3, 0, "d"),
            Part(Abstract(0, Levels("bullet")) + Num(1, 0) + Num(2, 0) + Num(3, 0)),
            "- a\n- b\n\n* c\n\n- d\n"
        },
        // Adjacent ordered lists alternate the delimiter.
        { Item(1, 0, "Two-one") + Item(2, 0, "Ten-start"), Part(Abstract(0, Level(0)) + Abstract(1, Level(0, start: 10)) + Num(1, 0) + Num(2, 1)), "1. Two-one\n\n10) Ten-start\n" },
        // A bullet list next to an ordered list needs no alternation.
        { Item(Bullets, 0, "a") + Item(Decimals, 0, "b"), null, "- a\n\n1. b\n" },
        // Nested lists of different nums alternate too.
        { Item(1, 0, "root") + Item(1, 1, "a") + Item(2, 1, "b"), Part(Abstract(0, Levels("bullet")) + Num(1, 0) + Num(2, 0)), "- root\n  - a\n\n  * b\n" },
    };

    [Theory]
    [MemberData(nameof(AlternationCases))]
    public void MD_LST_09_AdjacentListsOfTheSameKindAlternateTheirMarker(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering));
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

    public static TheoryData<string, string, string, string> StyleNumberingCases => new()
    {
        // The paragraph style carries the numbering.
        {
            StyledItem("ListA", "a") + StyledItem("ListChild", "child") + StyledItem("ListA", "b"),
            One(Level(0) + Level(1, "bullet", pStyle: "ListChild")),
            NumberedStyles(),
            "1. a\n   - child\n2. b\n"
        },
        // The ilvl of the style is ignored.
        { StyledItem("ListB", "a") + StyledItem("ListB", "b"), One(Level(0) + Level(3, "bullet")), NumberedStyles(), "1. a\n2. b\n" },
        // A style based on a bound style keeps its level.
        {
            StyledItem("ListA", "a") + StyledItem("ListChildBold", "child") + StyledItem("ListA", "b"),
            One(Level(0) + Level(1, "bullet", pStyle: "ListChild")),
            StyleXml.StylesPart(
                StyleXml.Style("Normal", isDefault: true, name: "Normal")
                + StyleXml.Style("ListA", name: "List A", paragraphProperties: NumPr(1))
                + StyleXml.Style("ListChild", name: "List Child", basedOn: "ListA")
                + StyleXml.Style("ListChildBold", name: "List Child Bold", basedOn: "ListChild")),
            "1. a\n   - child\n2. b\n"
        },
        // A direct numPr merges with the style property: a direct ilvl keeps the style's numId, and a direct numId replaces it and the
        // level comes from the style binding or 0.
        {
            StyledItem("ListA", "a", "<w:numPr><w:ilvl w:val=\"1\"/></w:numPr>") + StyledItem("ListA", "b", "<w:numPr><w:numId w:val=\"2\"/></w:numPr>"),
            Part(Abstract(0, Levels()) + Abstract(1, Levels("bullet")) + Num(1, 0) + Num(2, 1)),
            NumberedStyles(),
            "1. a\n\n- b\n"
        },
        // A numId of zero on the style or on the paragraph switches numbering off.
        {
            StyledItem("Off", "off") + StyledItem("ListA", "direct off", "<w:numPr><w:numId w:val=\"0\"/></w:numPr>"),
            One(Levels()),
            NumberedStyles(),
            "off\n\ndirect off\n"
        },
        // A style that inherits numbering gets it from the basedOn chain.
        { StyledItem("ListChild", "a") + StyledItem("ListChild", "b"), One(Levels()), NumberedStyles(), "1. a\n2. b\n" },
    };

    [Theory]
    [MemberData(nameof(StyleNumberingCases))]
    public void MD_LST_13_ParagraphStyleAndDirectNumPrTogetherDecideTheNumbering(string body, string numbering, string styles, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering, styles));
    }

    [Fact]
    public void MD_BLK_13_ParagraphWithoutStyleUsesTheNumberingOfTheDefaultStyle()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", isDefault: true, name: "Normal", paragraphProperties: NumPr(1)));

        string markdown = Convert(PT("a") + PT("b"), One(Levels()), styles);

        Assert.Equal("1. a\n2. b\n", markdown);
    }

    // ---- MD-LST-14 ----

    public static TheoryData<string, string, string?, string> LinkAndOverrideCases => new()
    {
        // A numStyleLink takes the levels of the linked definition.
        {
            Item(1, 0, "a") + Item(1, 0, "b"),
            Part(Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"Outline\"/>") + Abstract(1, Levels(), "<w:styleLink w:val=\"Outline\"/>") + Num(1, 0) + Num(2, 1)),
            StyleXml.StylesPart(StyleXml.Style("Outline", type: "numbering", name: "Outline", paragraphProperties: NumPr(2))),
            "1. a\n2. b\n"
        },
        // A numStyleLink without a numbering style keeps its own levels.
        { Item(1, 0, "a"), Part(Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"Missing\"/>") + Num(1, 0)), null, "- a\n" },
        // A numStyleLink cycle keeps the own levels and does not throw.
        {
            Item(1, 0, "a") + PT("gap") + Item(2, 0, "b"),
            Part(Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"A\"/>") + Abstract(1, Levels(), "<w:numStyleLink w:val=\"B\"/>") + Num(1, 0) + Num(2, 1)),
            StyleXml.StylesPart(
                StyleXml.Style("A", type: "numbering", name: "A", paragraphProperties: NumPr(2))
                + StyleXml.Style("B", type: "numbering", name: "B", paragraphProperties: NumPr(1))),
            "- a\n\ngap\n\n1. b\n"
        },
        // A level override replaces the level and ignores its start.
        {
            Item(1, 0, "a") + Item(1, 0, "b"),
            Part(Abstract(0, Levels()) + Num(1, 0, Override(0, startOverride: 3, replacement: Level(0, "upperLetter", "%1)", start: 9)))),
            null,
            "- C) a\n- D) b\n"
        },
        // A level override without a start override starts at one and not at the start of the replacement.
        { Item(1, 0, "a"), Part(Abstract(0, Levels()) + Num(1, 0, Override(0, replacement: Level(0, "lowerLetter", "%1.", start: 5)))), null, "- a. a\n" },
        // A level override ignores the restart of the replacement.
        {
            Item(1, 0, "A") + Item(1, 1, "a") + Item(1, 0, "B") + Item(1, 1, "b"),
            Part(Abstract(0, Levels()) + Num(1, 0, Override(1, replacement: Level(1, restart: 0)))),
            null,
            "1. A\n   1. a\n2. B\n   1. b\n"
        },
        // A later definition with the same id wins.
        { Item(1, 0, "a"), Part(Abstract(0, Levels("bullet")) + Abstract(0, Levels()) + Num(1, 0)), null, "1. a\n" },
    };

    [Theory]
    [MemberData(nameof(LinkAndOverrideCases))]
    public void MD_LST_14_StyleLinksAndLevelOverridesDecideTheLevelsOfANum(string body, string numbering, string? styles, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering, styles));
    }

    // ---- MD-BLK-04 ----

    public static TheoryData<string, string?, string, string> NumberedHeadingCases => new()
    {
        // A numbered heading keeps its level and shows the number label.
        {
            PWith(Heading1, R("Intro")) + PWith("<w:pStyle w:val=\"Heading2\"/>", R("Scope")) + PWith("<w:pStyle w:val=\"Heading2\"/>", R("Goal")) + PWith(Heading1, R("Method")),
            One(Level(0, text: "%1", pStyle: "Heading1") + Level(1, text: "%1.%2", pStyle: "Heading2")),
            StyleXml.StylesPart(
                StyleXml.Style("Heading1", name: "heading 1", paragraphProperties: NumPr(1, 0)) + StyleXml.Style("Heading2", name: "heading 2", paragraphProperties: NumPr(1, 1))),
            "# 1 Intro\n\n## 1.1 Scope\n\n## 1.2 Goal\n\n# 2 Method\n"
        },
        // The heading label of a default format keeps its dot.
        { PWith(Heading1, R("Intro")), One(Levels()), NumberedHeading1(), "# 1. Intro\n" },
        // A heading with bullet numbering gets no label.
        { PWith(Heading1 + NumPr(Bullets, 0), R("Intro")), null, StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")), "# Intro\n" },
        // A heading without text writes no label but still advances the counter.
        { PWith(Heading1) + PWith(Heading1, R("Real")), One(Levels()), NumberedHeading1(), "# 2. Real\n" },
    };

    [Theory]
    [MemberData(nameof(NumberedHeadingCases))]
    public void MD_BLK_04_NumberedHeadingKeepsItsLevelAndShowsANumberLabel(string body, string? numbering, string styles, string expected)
    {
        Assert.Equal(expected, Convert(body, numbering, styles));
    }

    private static string CheckedBox => Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒"));

    public static TheoryData<string, string> HeadingLabelPlacementCases => new()
    {
        // The label goes before a check box that starts the heading.
        { PWith(Heading1, CheckedBox, R(" Done")), "# 1. [x] Done\n" },
        // The label goes before a linked image that starts the heading.
        { PWith(Heading1, ImageXml.PicRun(null, ImageXml.LinkedBlip), R(" Title")), "# 1. ![](https://example.com/pic.png) Title\n" },
        // A heading whose only content is an empty link writes its destination, so it has a label.
        { PWith(Heading1, Link("rId1", R(" "))), "# 1. [https://e.com](https://e.com)\n" },
        // A heading whose only content is a check box has a label.
        { PWith(Heading1, CheckedBox), "# 1. [x]\n" },
        // The label goes before a link, not into its text.
        { PWith(Heading1, Link("rId1", R("Intro"))), "# 1. [Intro](https://e.com)\n" },
        // A link whose text is hidden writes nothing: the label goes before the text that follows it.
        { PWith(Heading1, Link("rId1", R("secret", "<w:vanish/>")), R("Intro")), "# 1. Intro\n" },
        // A heading whose only content is a link with hidden text writes nothing, but it still advances the counter.
        { PWith(Heading1, Link("rId1", R("secret", "<w:vanish/>"))) + PWith(Heading1, R("Next")), "# 2. Next\n" },
        // A check box control around the heading paragraph: the label goes before its box.
        { CheckedBlock(PWith(Heading1, R("☒"))), "# 1. [x]\n" },
        // The same control around a heading in a table cell.
        { Tbl.Table(Tbl.Tr(Tbl.Tc(CheckedBlock(PWith(Heading1, R("☒")))), Tbl.Cell("x")), Tbl.Row("a", "b")), "| **1.** [x] | x |\n| --- | --- |\n| a | b |\n" },
    };

    // A check box control at block level, around the given paragraph. Its content is the glyph, which is not written (MD-SPC-03).
    private static string CheckedBlock(string content) => Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", content);

    public static TheoryData<string, string> BlockCheckboxCases => new()
    {
        // A check box control around a list item goes after the list marker.
        { CheckedBlock(Item(Bullets, 0, "☒")), "- [x]\n" },
        // A check box control around the paragraph of a table cell starts the cell.
        { Tbl.Table(Tbl.Tr(Tbl.Tc(CheckedBlock(PT("☒"))), Tbl.Cell("x")), Tbl.Row("a", "b")), "| [x] | x |\n| --- | --- |\n| a | b |\n" },
    };

    [Theory]
    [MemberData(nameof(BlockCheckboxCases))]
    public void MD_SPC_03_BlockLevelCheckBoxGoesAfterTheMarkerOfItsParagraph(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Theory]
    [MemberData(nameof(HeadingLabelPlacementCases))]
    public void MD_BLK_04_LabelGoesBeforeTheFirstItemThatTheHeadingWrites(string body, string expected)
    {
        string relationships = HyperlinkRelationships(("rId1", "https://e.com")).Replace(
            "</Relationships>",
            $"<Relationship Id=\"rIdLink\" Type=\"{RelationshipNamespace}/image\" Target=\"https://example.com/pic.png\" TargetMode=\"External\"/></Relationships>",
            StringComparison.Ordinal);

        Assert.Equal(expected, Md.Convert(Docx(body, NumberedHeading1(), relationships: relationships, numbering: One(Levels()))));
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
        (string markdown, int blocks) = Counted(Docx(PT("p") + Item(Decimals, 0, "a") + Item(Decimals, 1, "b") + Item(Decimals, 0, "c") + PT("q"), numbering: BulletAndDecimal()));

        Assert.Equal("p\n\n1. a\n   1. b\n2. c\n\nq\n", markdown);
        Assert.Equal(5, blocks);
    }

    [Fact]
    public void MD_ORD_02_EmptyListItemIsABlockAndAListItemInATableCellIsNot()
    {
        string cell = Tbl.Table(Tbl.Tr(Tbl.Tc(Item(Bullets, 0, "in cell")), Tbl.Tc(PT("x"))));

        (_, int blocks) = Counted(Docx(Item(Decimals, 0, "a") + PWith(NumPr(Decimals, 0)) + cell + PT("after"), numbering: BulletAndDecimal()));

        Assert.Equal(4, blocks);
    }

    [Fact]
    public void MD_SPC_04_NumberedParagraphInADeletedRowStepsNoCounter()
    {
        string table = Tbl.Table(Tbl.TrWith(Tbl.DeletedRow, Tbl.Tc(Item(Decimals, 0, "gone"))), Tbl.Row("kept"));

        string markdown = Convert(Item(Decimals, 0, "A") + table + Item(Decimals, 0, "Next"));

        Assert.Equal("1. A\n\n|  |\n| --- |\n| kept |\n\n2. Next\n", markdown);
    }

    // ---- Counters per numbering instance and definitions that link to each other ----

    [Fact]
    public void MD_LST_02_ListsThatShareADefinitionCountTheirItemsPerNum()
    {
        string numbering = Part(Abstract(0, Level(0, "lowerRoman")) + Num(4, 0) + Num(5, 0, Override(0, 4)));

        string markdown = Convert(Item(5, 0, "Roman starting at four") + Item(4, 0, "Roman five"), numbering);

        Assert.Equal("- iv. Roman starting at four\n\n* v. Roman five\n", markdown);
    }

    [Fact]
    public void MD_LST_02_NumberedHeadingsCountPerNum()
    {
        string numbering = Part(Abstract(0, Level(0, text: "%1.")) + Num(1, 0) + Num(2, 0));
        string heading = "<w:pStyle w:val=\"Heading1\"/>";
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

        string markdown = Convert(PWith(heading + NumPr(1, 0), R("First")) + PWith(heading + NumPr(2, 0), R("Second")), numbering, styles);

        Assert.Equal("# 1. First\n\n# 2. Second\n", markdown);
    }

    [Fact]
    public void MD_LST_14_NumStyleLinkFallsBackToTheDefinitionWithTheMatchingStyleLink()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Outline", type: "numbering", name: "Outline"));
        string numbering = Part(
            Abstract(0, Levels("bullet"), "<w:numStyleLink w:val=\"Outline\"/>")
            + Abstract(1, Level(0, text: "%1"), "<w:styleLink w:val=\"Outline\"/>")
            + Num(1, 0));

        Assert.Equal("- 1 First item\n", Convert(Item(1, 0, "First item"), numbering, styles));
    }

    private static string TwoDecimalLists() => Part(Abstract(0, Levels()) + Num(1, 0) + Num(2, 0));

    public static TheoryData<string, string> SkippedLevelCases => new()
    {
        // A level that returns to a skipped level is a sibling of the item that is already there, so it continues that list. Markdown renumbers it.
        {
            Item(1, 0, "a") + Item(1, 2, "b") + Item(1, 1, "c"),
            "1. a\n   1. b\n   1. c\n"
        },
        // Another list at the skipped level is a list of its own. Its marker differs and its number is kept.
        {
            Item(1, 0, "a") + Item(1, 2, "b") + Item(2, 1, "c") + Item(2, 1, "d"),
            "1. a\n   1. b\n\n   1) c\n   2) d\n"
        },
    };

    [Theory]
    [MemberData(nameof(SkippedLevelCases))]
    public void MD_LST_09_ListThatReturnsToASkippedLevelIsComparedWithTheListAtThatDepth(string body, string expected)
    {
        Assert.Equal(expected, Md.Convert(body, numbering: TwoDecimalLists()));
    }

    [Fact]
    public void MD_LST_05_ItemsBelowALiteralMarkerKeepTheirDepth()
    {
        string numbering = One(Level(0, "lowerRoman", "%1)", start: 4) + Level(1, "bullet") + Level(2, "bullet"));

        string markdown = Convert(Item(1, 0, "one") + Item(1, 1, "child") + Item(1, 2, "grandchild") + Item(1, 0, "two") + Item(1, 1, "child two"), numbering);

        Assert.Equal("- iv) one\n  - child\n    - grandchild\n- v) two\n  - child two\n", markdown);
    }

    [Fact]
    public void MD_LST_05_FirstItemDeeperThanTheRunIsWrittenAtTheFirstLevel()
    {
        Assert.Equal("- deep first\n- shallow\n", Convert(Item(Bullets, 2, "deep first") + Item(Bullets, 0, "shallow")));
    }

    [Fact]
    public void MD_TBL_08_ListItemsOfAnUnwrappedLayoutTableAreWrittenAsBlocks()
    {
        Assert.Equal("- a\n\n1. b\n", Convert(Tbl.Table(Tbl.Tr(Tbl.Tc(Item(Bullets, 0, "a") + Item(Decimals, 0, "b"))))));
    }

    [Fact]
    public void MD_BLK_13_ListItemThatOnlyTheDefaultStyleNumbersIsAnItem()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Normal", isDefault: true, paragraphProperties: NumPr(1, 0)));

        Assert.Equal("- Default numbered\n", Convert(PT("Default numbered"), styles: styles));
    }

    [Fact]
    public void MD_BLK_13_DefaultStyleNumberStepsTheCounterOfTheNumbering()
    {
        string numbering = Part(Abstract(0, Level(0, "lowerRoman")) + Num(4, 0));
        string styles = StyleXml.StylesPart(StyleXml.Style("Normal", name: "Normal", isDefault: true, paragraphProperties: NumPr(4, 0)));

        Assert.Equal("- i. Default one\n- ii. Direct two\n", Convert(PT("Default one") + PWith(NumPr(4, 0), R("Direct two")), numbering, styles));
    }

    [Fact]
    public void MD_LST_04_LiteralLabelAndCheckBoxBracketsAreWrittenAsEscapedText()
    {
        string numbering = Part(Abstract(0, Level(0, "lowerRoman", text: "[%1]")) + Num(1, 0));
        string checkbox = Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/><w14:checkedState w14:val=\"2612\" w14:font=\"MS Gothic\"/><w14:uncheckedState w14:val=\"2610\" w14:font=\"MS Gothic\"/></w14:checkbox>", R("\u2612"));

        Assert.Equal("- \\[i] item\n\n[x] done\n", Convert(PWith(NumPr(1, 0), R("item ")) + P(checkbox, R(" done")), numbering));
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

using System.Buffers;
using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.StoryHarness;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Text boxes in drawings (MD-SPC-01, MD-SPC-11, MD-SPC-12). The mechanics of a story are in StoryMechanicsTests;
// these tests read the drawing, the group and the VML forms, and fix the behavior of boxes in the body, in cells and in lists.
public sealed class TextBoxTests
{
    private static readonly string s_numbering = BulletAndDecimal();

    private static string Item(int numId, string text, params string[] more) => PWith(NumPr(numId, 0), R(text), string.Concat(more));

    private static string Choice(string requires, string content) => $"<mc:Choice Requires=\"{requires}\">{content}</mc:Choice>";

    private static string Alternate(string choice, string fallback) => $"<mc:AlternateContent>{choice}<mc:Fallback>{fallback}</mc:Fallback></mc:AlternateContent>";

    private static string VmlPict(string blocks) => $"<w:pict><v:shape><v:textbox><w:txbxContent>{blocks}</w:txbxContent></v:textbox></v:shape></w:pict>";

    // ---- Reading the drawing ----

    public static TheoryData<string, string?, string> BoxCases => new()
    {
        // A group writes each box in document order.
        {
            P("<w:r><w:drawing><wp:anchor><a:graphic><a:graphicData><wpg:wgp>"
                + "<wps:wsp><wps:txbx><w:txbxContent>" + PT("one") + "</w:txbxContent></wps:txbx></wps:wsp>"
                + "<wpg:grpSp><wps:wsp><wps:txbx><w:txbxContent>" + PT("two") + "</w:txbxContent></wps:txbx></wps:wsp></wpg:grpSp>"
                + "<wps:wsp><wps:txbx><w:txbxContent>" + PT("three") + "</w:txbxContent></wps:txbx></wps:wsp>"
                + "</wpg:wgp></a:graphicData></a:graphic></wp:anchor></w:drawing></w:r>"),
            null,
            "one\n\ntwo\n\nthree\n"
        },
        // A VML text box without alternate content is written.
        { P(R("before"), VmlBox(PT("inside")), R("after")), null, "before\n\ninside\n\nafter\n" },
        // A Word object holding a text box is written.
        { P("<w:r><w:object><v:shape><v:textbox><w:txbxContent>" + PT("in object") + "</w:txbxContent></v:textbox></v:shape></w:object></w:r>"), null, "in object\n" },
        // A text box after the text of its paragraph matches anydoc on the "Objects" section of the anydoc fixture text.docx:
        // the paragraph text, then an inline text box that has a Fallback copy.
        {
            P(
                R("Text box: "),
                R(" after the box."),
                "<w:r>"
                + Alternate(
                    Choice("wps", "<w:drawing><wp:inline><a:graphic><a:graphicData><wps:wsp><wps:txbx><w:txbxContent>" + PT("Inside the text box.") + "</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:inline></w:drawing>"),
                    VmlPict(PT("Inside the text box.")))
                + "</w:r>"),
            null,
            "Text box:  after the box.\n\nInside the text box.\n"
        },
        // The saw-text-box flag is set only for a drawing that holds a box (M2b): a drawing with an empty box writes nothing ...
        { P(R("x"), Drawing("<w:p/>")), null, "x\n" },
        // ... and a box with text is written.
        { P(Box(PT("inside"))), null, "inside\n" },
        // A box in a cell is further blocks of the cell.
        { Table(Tr(Tc(P(R("before"), Box(PT("one") + PT("two")), R("after"))), Tc(PT("other")))), null, "|  |  |\n| --- | --- |\n| before<br>one<br>two<br>after | other |\n" },
        // A framed paragraph is an ordinary paragraph.
        {
            PT("before") + "<w:p><w:pPr><w:framePr w:w=\"2000\" w:h=\"1000\" w:hRule=\"exact\" w:wrap=\"around\" w:vAnchor=\"page\" w:hAnchor=\"page\" w:x=\"1\" w:y=\"1\"/></w:pPr>" + R("framed") + "</w:p>" + PT("after"),
            null,
            "before\n\nframed\n\nafter\n"
        },
        // A box with only hidden text does not split the paragraph.
        { P(R("before "), Box(P(R("secret", "<w:vanish/>"))), R("after")), null, "before after\n" },
        // A hidden box holding a table does not split the paragraph.
        { P(R("before "), HiddenBox(Table(Tr(Tc(PT("a")), Tc(PT("b"))))), R("after")), null, "before after\n" },
        // A hidden box holding a list does not split the paragraph.
        { P(R("before "), HiddenBox(Item(2, "boxed")), R("after")), s_numbering, "before after\n" },
        // A box with only white space does not split the paragraph.
        { P(R("before "), Box(PT("   ")), R("after")), null, "before after\n" },
    };

    [Theory]
    [MemberData(nameof(BoxCases))]
    public void MD_SPC_01_TextBoxWritesItsBlocksAfterItsAnchorAndAnEmptyBoxWritesNothing(string body, string? numbering, string expected)
    {
        Assert.Equal(expected, Output(body, numbering));
    }

    [Fact]
    public void MD_SPC_12_FallbackCopyOfATextBoxIsNotWrittenTwice()
    {
        string run = "<w:r>"
            + Alternate(
                Choice("wps", "<w:drawing><wp:anchor><a:graphic><a:graphicData><wps:wsp><wps:txbx><w:txbxContent>" + PT("box") + "</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing>"),
                VmlPict(PT("box")))
            + "</w:r>";

        Assert.Equal("box\n", Output(P(run)));
    }

    [Fact]
    public void MD_SPC_12_FallbackIsReadWhenTheChoiceIsNotUnderstood()
    {
        string run = "<w:r>"
            + Alternate(
                Choice("wpc", "<w:drawing><wp:anchor><a:graphic><a:graphicData><wpc:wpc><wps:wsp><wps:txbx><w:txbxContent>" + PT("canvas") + "</w:txbxContent></wps:txbx></wps:wsp></wpc:wpc></a:graphicData></a:graphic></wp:anchor></w:drawing>"),
                VmlPict(PT("canvas")))
            + "</w:r>";

        Assert.Equal("canvas\n", Output(P(run)));
    }

    [Fact]
    public void MD_SPC_12_BoxReadFromAFallbackIsNotReported()
    {
        // anydoc reads the Choice that DocSight does not understand, so both write the words of the box.
        string run = "<w:r>" + Alternate(Choice("wpc", "<w:drawing/>"), VmlPict(PT("canvas words"))) + "</w:r>";

        StoryHarness.Result result = Read(P(R("lead"), run), withRecorder: true);

        Assert.Equal("lead\n\ncanvas words\n", result.Markdown);
        Assert.DoesNotContain(result.Deviations, static line => line.Contains("MD-SPC-12", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_12_BoxReadFromTheChoiceIsNotReported()
    {
        StoryHarness.Result result = Read(P(Box(PT("plain box"))), withRecorder: true);

        Assert.DoesNotContain(result.Deviations, static line => line.Contains("MD-SPC-12", StringComparison.Ordinal));
    }

    [Fact]
    public void MD_SPC_11_DrawingWithoutATextBoxWritesNothing()
    {
        string picture = "<w:r><w:drawing><wp:inline><a:graphic><a:graphicData><pic:pic xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:blipFill><a:blip r:embed=\"rId9\"/></pic:blipFill></pic:pic></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

        Assert.Equal("ab\n", Output(P(R("a"), picture, R("b"))));
    }

    [Fact]
    public void MD_SPC_11_TextOfADrawingThatIsNotATextBoxIsNotWritten()
    {
        // The text of a shape that is not a text box (DrawingML text body, WordArt) is not read.
        string shape = "<w:r><w:drawing><wp:inline><a:graphic><a:graphicData><wps:wsp><wps:bodyPr/><a:p><a:r><a:t>shape text</a:t></a:r></a:p></wps:wsp></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

        Assert.Equal("ab\n", Output(P(R("a"), shape, R("b"))));
    }

    // ---- Anchor predicate: the rows that StoryMechanicsTests does not cover ----

    [Fact]
    public void MD_SPC_04_BoxInADeletedRunIsNeverRead()
    {
        string deleted = "<w:del w:id=\"1\" w:author=\"a\">" + Box(PT("inside")) + "</w:del>";

        Assert.Equal("keep\n", Output(P(R("keep"), deleted)));
    }

    [Fact]
    public void MD_SPC_01_BoxInAPageNumberOfATableOfContentsIsShown()
    {
        string entry = P(R("Entry "), Field("PAGEREF _Toc1 \\h", Box(PT("in page number"))), R(" tail"));
        string body = "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + "</w:p>" + entry + "<w:p>" + FldEnd + "</w:p>";

        string markdown = Output(body);

        Assert.Contains("in page number", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_01_BoxInATableOfContentsIsShown()
    {
        string body = "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + "</w:p>" + P(R("Entry"), Box(PT("in toc"))) + "<w:p>" + FldEnd + "</w:p>";

        Assert.Contains("in toc", Output(body), StringComparison.Ordinal);
    }

    [Fact]
    public void MD_SPC_03_BoxInACheckBoxControlIsShownAndKeepsItsText()
    {
        string checkBox = Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒") + Box(PT("label")));

        string markdown = Output(P(checkBox, R(" tail")));

        Assert.Contains("label", markdown, StringComparison.Ordinal);
        Assert.Contains("tail", markdown, StringComparison.Ordinal);
    }

    // ---- Lists around a box ----

    public static TheoryData<string, string> BoxListCases => new()
    {
        // A body list after a box starts a new list.
        { Item(2, "a") + P(Box(PT("note"))) + Item(2, "b"), "1. a\n\nnote\n\n2. b\n" },
        // A numbered list around an empty box stays one list.
        { Item(2, "a") + P(Box("<w:p/>")) + Item(2, "b"), "1. a\n2. b\n" },
        // A list inside a box does not continue the body list. The boxed items are a list of their own. The counters are shared
        // (MD-LST-02), so the numbers go on. The delimiter alternates on both sides of the box (MD-LST-09), so that a Markdown parser
        // does not merge the three lists.
        { Item(2, "a") + Item(2, "b", Box(Item(2, "boxed") + Item(2, "boxed two"))) + Item(2, "c"), "1. a\n2. b\n\n3) boxed\n4) boxed two\n\n5. c\n" },
    };

    [Theory]
    [MemberData(nameof(BoxListCases))]
    public void MD_LST_06_BoxEndsTheBodyListUnlessItWritesNothing(string body, string expected)
    {
        Assert.Equal(expected, Output(body, s_numbering));
    }

    public static TheoryData<string, string, string> BoxAdjacencyCases => new()
    {
        // A bullet list inside a box alternates the marker on both sides.
        { Item(1, "a") + Item(1, "b", Box(Item(1, "boxed"))) + Item(1, "c"), s_numbering, "- a\n- b\n\n* boxed\n\n- c\n" },
        // A list of another numId inside a box alternates the delimiter.
        {
            Item(2, "a") + Item(2, "b", Box(Item(3, "boxed"))) + Item(2, "c"),
            Part(Abstract(0, Levels("bullet")) + Abstract(1, Levels()) + Num(1, 0) + Num(2, 1) + Num(3, 1)),
            "1. a\n2. b\n\n3) boxed\n\n4. c\n"
        },
        // A bullet list inside a box next to an ordered list keeps its marker.
        { Item(2, "a") + Item(2, "b", Box(Item(1, "boxed"))) + Item(2, "c"), s_numbering, "1. a\n2. b\n\n- boxed\n\n3. c\n" },
        // A paragraph inside a box ends the adjacency before the box list only.
        { Item(2, "a") + Item(2, "b", Box(PT("note") + Item(2, "boxed"))) + Item(2, "c"), s_numbering, "1. a\n2. b\n\nnote\n\n3. boxed\n\n4) c\n" },
    };

    [Theory]
    [MemberData(nameof(BoxAdjacencyCases))]
    public void MD_LST_09_ListInsideABoxAlternatesWithTheAdjacentBodyList(string body, string numbering, string expected)
    {
        Assert.Equal(expected, Output(body, numbering));
    }

    [Fact]
    public void MD_LST_10_ListItemThatSplitsAndHasNoTextWritesNoItemAndStepsTheCounter()
    {
        string markdown = Output(Item(2, "a") + PWith(NumPr(2, 0), Box(PT("only box"))) + Item(2, "c"), s_numbering);

        Assert.Equal("1. a\n\nonly box\n\n3. c\n", markdown);
    }

    // ---- Cells and layout tables ----

    [Fact]
    public void MD_SPC_01_TableInABoxInACellIsFlattened()
    {
        string inner = Table(Tr(Tc(PT("a")), Tc(PT("b"))), Tr(Tc(PT("c")), Tc(PT("d"))));

        string markdown = Output(Table(Tr(Tc(P(R("lead"), Box(inner))), Tc(PT("other")))));

        Assert.Contains("lead<br>", markdown, StringComparison.Ordinal);
        Assert.Contains("a / b", markdown, StringComparison.Ordinal);
        Assert.Contains("c / d", markdown, StringComparison.Ordinal);
        Assert.Equal(1, markdown.Split('\n').Count(static line => line.StartsWith("| ---", StringComparison.Ordinal)));
    }

    [Fact]
    public void MD_ORD_02_BoxInAnUnwrappedLayoutTableSharesTheTableOrdinal()
    {
        var log = new BlockLog();
        string body = PT("first") + Table(Tr(Tc(P(R("lead"), Box(PT("box one") + PT("box two")), R("tail"))))) + PT("last");
        using var input = new MemoryStream(Docx(body));
        var output = new ArrayBufferWriter<byte>();

        DocxMarkdownResult result = DocxMarkdown.Convert(input, output, Options(observer: log));

        Assert.Equal("first\n\nlead\n\nbox one\n\nbox two\n\ntail\n\nlast\n", Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.Equal(3, result.BlockCount);
    }

    // ---- Counters, frames ----

    [Fact]
    public void MD_LST_02_BoxStepsListCountersAtItsPosition()
    {
        string markdown = Output(Item(2, "one") + P(Box(Item(2, "two"))) + Item(2, "three"), s_numbering);

        Assert.Contains("2) two", markdown, StringComparison.Ordinal);
        Assert.Contains("3. three", markdown, StringComparison.Ordinal);
    }

    // ---- Empty boxes: the paragraph of the anchor stays whole ----

    // The text before and after the empty boxes of the eight corpus files that hold such boxes.
    public static TheoryData<string, string, string> EmptyBoxPatterns() => new()
    {
        { "☐", "Yes☐No", "☐Yes☐No" },
        { "by email to datasolutions@coal.gov.uk.  ", "If you need any help completing the form", "by email to datasolutions@coal.gov.uk. If you need any help completing the form" },
        { "No    Yes, entirely  ", "  Yes, partially    In that case specify", "No Yes, entirely Yes, partially In that case specify" },
        { "        No       Yes, entirely  ", "    Yes, partially      In that case specify", "No Yes, entirely Yes, partially In that case specify" },
        { "No      Yes, entirely  ", "  Yes, partially       In that case specify", "No Yes, entirely Yes, partially In that case specify" },
        { "urnal Pesona Sriwijaya Vol.3 (2) (2024) ", "19-23", "urnal Pesona Sriwijaya Vol.3 (2) (2024) 19-23" },
        { "Hình ", "1.12: Para-virtualization", "Hình 1.12: Para-virtualization" },
        { "                No       Yes, entirely  ", "    Yes, partially      In that case specify", "No Yes, entirely Yes, partially In that case specify" },
    };

    [Theory]
    [MemberData(nameof(EmptyBoxPatterns))]
    public void MD_SPC_01_EmptyBoxBetweenAnchorTextDoesNotSplitTheParagraph(string before, string after, string expectedStartsWith)
    {
        // The corpus boxes hold one empty paragraph. The words on both sides stay one paragraph.
        string markdown = Output(P(R(before), Box("<w:p/>"), R(after)));

        string normalized = string.Join(' ', markdown.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries));
        string expected = string.Join(' ', expectedStartsWith.Split([' '], StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(expected, normalized);
        Assert.DoesNotContain("\n\n", markdown.TrimEnd('\n'), StringComparison.Ordinal);
    }

    // ---- Links ----

    [Fact]
    public void MD_SPC_01_EmptyBoxInALinkKeepsTheLinkWhole()
    {
        string markdown = ConvertWithLinks(P(Link("rId1", R("the "), Box("<w:p/>"), R("site"))), "https://example.com/a");

        Assert.Equal("[the site](https://example.com/a)\n", markdown);
    }

    [Fact]
    public void MD_SPC_01_BoxInALinkEndsTheLinkAtTheSplit()
    {
        string markdown = ConvertWithLinks(P(Link("rId1", R("the"), Box(PT("inside")), R(" site"))), "https://example.com/a");

        Assert.Equal("[the](https://example.com/a)\n\ninside\n\nsite\n", markdown);
    }

    // ---- Sidecar entries ----

    private static bool IsStructure(string line, string rule, string feature, int delta) =>
        line.Contains($"\"{rule}\"", StringComparison.Ordinal)
        && line.Contains("\"structure\"", StringComparison.Ordinal)
        && line.Contains($"\"{feature}\"", StringComparison.Ordinal)
        && line.Contains($"\"delta\":{delta}", StringComparison.Ordinal);

    [Fact]
    public void MD_SPC_01_LongAnchorBeforeAnEmptyBoxReportsOneParagraphMore()
    {
        string longText = string.Join(' ', Enumerable.Repeat("word", 1200));

        StoryHarness.Result result = Read(P(R(longText), Box("<w:p/>"), R("tail")), withRecorder: true);

        Assert.Contains(result.Deviations, static line => IsStructure(line, "MD-SPC-01", "paragraphs", 1));
    }

    [Fact]
    public void MD_SPC_01_ShortAnchorBeforeAnEmptyBoxReportsNothing()
    {
        StoryHarness.Result result = Read(P(R("head "), Box("<w:p/>"), R("tail")), withRecorder: true);

        Assert.Empty(result.Deviations);
    }

    [Fact]
    public void MD_LST_10_ListItemThatSplitsAndHasNoTextReportsOneItemLess()
    {
        (_, string[] deviations) = ConvertWithDeviations(PWith(NumPr(2, 0), Box(PT("only box"))), numbering: s_numbering);

        Assert.Contains(deviations, static line => IsStructure(line, "MD-LST-10", "list_items_ordered", -1));
    }

    [Fact]
    public void MD_LST_10_ListItemThatSplitsAndKeepsItsTextReportsNoItem()
    {
        (_, string[] deviations) = ConvertWithDeviations(PWith(NumPr(2, 0), Box(PT("box")), R("text")), numbering: s_numbering);

        Assert.DoesNotContain(deviations, static line => line.Contains("MD-LST-10", StringComparison.Ordinal));
    }

    // ---- The recorder never changes the output ----

    public static TheoryData<string> RecorderFixtures() => new()
    {
        P(R("before"), Box(PT("inside")), R("after")),
        P(R("a "), Box("<w:p/>"), R("b")),
        P(R("keep "), HiddenBox(PT("secret")), R("more")),
        Item(2, "a") + P(Box(Item(2, "boxed"))) + Item(2, "b"),
        P(R("well"), "<w:r><w:noBreakHyphen/></w:r>", R("known "), Box(PT("x")), R("tail")),
        Table(Tr(Tc(P(R("lead"), Box(PT("one"))), Tc(PT("two"))))),
        P(R("outer"), Box(P(R("mid"), Box(PT("inner")), R("tail"))), R("end")),
        P("<w:r>" + Alternate(Choice("wpc", "<w:drawing/>"), VmlPict(PT("fallback"))) + "</w:r>"),
    };

    [Theory]
    [MemberData(nameof(RecorderFixtures))]
    public void MD_SPC_01_MarkdownIsTheSameWithAndWithoutARecorder(string body)
    {
        string without = Read(body, s_numbering).Markdown;
        string with = Read(body, s_numbering, withRecorder: true).Markdown;

        Assert.Equal(without, with);
    }
}

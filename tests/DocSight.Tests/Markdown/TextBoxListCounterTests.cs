using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.StoryHarness;

namespace DocSight.Tests.Markdown;

// List counters advance in output order (MD-LST-02, MD-LST-06, MD-SPC-01): a visibility check on the anchor paragraph of a text box steps none.
public sealed class TextBoxListCounterTests
{
    private static string Item(string text) => PWith(NumPr(1, 0), R(text));

    private static string OneDecimalList() => Part(Abstract(0, Levels()) + Num(1, 0));

    [Fact]
    public void MD_LST_06_BoxBeforeTheTextOfANumberedAnchorNumbersFirst()
    {
        string body = PWith(NumPr(1, 0), Box(Item("inside")), R("tail"));

        Assert.Equal("1. inside\n\n2) tail\n", Md.Convert(body, numbering: OneDecimalList()));
    }

    [Fact]
    public void MD_LST_06_TextBeforeTheBoxNumbersTheAnchorFirst()
    {
        string body = PWith(NumPr(1, 0), R("head"), Box(Item("inside")), R("tail"));

        Assert.Equal("1. head\n\n2) inside\n\ntail\n", Md.Convert(body, numbering: OneDecimalList()));
    }

    [Fact]
    public void MD_LST_06_AnchorThatHoldsOnlyTheBoxStepsItsCounterAfterTheBox()
    {
        string body = PWith(NumPr(1, 0), Box(Item("inside"))) + Item("next");

        Assert.Equal("1. inside\n\n3) next\n", Md.Convert(body, numbering: OneDecimalList()));
    }

    [Fact]
    public void MD_LST_06_DisplayEquationBeforeTheBoxDoesNotNumberTheAnchorFirst()
    {
        string equation = "<m:oMathPara><m:oMath><m:r><m:t>x</m:t></m:r></m:oMath></m:oMathPara>";
        string body = PWith(NumPr(1, 0), equation, Box(Item("inside")), R("tail"));

        Assert.Equal("$$\nx\n$$\n\n1. inside\n\n2) tail\n", Md.Convert(body, numbering: OneDecimalList()));
    }

    [Fact]
    public void MD_LST_06_BoxInsideABoxNumbersInOutputOrder()
    {
        string inner = PWith(NumPr(1, 0), Box(Item("deep")), R("mid"));
        string body = PWith(NumPr(1, 0), Box(inner), R("tail"));

        Assert.Equal("1. deep\n\n2) mid\n\n3. tail\n", Md.Convert(body, numbering: OneDecimalList()));
    }

    [Theory]
    [InlineData(" ", "")]
    [InlineData("hidden", "<w:vanish/>")]
    public void InvisiblePrefixDoesNotNumberAnchorBeforeBox(string text, string properties)
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), R(text, properties), box, R("tail"));

        Assert.Equal("1. inside\n\n2) tail\n", Md.Convert(body, numbering: numbering));
    }

    [Fact]
    public void HiddenLinkBeforeBoxDoesNotNumberAnchor()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), Link("rId1", R("hidden", "<w:vanish/>")), box, R("tail"));
        byte[] docx = Docx(body, relationships: HyperlinkRelationships(("rId1", "https://example.org")), numbering: numbering);

        Assert.Equal("1. inside\n\n2) tail\n", Md.Convert(docx));
    }

    [Fact]
    public void EmptyLinkBeforeBoxNumbersAnchorFirst()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), Link("rId1"), box, R("tail"));
        byte[] docx = Docx(body, relationships: HyperlinkRelationships(("rId1", "https://example.org")), numbering: numbering);

        Assert.Equal("1. [https://example.org](https://example.org)\n\n2) inside\n\ntail\n", Md.Convert(docx));
    }

    [Fact]
    public void BreakBeforeBoxDoesNotNumberAnchor()
    {
        string numbering = Part(Abstract(0, Levels()) + Num(1, 0));
        string box = StoryHarness.Box(PWith(NumPr(1, 0), R("inside")));
        string body = PWith(NumPr(1, 0), "<w:r><w:br/></w:r>", box, R("tail"));

        Assert.Equal("1. inside\n\n2) tail\n", Md.Convert(body, numbering: numbering));
    }
}

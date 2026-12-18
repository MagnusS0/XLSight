using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// Equations written as LaTeX: PS-MTH-01 to PS-MTH-06, PS-SMA-02 for the text of a node, and PS-TXT-09 for the fallback.
public sealed class MathTests
{
    private const string Diagram = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string Notice = "> **[PptSight: slide 1 could not be read completely]**";

    private static string Convert(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) => TestSupport.Convert.ToMarkdown(deck, options, limits);

    private static string OneSlide(string shapes) => Convert(new DeckBuilder().Slide(shapes));

    // E = mc^2
    private static string Einstein() =>
        Pml.OMath(Pml.MathRun("E=m"), "<m:sSup><m:e>" + Pml.MathRun("c") + "</m:e><m:sup>" + Pml.MathRun("2") + "</m:sup></m:sSup>");

    private static string Fraction() =>
        Pml.OMath("<m:f><m:num>" + Pml.MathRun("a") + "</m:num><m:den>" + Pml.MathRun("b") + "</m:den></m:f>");

    private static string Nested(int depth) =>
        Pml.OMath(string.Concat(Enumerable.Repeat("<m:box><m:e>", depth)) + Pml.MathRun("x") + string.Concat(Enumerable.Repeat("</m:e></m:box>", depth)));

    [Fact]
    public void PS_MTH_01_EquationBesideTextIsAnInlineSpanAtItsPosition()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("Energy "), Pml.Equation(Einstein()), Pml.R(" is conserved"))));

        Assert.Equal("# Slide 1\n\nEnergy $E=mc^{2}$ is conserved\n", markdown);
    }

    [Fact]
    public void PS_MTH_01_EquationInsideAMathParagraphElementIsReadLikeOneWithout()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("See "), Pml.Equation("<m:oMathPara><m:oMathParaPr><m:jc m:val=\"centerGroup\"/></m:oMathParaPr>" + Fraction() + "</m:oMathPara>"))));

        Assert.Equal("# Slide 1\n\nSee $\\frac{a}{b}$\n", markdown);
    }

    [Fact]
    public void PS_MTH_02_EquationThatIsTheOnlyContentOfAParagraphIsADisplayBlock()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("Before")), Pml.P(Pml.Equation(Einstein())), Pml.P(Pml.R("After"))));

        Assert.Equal("# Slide 1\n\nBefore\n\n$$\nE=mc^{2}\n$$\n\nAfter\n", markdown);
    }

    [Fact]
    public void PS_MTH_02_SpacesAroundTheOnlyEquationDoNotMakeItInline()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("  "), Pml.Equation(Fraction()), Pml.R(" "))));

        Assert.Equal("# Slide 1\n\n$$\n\\frac{a}{b}\n$$\n", markdown);
    }

    [Fact]
    public void PS_MTH_02_ASecondEquationInTheParagraphMakesBothInlineWithASpaceBetween()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.Equation(Fraction()), Pml.Equation(Einstein()))));

        Assert.Equal("# Slide 1\n\n$\\frac{a}{b}$ $E=mc^{2}$\n", markdown);
    }

    [Fact]
    public void PS_MTH_02_SeveralEquationsOfOneElementAreInlineAndSeparated()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.Equation("<m:oMathPara>" + Fraction() + Einstein() + "</m:oMathPara>"))));

        Assert.Equal("# Slide 1\n\n$\\frac{a}{b}$ $E=mc^{2}$\n", markdown);
    }

    [Fact]
    public void PS_MTH_02_LineBreakNextToTheEquationMakesItInline()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.Equation(Fraction()), Pml.Br())));

        Assert.StartsWith("# Slide 1\n\n$\\frac{a}{b}$", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_MTH_02_BulletedParagraphWithOnlyAnEquationStaysAListItem()
    {
        string paragraph = "<a:p><a:pPr><a:buChar char=\"•\"/></a:pPr>" + Pml.Equation(Fraction()) + "</a:p>";

        string markdown = OneSlide(Pml.Box(paragraph, Pml.Para("text", Pml.BulletChar)));

        Assert.Equal("# Slide 1\n\n- $\\frac{a}{b}$\n- text\n", markdown);
    }

    [Fact]
    public void PS_MTH_02_EquationInATableCellIsInline()
    {
        string cell = Pml.TcOf(string.Empty, Pml.P(Pml.Equation(Fraction())));
        string markdown = OneSlide(Pml.Table("firstRow=\"1\"", 2, Pml.Tr(Pml.Tc("Name"), Pml.Tc("Value")), Pml.Tr(Pml.Tc("ratio"), cell)));

        Assert.Equal("# Slide 1\n\n| Name | Value |\n| --- | --- |\n| ratio | $\\frac{a}{b}$ |\n", markdown);
    }

    [Fact]
    public void PS_MTH_01_EquationInANotesPageAndInAGroupIsWritten()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Group(Pml.Box(Pml.P(Pml.R("in group "), Pml.Equation(Fraction())))))
            .Notes(Pml.Shape("type=\"body\" idx=\"1\"", "<p:txBody><a:bodyPr/><a:lstStyle/>" + Pml.P(Pml.R("note "), Pml.Equation(Einstein())) + "</p:txBody>"));

        string markdown = Convert(deck);

        Assert.Equal("# Slide 1\n\nin group $\\frac{a}{b}$\n\n## Notes\n\nnote $E=mc^{2}$\n", markdown);
    }

    [Fact]
    public void PS_MTH_01_DollarSignInAnEquationIsEscapedAndATrailingBackslashIsDropped()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("cost "), Pml.Equation(Pml.OMath(Pml.MathRun("$5")) + string.Empty))));

        Assert.Equal("# Slide 1\n\ncost $\\$5$\n", markdown);
    }

    [Fact]
    public void PS_MTH_01_ADigitNextToTheSpanGetsASpace()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("94"), Pml.Equation(Pml.OMath(Pml.MathRun("x"))))));

        Assert.Equal("# Slide 1\n\n94 $x$\n", markdown);
    }

    [Fact]
    public void PS_MTH_01_EquationWithoutContentWritesNothing()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("a"), Pml.Equation("<m:oMath/>"), Pml.R("b")), Pml.P(Pml.Equation("<m:oMathPara/>"))));

        Assert.Equal("# Slide 1\n\nab\n", markdown);
    }

    [Fact]
    public void PS_MTH_01_EquationElementOutsideAParagraphWritesNothing()
    {
        string body = "<p:txBody><a:bodyPr/><a:lstStyle/>" + Pml.Math(Fraction()) + Pml.P(Pml.R("kept")) + "</p:txBody>";

        string markdown = OneSlide(Pml.Shape(null, body));

        Assert.Equal("# Slide 1\n\nkept\n", markdown);
    }

    [Fact]
    public void PS_TXT_09_ChoiceThatRequiresAnUnknownNamespaceGivesTheFallbackAndItsEquation()
    {
        string unknown = "<mc:AlternateContent><mc:Choice xmlns:zz=\"urn:unknown\" Requires=\"zz\">" + Pml.R("CHOICE") + "</mc:Choice><mc:Fallback>" + Pml.Math(Fraction()) + "</mc:Fallback></mc:AlternateContent>";

        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("x "), unknown)));

        Assert.Equal("# Slide 1\n\nx $\\frac{a}{b}$\n", markdown);
    }

    [Fact]
    public void PS_TXT_09_EquationInTheFallbackOfATakenChoiceIsNotWritten()
    {
        string both = "<mc:AlternateContent><mc:Choice xmlns:a14=\"" + Pml.A14Namespace + "\" Requires=\"a14\">" + Pml.R("CHOICE") + "</mc:Choice><mc:Fallback>" + Pml.Math(Fraction()) + "</mc:Fallback></mc:AlternateContent>";

        string markdown = OneSlide(Pml.Box(Pml.P(both)));

        Assert.Equal("# Slide 1\n\nCHOICE\n", markdown);
    }

    [Fact]
    public void PS_MTH_06_EquationInATitleKeepsTheTitleOutOfTheHeadingAndIsWrittenInPlace()
    {
        string title = Pml.Shape("type=\"title\"", "<p:txBody><a:bodyPr/><a:lstStyle/>" + Pml.P(Pml.R("Law "), Pml.Equation(Einstein())) + "</p:txBody>");

        string markdown = OneSlide(title + Pml.TextBox("body"));

        Assert.Equal("# Slide 1\n\nLaw $E=mc^{2}$\n\nbody\n", markdown);
    }

    [Fact]
    public void PS_MTH_06_EquationAfterAFullHeadingBufferStillKeepsTheTitleOutOfTheHeading()
    {
        string title = Pml.Shape("type=\"title\"", "<p:txBody><a:bodyPr/><a:lstStyle/>" + Pml.P(Pml.R(new string('a', 1025)), Pml.Equation(Pml.OMath(Pml.MathRun("x")))) + "</p:txBody>");

        string markdown = OneSlide(title);

        Assert.StartsWith("# Slide 1\n\n", markdown, StringComparison.Ordinal);
        Assert.Contains("$x$", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_MTH_06_ATitleWithoutAnEquationAfterOneWithItIsTheHeading()
    {
        string withMath = Pml.Shape("type=\"title\"", "<p:txBody><a:bodyPr/><a:lstStyle/>" + Pml.P(Pml.Equation(Einstein())) + "</p:txBody>");

        string markdown = OneSlide(withMath + Pml.Title("Real title", "ctrTitle"));

        Assert.Equal("# Slide 1: Real title\n\n$$\nE=mc^{2}\n$$\n", markdown);
    }

    [Fact]
    public void PS_MTH_04_EquationNestedPastTheLimitIsPlainTextOfItsRuns()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("a "), Pml.Equation(Nested(80)), Pml.R(" b"))));

        Assert.Equal("# Slide 1\n\na x b\n", markdown);
    }

    [Fact]
    public void PS_MTH_04_EquationLongerThanTheLimitIsPlainText()
    {
        string runs = string.Concat(Enumerable.Repeat(Pml.MathRun("x"), 9000));

        string markdown = OneSlide(Pml.Box(Pml.P(Pml.Equation(Pml.OMath(runs)))));

        Assert.DoesNotContain('$', markdown);
        Assert.Contains(new string('x', 8000), markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_MTH_04_EquationThatPassesTheLimitIsNotADisplayBlockAndKeepsItsListItem()
    {
        string paragraph = "<a:p><a:pPr><a:buChar char=\"•\"/></a:pPr>" + Pml.Equation(Nested(80)) + "</a:p>";

        string markdown = OneSlide(Pml.Box(paragraph));

        Assert.Equal("# Slide 1\n\n- x\n", markdown);
    }

    [Fact]
    public void PS_MTH_04_EquationNestedPastTheElementDepthOfThePartFailsWithLimitExceededAsEveryPartDoes()
    {
        var deck = new DeckBuilder().Slide(Pml.Box(Pml.P(Pml.Equation(Nested(300)))));

        PptSightException error = TestSupport.Convert.Fails(deck.ToBytes());

        Assert.Equal(PptSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void PS_MTH_05_UnknownMathElementsGiveTheLatexOfTheirChildren()
    {
        string unknown = Pml.OMath("<m:strange><m:e>" + Pml.MathRun("q") + "</m:e></m:strange>");

        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("t "), Pml.Equation(unknown))));

        Assert.Equal("# Slide 1\n\nt $q$\n", markdown);
    }

    [Fact]
    public void PS_MTH_05_SlideThatEndsInsideAnEquationKeepsWhatWasReadAndWritesTheNotice()
    {
        string slide = Pml.Slide(Pml.Box(Pml.P(Pml.R("before "), Pml.Equation(Fraction())), Pml.P(Pml.R("after"))));
        var deck = new DeckBuilder().Slide(Pml.Box(Pml.P(Pml.R("x"))));
        deck.Part("ppt/slides/slide1.xml", slide[..slide.IndexOf("<m:den>", StringComparison.Ordinal)]);

        string markdown = Convert(deck);

        // The reader closes the equation that the part ended in, so the text before the cut and the equation as far as it was read stay.
        Assert.Equal($"# Slide 1\n\nbefore $\\frac{{a}}{{}}$\n\n{Notice}\n", markdown);
    }

    [Fact]
    public void PS_MTH_05_MismatchedEndTagsInAnEquationAreRepairedAndTheSlideIsComplete()
    {
        string damaged = "<m:oMath><m:f><m:num>" + Pml.MathRun("a") + "</m:den></m:f></m:oMath>";

        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("p "), Pml.Equation(damaged)), Pml.P(Pml.R("next"))));

        Assert.StartsWith("# Slide 1\n\np $", markdown, StringComparison.Ordinal);
        Assert.EndsWith("next\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_MTH_05_EntitiesInMathTextAreDecoded()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("t "), Pml.Equation(Pml.OMath(Pml.MathRun("a<b"))))));

        Assert.Equal("# Slide 1\n\nt $a<b$\n", markdown);
    }

    [Fact]
    public void PS_MTH_05_EquationOfAHiddenShapeIsNotWritten()
    {
        string hidden = Pml.Shape(null, "<p:txBody><a:bodyPr/><a:lstStyle/>" + Pml.P(Pml.Equation(Fraction())) + "</p:txBody>", cNvPrAttributes: "hidden=\"1\"");

        Assert.Equal("# Slide 1\n\nvisible\n", OneSlide(hidden + Pml.TextBox("visible")));
    }

    private static string NodeWithMath(string id, string text, string omml) =>
        $"<dgm:pt modelId=\"{id}\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p>" + (text.Length == 0 ? string.Empty : Pml.R(text)) + Pml.Equation(omml) + "</a:p></dgm:t></dgm:pt>";

    private static DeckBuilder DiagramDeck(string points, string connections) =>
        new DeckBuilder()
            .Slide(Pml.Frame($"<dgm:relIds xmlns:dgm=\"{Diagram}\" r:dm=\"rId2\" r:lo=\"rId3\" r:qs=\"rId4\" r:cs=\"rId5\"/>", Diagram))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf([Pml.LayoutRelationship(), Pml.Rel("rId2", "diagramData", "../diagrams/data1.xml")]))
            .Part("ppt/diagrams/data1.xml", $"<?xml version=\"1.0\"?><dgm:dataModel xmlns:dgm=\"{Diagram}\" xmlns:a=\"{Pml.DrawingNamespace}\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><dgm:ptLst><dgm:pt modelId=\"doc\" type=\"doc\"/>{points}</dgm:ptLst><dgm:cxnLst>{connections}</dgm:cxnLst></dgm:dataModel>");

    private static string Link(string parent, string child, int order) =>
        $"<dgm:cxn modelId=\"c{child}\" srcId=\"{parent}\" destId=\"{child}\" srcOrd=\"{order}\" destOrd=\"0\"/>";

    [Fact]
    public void PS_SMA_02_EquationInANodeIsAnInlineSpanInItsListItem()
    {
        var deck = DiagramDeck(NodeWithMath("a", "Area ", Fraction()) + NodeWithMath("b", string.Empty, Einstein()), Link("doc", "a", 0) + Link("a", "b", 0));

        Assert.Equal("# Slide 1\n\n- Area $\\frac{a}{b}$\n  - $E=mc^{2}$\n", Convert(deck));
    }

    [Fact]
    public void PS_SMA_02_NodeWithOnlyAnEquationCountsAsANodeWithText()
    {
        var deck = DiagramDeck(NodeWithMath("a", string.Empty, Fraction()), Link("doc", "a", 0));

        Assert.Equal("# Slide 1\n\n- $\\frac{a}{b}$\n", Convert(deck));
    }

    [Fact]
    public void PS_SMA_02_EquationThatTheNodeLimitCutsIsNotWrittenAndTheTextBeforeStays()
    {
        string longText = new('w', 1020);
        var deck = DiagramDeck(NodeWithMath("a", longText, Fraction()), Link("doc", "a", 0));

        string markdown = Convert(deck);

        Assert.Equal($"# Slide 1\n\n- {longText}\n", markdown);
    }

    [Fact]
    public void PS_SMA_02_EquationInTheFallbackOfANodeIsReadAndItsChoiceFallbackTextIsNot()
    {
        var deck = DiagramDeck(NodeWithMath("a", "n ", Fraction()), Link("doc", "a", 0));

        Assert.DoesNotContain("FALLBACK", Convert(deck), StringComparison.Ordinal);
    }

    [Fact]
    public void PS_SMA_02_NodeEquationPastTheLimitsIsPlainTextOfTheNode()
    {
        var deck = DiagramDeck(NodeWithMath("a", "n ", Nested(80)), Link("doc", "a", 0));

        Assert.Equal("# Slide 1\n\n- n x\n", Convert(deck));
    }

    [Fact]
    public void PS_MTH_01_ManyEquationsInOneParagraphAreAllWritten()
    {
        string many = string.Concat(Enumerable.Range(0, 400).Select(static i => Pml.R("v") + Pml.Equation(Pml.OMath(Pml.MathRun("x" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))))));

        string markdown = OneSlide(Pml.Box(Pml.P(many)));

        Assert.Contains("$x0$", markdown, StringComparison.Ordinal);
        Assert.Contains("$x399$", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_MTH_01_EquationsDoNotLeakTheEncodingOfTheOutput()
    {
        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("α "), Pml.Equation(Pml.OMath(Pml.MathRun("α+β"))))));

        Assert.Equal("# Slide 1\n\nα $\\alpha+\\beta$\n", markdown);
        Assert.Equal(markdown, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(markdown)));
    }

    [Fact]
    public void PS_MTH_03_RunsOfAnEquationAreAllWrittenWithoutTheFormattingOfTheirHostRun()
    {
        string equation = Pml.OMath(Pml.MathRun("a"), Pml.MathRun("+"), Pml.MathRun("b"));

        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("x "), Pml.Equation(equation))));

        Assert.Equal("# Slide 1\n\nx $a+b$\n", markdown);
    }

    [Fact]
    public void PS_MTH_03_AlignmentOfTheEquationParagraphIsNotWritten()
    {
        string aligned = "<m:oMathPara><m:oMathParaPr><m:jc m:val=\"right\"/></m:oMathParaPr>" + Fraction() + "</m:oMathPara>";

        string markdown = OneSlide(Pml.Box(Pml.P(Pml.Equation(aligned))));

        Assert.Equal("# Slide 1\n\n$$\n\\frac{a}{b}\n$$\n", markdown);
    }

    [Fact]
    public void PS_EXC_25_RunAndPictureInTheFallbackOfAnEquationAreNotWritten()
    {
        string withPicture = Pml.Equation(Fraction(), fallbackText: "FALLBACK RUN").Replace("</mc:Fallback>", "<p:pic><p:nvPicPr><p:cNvPr id=\"9\" name=\"p\" descr=\"FALLBACK PICTURE\"/></p:nvPicPr></p:pic></mc:Fallback>", StringComparison.Ordinal);

        string markdown = OneSlide(Pml.Box(Pml.P(Pml.R("x "), withPicture)));

        Assert.Equal("# Slide 1\n\nx $\\frac{a}{b}$\n", markdown);
    }
}

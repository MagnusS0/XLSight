using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// Tracked changes (MD-SPC-04, MD-MTH-05) and hidden runs (MD-MTH-02, MD-MTH-03) in an equation, on the normal path and after a limit (MD-MTH-06).
public sealed class EquationRevisionAndHiddenTests
{
    private static string MR(string text) => "<m:r><m:t>" + text + "</m:t></m:r>";

    private static string Hidden(string text) => "<m:r><w:rPr><w:vanish/></w:rPr><m:t>" + text + "</m:t></m:r>";

    private static string Eq(string inner) => "<m:oMath>" + inner + "</m:oMath>";

    private static string Deep(string inner) =>
        string.Concat(Enumerable.Repeat("<m:e>", 70)) + inner + string.Concat(Enumerable.Repeat("</m:e>", 70));

    private static string Inline(string equation) => Md.Convert(Md.P(Md.R("before "), equation, Md.R("after")));

    private static string Display(string equation) => Md.Convert(Md.P(Md.R("before "), "<m:oMathPara>" + equation + "</m:oMathPara>", Md.R("after")));

    // The wrapper, and whether the run inside it is in the accepted view.
    public static TheoryData<string, bool> Wrappers => new()
    {
        { "m:moveFrom", false },
        { "m:del", false },
        { "w:moveFrom", false },
        { "w:del", false },
        { "w:ins", true },
        { "w:moveTo", true },
        { "m:ins", true },
    };

    [Theory]
    [MemberData(nameof(Wrappers))]
    public void MD_MTH_05_RevisionWrapperInsideAnEquationFollowsTheAcceptedView(string wrapper, bool shown)
    {
        string markdown = Inline(Eq(MR("a") + $"<{wrapper}>" + MR("gone") + $"</{wrapper}>" + MR("c")));

        Assert.Equal(shown ? "before $agonec$after\n" : "before $ac$after\n", markdown);
    }

    [Theory]
    [MemberData(nameof(Wrappers))]
    public void MD_MTH_05_RevisionWrapperInsideAnArgumentFollowsTheAcceptedView(string wrapper, bool shown)
    {
        string markdown = Inline(Eq("<m:sSup><m:e>" + MR("a") + $"<{wrapper}>" + MR("gone") + $"</{wrapper}></m:e><m:sup>" + MR("2") + "</m:sup></m:sSup>"));

        Assert.Equal(shown ? "before ${agone}^{2}$after\n" : "before $a^{2}$after\n", markdown);
    }

    [Theory]
    [MemberData(nameof(Wrappers))]
    public void MD_MTH_06_RevisionWrapperAfterTheDepthLimitFollowsTheAcceptedView(string wrapper, bool shown)
    {
        string markdown = Inline(Eq(Deep(MR("a")) + $"<{wrapper}>" + MR("gone") + $"</{wrapper}>" + MR("c")));

        Assert.Equal(shown, markdown.Contains("gone", StringComparison.Ordinal));
        Assert.DoesNotContain("$", markdown, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Wrappers))]
    public void MD_MTH_06_RevisionWrapperAfterTheBufferLimitFollowsTheAcceptedView(string wrapper, bool shown)
    {
        string markdown = Inline(Eq(MR(new string('b', 20000)) + $"<{wrapper}>" + MR("gone") + $"</{wrapper}>" + MR("c")));

        Assert.Equal(shown, markdown.Contains("gone", StringComparison.Ordinal));
    }

    private static string HiddenFraction => "<m:f><m:num>" + Hidden("x") + "</m:num><m:den>" + Hidden("y") + "</m:den></m:f>";

    public static TheoryData<string> DeletedWrappers => new() { "w:del", "m:del", "m:moveFrom", "w:moveFrom" };

    private static string Fraction(string num, string den) => "<m:f><m:num>" + num + "</m:num><m:den>" + den + "</m:den></m:f>";

    [Theory]
    [MemberData(nameof(DeletedWrappers))]
    public void MD_MTH_02_EquationWithOnlyDeletedRunsWritesNothing(string wrapper)
    {
        string deleted(string text) => $"<{wrapper}>" + MR(text) + $"</{wrapper}>";
        string equation = Eq(Fraction(deleted("x"), deleted("y")));

        Assert.Equal("before after\n", Inline(equation));
        Assert.Equal("before after\n", Display(equation));
    }

    [Theory]
    [MemberData(nameof(DeletedWrappers))]
    public void MD_MTH_02_EquationWithDeletedAndHiddenRunsWritesNothing(string wrapper)
    {
        string equation = Eq(Fraction($"<{wrapper}>" + MR("x") + $"</{wrapper}>", Hidden("y")));

        Assert.Equal("before after\n", Inline(equation));
        Assert.Equal("before after\n", Display(equation));
    }

    [Theory]
    [MemberData(nameof(DeletedWrappers))]
    public void MD_MTH_03_VisibleEmptyRunKeepsTheStructureNextToDeletedRuns(string wrapper)
    {
        string equation = Eq(Fraction(MR(""), $"<{wrapper}>" + MR("y") + $"</{wrapper}>"));

        Assert.Equal("before $\\frac{}{}$after\n", Inline(equation));
    }

    [Theory]
    [MemberData(nameof(DeletedWrappers))]
    public void MD_MTH_06_EquationWithOnlyDeletedRunsBeforeTheDepthLimitWritesNoLatex(string wrapper)
    {
        string equation = Eq(Fraction($"<{wrapper}>" + MR("x") + $"</{wrapper}>", $"<{wrapper}>" + MR("y") + $"</{wrapper}>") + Deep(Hidden("z")));

        Assert.Equal("before after\n", Inline(equation));
    }

    [Fact]
    public void MD_MTH_02_InlineEquationWithOnlyHiddenRunsDoesNotSplitTheParagraph()
    {
        Assert.Equal("before after\n", Inline(Eq(HiddenFraction)));
    }

    [Fact]
    public void MD_MTH_02_DisplayEquationWithOnlyHiddenRunsDoesNotSplitTheParagraph()
    {
        Assert.Equal("before after\n", Display(Eq(HiddenFraction)));
    }

    [Fact]
    public void MD_MTH_02_DisplayEquationWithOnlyHiddenRunsBetweenBlocksWritesNothing()
    {
        Assert.Equal("before\n\nafter\n", Md.Convert(Md.PT("before") + "<m:oMathPara>" + Eq(HiddenFraction) + "</m:oMathPara>" + Md.PT("after")));
    }

    [Fact]
    public void MD_MTH_02_EquationWithOnlyHiddenRunsInOtherStructuresWritesNothing()
    {
        string hiddenScript = "<m:sSup><m:e>" + Hidden("x") + "</m:e><m:sup>" + Hidden("y") + "</m:sup></m:sSup>";

        Assert.Equal("before after\n", Display(Eq(hiddenScript)));
        Assert.Equal("before after\n", Inline(Eq(hiddenScript)));
    }

    [Fact]
    public void MD_MTH_03_EmptyVisibleArgumentsStillWriteTheStructure()
    {
        string markdown = Inline(Eq("<m:f><m:num>" + MR("") + "</m:num><m:den>" + Hidden("y") + "</m:den></m:f>"));

        Assert.Equal("before $\\frac{}{}$after\n", markdown);
    }

    [Fact]
    public void MD_MTH_06_EquationWithOnlyHiddenRunsBeforeTheDepthLimitWritesNoLatex()
    {
        string markdown = Inline(Eq(HiddenFraction + Deep(Hidden("z"))));

        Assert.Equal("before after\n", markdown);
    }

    [Fact]
    public void HiddenFractionDoesNotExposeLinkTarget()
    {
        const string hidden = "<m:r><w:rPr><w:vanish/></w:rPr><m:t>x</m:t></m:r>";
        string equation = $"<m:oMath><m:f><m:num>{hidden}</m:num><m:den>{hidden}</m:den></m:f></m:oMath>";

        Assert.Equal("", ConvertWithLinks(P(Link("rId1", equation)), "https://example.org"));
    }

    [Fact]
    public void DeletedEquationDoesNotExposeLinkTarget()
    {
        string equation = "<m:oMath><w:del w:id=\"1\"><m:r><m:t>x</m:t></m:r></w:del></m:oMath>";

        Assert.Equal("", ConvertWithLinks(P(Link("rId1", equation)), "https://example.org"));
    }

    [Fact]
    public void PartlyHiddenEquationKeepsLink()
    {
        string equation = "<m:oMath><m:r><w:rPr><w:vanish/></w:rPr><m:t>x</m:t></m:r><m:r><m:t>y</m:t></m:r></m:oMath>";

        Assert.Equal("[$y$](https://example.org)\n", ConvertWithLinks(P(Link("rId1", equation)), "https://example.org"));
    }

    // A mixed equation is shown content, so the link around it behaves as it does around a visible equation.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartlyHiddenEquationInLinkMatchesVisibleEquation(bool display)
    {
        const string hidden = "<m:r><w:rPr><w:vanish/></w:rPr><m:t>x</m:t></m:r>";
        const string visible = "<m:r><m:t>y</m:t></m:r>";
        string Body(string runs) => display
            ? P(Link("rId1", $"<m:oMathPara><m:oMath>{runs}</m:oMath></m:oMathPara>"))
            : P(Link("rId1", $"<m:oMath>{runs}</m:oMath>"));

        string expected = ConvertWithLinks(Body(visible), "https://example.org");

        Assert.Equal(expected, ConvertWithLinks(Body(hidden + visible), "https://example.org"));
    }
}

using DocSight.Tests.TestSupport;
using Xunit;

namespace DocSight.Tests.Markdown;

// Hidden text in an equation that passed a limit (MD-MTH-06, MD-DOC-05). The text after the limit keeps the visibility rules of the conversion.
public sealed class EquationFallbackVisibilityTests
{
    private const string HiddenProperties = "<w:rPr><w:vanish/></w:rPr>";

    private static string Eq(string inner) => "<m:oMath>" + inner + "</m:oMath>";

    private static string MR(string text) => "<m:r><m:t>" + text + "</m:t></m:r>";

    private static string Hidden(string text) => "<m:r>" + HiddenProperties + "<m:t>" + text + "</m:t></m:r>";

    private static string Deep(string inner) =>
        string.Concat(Enumerable.Repeat("<m:e>", 70)) + inner + string.Concat(Enumerable.Repeat("</m:e>", 70));

    private static string Out(string equation) => Md.Convert(Md.P(Md.R("x "), equation, Md.R(" y")));

    [Fact]
    public void MD_MTH_06_HiddenRunsBeforeAndAfterTheDepthLimitAreDroppedFromTheText()
    {
        string markdown = Out(Eq(Hidden("SECRETONE") + MR("a") + Deep(MR("b") + Hidden("SECRETTWO")) + Hidden("SECRETTHREE") + MR("c")));

        Assert.DoesNotContain("SECRET", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("$", markdown, StringComparison.Ordinal);
        Assert.True(markdown.IndexOf('a', 2) < markdown.IndexOf('b', 2) && markdown.IndexOf('b', 2) < markdown.IndexOf('c', 2));
    }

    [Fact]
    public void MD_MTH_06_DeletedAndPropertySubtreesAfterTheDepthLimitAreDroppedFromTheText()
    {
        string markdown = Out(Eq(Deep(MR("a")) + "<w:del><m:r><m:t>SECRETDEL</m:t></m:r></w:del><m:fPr><m:r><m:t>SECRETPR</m:t></m:r></m:fPr>" + MR("c")));

        Assert.DoesNotContain("SECRET", markdown, StringComparison.Ordinal);
        Assert.Contains("c", markdown[2..], StringComparison.Ordinal);
    }

    [Fact]
    public void MD_MTH_06_HiddenRunThatPassesTheBufferLimitIsDroppedFromTheText()
    {
        string secret = new('S', 20000);

        string markdown = Out(Eq(MR("a") + Hidden(secret) + MR("c")));

        Assert.DoesNotContain("S", markdown, StringComparison.Ordinal);
        Assert.Equal("x ac y\n", markdown);
    }

    [Fact]
    public void MD_MTH_06_HiddenTextInARunBeforeTheBufferLimitIsDroppedFromTheText()
    {
        string run = "<m:r>" + HiddenProperties + "<m:t>SECRET</m:t><m:t>" + new string('S', 20000) + "</m:t></m:r>";

        string markdown = Out(Eq(MR("a") + run + MR("c") + Hidden("SECRET")));

        Assert.DoesNotContain("SECRET", markdown, StringComparison.Ordinal);
        Assert.Equal("x ac y\n", markdown);
    }

    [Fact]
    public void MD_MTH_06_VisibleRunThatPassesTheBufferLimitKeepsItsTextInOrder()
    {
        string run = "<m:r><m:t>first</m:t><m:t>" + new string('b', 20000) + "</m:t></m:r>";

        string markdown = Out(Eq(MR("a") + run + Hidden("SECRET") + MR("c")));

        Assert.DoesNotContain("SECRET", markdown, StringComparison.Ordinal);
        Assert.StartsWith("x afirstbbb", markdown, StringComparison.Ordinal);
        Assert.EndsWith("bbbc y\n", markdown, StringComparison.Ordinal);
    }
}

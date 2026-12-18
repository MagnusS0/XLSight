using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The heading scan reads a slide only when its bytes hold an element named ph: PS-SLD-02.
public sealed class HeadingPrefilterTests
{
    private static string Headings(string slideXml, PptxLimits? limits = null) =>
        TestSupport.Convert.ToHeadings(new DeckBuilder().Slide(Pml.TextBox("x")).Part("ppt/slides/slide1.xml", slideXml), limits: limits);

    private static string Markdown(string slideXml, PptxLimits? limits = null) =>
        TestSupport.Convert.ToMarkdown(new DeckBuilder().Slide(Pml.TextBox("x")).Part("ppt/slides/slide1.xml", slideXml), limits: limits);

    // The slide with the namespace of PresentationML bound to another prefix, or to none.
    private static string WithPrefix(string slideXml, string prefix) => prefix.Length == 0
        ? slideXml.Replace("<p:", "<", StringComparison.Ordinal).Replace("</p:", "</", StringComparison.Ordinal).Replace("xmlns:p=", "xmlns=", StringComparison.Ordinal)
        : slideXml.Replace("<p:", $"<{prefix}:", StringComparison.Ordinal).Replace("</p:", $"</{prefix}:", StringComparison.Ordinal).Replace("xmlns:p=", $"xmlns:{prefix}=", StringComparison.Ordinal);

    [Theory]
    [InlineData("p")]
    [InlineData("q")]
    [InlineData("pml")]
    [InlineData("")]
    public void PS_SLD_02_TitleIsFoundWhateverThePrefixOfTheNamespace(string prefix)
    {
        string xml = WithPrefix(Pml.Slide(Pml.TextBox("Logo") + Pml.Title("Hello")), prefix);

        Assert.Equal("# Slide 1: Hello\n", Headings(xml));
    }

    [Fact]
    public void PS_SLD_02_SlideWithoutAPlaceholderHasNoTitleAndKeepsItsText()
    {
        string xml = Pml.Slide(Pml.TextBox("Just text"));

        Assert.Equal("# Slide 1\n", Headings(xml));
        Assert.Equal("# Slide 1\n\nJust text\n", Markdown(xml));
    }

    [Theory]
    [InlineData("<!-- <p:ph type=\"title\"/> -->")]
    [InlineData("<!--<ph/>-->")]
    public void PS_SLD_02_PlaceholderInACommentIsNoTitle(string comment)
    {
        string xml = Pml.Slide(Pml.TextBox("Body")).Replace("<p:spTree>", "<p:spTree>" + comment, StringComparison.Ordinal);

        Assert.Equal("# Slide 1\n\nBody\n", Markdown(xml));
    }

    [Fact]
    public void PS_SLD_02_PlaceholderInACDataSectionIsText()
    {
        string xml = Pml.Slide(Pml.TextBox("<![CDATA[<p:ph type=\"title\"/>]]>"));

        Assert.Equal("# Slide 1\n", Headings(xml));
    }

    [Fact]
    public void PS_SLD_02_PlaceholderInAnAttributeValueIsNoTitle()
    {
        string xml = Pml.Slide(Pml.Shape(null, Pml.TextBody("Body"), cNvPrAttributes: "descr=\"x <p:ph type='title'/> y\" title=\"a:ph \""));

        Assert.Equal("# Slide 1\n", Headings(xml));
    }

    [Fact]
    public void PS_SLD_02_NamesThatOnlyContainPhAreNoPlaceholder()
    {
        string xml = Pml.Slide(Pml.Shape(null, Pml.TextBody("graph phone <b:photo/>"), cNvPrAttributes: "name=\"phase\""));

        Assert.Equal("# Slide 1\n", Headings(xml));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(64)]
    [InlineData(257)]
    public void PS_SLD_02_TitleIsFoundWhereverTheReadsSplitTheElementName(int readSize)
    {
        var limits = new PptxLimits { LexerReadSize = readSize };
        for (int pad = 0; pad < 24; pad++)
        {
            string xml = Pml.Slide(Pml.TextBox(new string('x', pad)) + Pml.Title("Hello"));

            Assert.Equal("# Slide 1: Hello\n", Headings(xml, limits));
        }
    }

    [Fact]
    public void PS_SLD_02_TitleIsFoundWhereverTheNameSitsAtTheEdgeOfTheLexerBuffer()
    {
        // The first read of the lexer takes 64 KiB. The title starts a few bytes before and after that edge, so the element name splits there.
        string shell = Pml.Slide(Pml.Title("Hello"));
        int fixedBytes = shell.IndexOf("<p:ph", StringComparison.Ordinal);
        string probe = Pml.Slide(Pml.TextBox(new string('x', 1000)) + Pml.Title("Hello"));
        int padBase = 65536 - (probe.IndexOf("<p:ph", StringComparison.Ordinal) - 1000);

        Assert.True(fixedBytes > 0);
        for (int pad = padBase - 12; pad <= padBase + 12; pad++)
        {
            string xml = Pml.Slide(Pml.TextBox(new string('x', pad)) + Pml.Title("Hello"));

            Assert.Equal("# Slide 1: Hello\n", Headings(xml));
        }
    }

    [Fact]
    public void PS_SLD_02_TitleBeyondTheFirstBufferOfALargePartIsFound()
    {
        string xml = Pml.Slide(Pml.TextBox(new string('x', 600_000)) + Pml.Title("Late"));

        Assert.Equal("# Slide 1: Late\n", Headings(xml));
    }

    [Fact]
    public void PS_SLD_02_LargeSlideWithoutAPlaceholderHasNoTitleAndIsConvertedWhole()
    {
        string text = new('x', 600_000);

        string markdown = Markdown(Pml.Slide(Pml.TextBox(text)));

        Assert.Equal($"# Slide 1\n\n{text}\n", markdown);
    }

    [Fact]
    public void PS_ERR_02_SlideCutAfterAPlaceholderFreePrefixHasTheNoticeAndNoTitle()
    {
        string xml = Pml.Slide(Pml.TextBox("before") + Pml.TextBox("Tail"));
        xml = xml[..xml.IndexOf("<a:t>Tail", StringComparison.Ordinal)];

        Assert.Equal("# Slide 1\n\nbefore\n\n> **[PptSight: slide 1 could not be read completely]**\n", Markdown(xml));
    }

    [Fact]
    public void PS_ERR_02_LargeSlideCutWithoutAPlaceholderHasTheNoticeAndNoTitle()
    {
        string xml = Pml.Slide(Pml.TextBox(new string('x', 600_000)) + Pml.TextBox("Tail"));
        xml = xml[..xml.IndexOf("<a:t>Tail", StringComparison.Ordinal)];

        string markdown = Markdown(xml);

        Assert.StartsWith("# Slide 1\n\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("> **[PptSight: slide 1 could not be read completely]**\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_ERR_02_SlideWithADocumentTypeDeclarationAndNoPlaceholderHasTheNotice()
    {
        string xml = Pml.Slide(Pml.TextBox("Body")).Replace("<p:cSld>", "<!DOCTYPE p:cSld [<!ENTITY e \"x\">]><p:cSld>", StringComparison.Ordinal);

        Assert.Equal("# Slide 1\n\nBody\n\n> **[PptSight: slide 1 could not be read completely]**\n", Markdown(xml));
    }

    [Fact]
    public void PS_LIM_01_SlideNestedPastTheLimitWithoutAPlaceholderFailsAndKeepsTheSlidesBefore()
    {
        string deep = string.Concat(Enumerable.Repeat("<a:x>", 300)) + string.Concat(Enumerable.Repeat("</a:x>", 300));
        var deck = new DeckBuilder().Slide(Pml.Title("One") + Pml.TextBox("first")).Slide(Pml.TextBox("two") + deep).Slide(Pml.Title("Three"));
        using PptxDocument document = PptxDocument.Open(deck.ToStream());
        using var output = new MemoryStream();

        PptSightException exception = Assert.Throws<PptSightException>(() => document.ConvertToMarkdown(output));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
        Assert.StartsWith("# Slide 1: One\n\nfirst\n", System.Text.Encoding.UTF8.GetString(output.ToArray()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(22)]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(100)]
    public void PS_LIM_01_SlideNestedPastTheLimitWithoutAPlaceholderFailsAlsoWhenTheOutputLimitCutsItFirst(int maxOutputBytes)
    {
        string deep = string.Concat(Enumerable.Repeat("<a:x>", 300)) + string.Concat(Enumerable.Repeat("</a:x>", 300));
        var deck = new DeckBuilder()
            .Slide(Pml.Title("One") + Pml.TextBox("first"))
            .Slide(Pml.TextBox("two two two two two two two two") + deep + Pml.TextBox("after"))
            .Slide(Pml.Title("Three"));
        using PptxDocument document = PptxDocument.Open(deck.ToStream());

        PptSightException exception = Assert.Throws<PptSightException>(
            () => document.ConvertToMarkdown(new MemoryStream(), new PptxMarkdownOptions { MaxOutputBytes = maxOutputBytes }));

        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }

    [Fact]
    public void PS_LIM_01_SlideWhoseTitleComesAfterTheFirstBufferIsChargedForEachOfItsThreeInflates()
    {
        string xml = Pml.Slide(Pml.TextBox(new string('x', 600_000)) + Pml.Title("Late"));
        var deck = new DeckBuilder().Slide(Pml.TextBox("x")).Part("ppt/slides/slide1.xml", xml);

        Assert.Equal("# Slide 1: Late\n", TestSupport.Convert.ToHeadings(deck, limits: new PptxLimits { MaxInflateBytes = 2_000_000 }));
        PptSightException exception = Assert.Throws<PptSightException>(() => TestSupport.Convert.ToMarkdown(deck, limits: new PptxLimits { MaxInflateBytes = 1_500_000 }));
        Assert.Equal(PptSightErrorKind.LimitExceeded, exception.Kind);
    }
}

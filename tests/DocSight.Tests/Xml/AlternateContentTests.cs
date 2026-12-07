using DocSight.Internal.Xml;
using Xunit;
using static DocSight.Tests.TestSupport.XmlEventSupport;

namespace DocSight.Tests.Xml;

public sealed class AlternateContentTests
{
    private static readonly string s_declarations = $""" xmlns:mc="{Mc}" xmlns:wps="{Wps}" xmlns:w14="{W14}" """;

    private static string Branch(string text) => $"<w:r><w:t>{text}</w:t></w:r>";

    private static string Expected(params string[] texts)
    {
        var lines = new List<string> { "<W:document>", "  <W:p>" };
        foreach (string text in texts)
        {
            lines.AddRange(["    <W:r>", "      <W:t>", $"        \"{text}\"", "      </W:t>", "    </W:r>"]);
        }

        lines.AddRange(["  </W:p>", "</W:document>"]);
        return Lines([.. lines]);
    }

    private static string Pick(string choice, string fallback) =>
        $"""<mc:AlternateContent><mc:Choice Requires="wps">{choice}</mc:Choice><mc:Fallback>{fallback}</mc:Fallback></mc:AlternateContent>""";

    private static string InParagraph(string alternateContent) =>
        Doc($"<w:p>{alternateContent}</w:p>", s_declarations);

    [Fact]
    public void ChoiceWithUnderstoodRequires_IsTakenAndFallbackIsSkipped()
    {
        string xml = InParagraph(
            $"""<mc:AlternateContent><mc:Choice Requires="wps">{Branch("choice")}</mc:Choice><mc:Fallback>{Branch("fallback")}</mc:Fallback></mc:AlternateContent>""");

        string dump = Dump(xml, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(Expected("choice"), dump);
        Assert.Equal(1, reader.SkippedAlternateContentBranchCount);
    }

    [Fact]
    public void ChoiceRequiringAnUnderstoodNamespace_BindsPrefixesInTheScopeOfTheChoiceElement()
    {
        string xml = Doc(
            $"""<w:p><mc:AlternateContent xmlns:mc="{Mc}"><mc:Choice Requires="late" xmlns:late="{Wps}">{Branch("choice")}</mc:Choice><mc:Fallback>{Branch("fallback")}</mc:Fallback></mc:AlternateContent></w:p>""");

        Assert.Equal(Expected("choice"), Dump(xml));
    }

    [Theory]
    [InlineData("w14")]
    [InlineData("wps w14")]
    [InlineData("w14 wps")]
    [InlineData("undeclared")]
    public void ChoiceWithAnyNamespaceThatIsNotUnderstood_IsSkippedAndFallbackIsTaken(string requires)
    {
        string xml = InParagraph(
            $"""<mc:AlternateContent><mc:Choice Requires="{requires}">{Branch("choice")}</mc:Choice><mc:Fallback>{Branch("fallback")}</mc:Fallback></mc:AlternateContent>""");

        Assert.Equal(Expected("fallback"), Dump(xml));
    }

    [Fact]
    public void ChoiceWithoutRequires_IsUnderstood()
    {
        string xml = InParagraph(
            $"""<mc:AlternateContent><mc:Choice>{Branch("choice")}</mc:Choice><mc:Fallback>{Branch("fallback")}</mc:Fallback></mc:AlternateContent>""");

        Assert.Equal(Expected("choice"), Dump(xml));
    }

    [Fact]
    public void OnlyTheFirstQualifyingChoice_IsTaken()
    {
        string xml = InParagraph(
            $"""<mc:AlternateContent><mc:Choice Requires="w14">{Branch("one")}</mc:Choice><mc:Choice Requires="wps">{Branch("two")}</mc:Choice><mc:Choice Requires="wps">{Branch("three")}</mc:Choice><mc:Fallback>{Branch("fallback")}</mc:Fallback></mc:AlternateContent>""");

        Assert.Equal(Expected("two"), Dump(xml));
    }

    [Fact]
    public void NoQualifyingChoiceAndNoFallback_RendersNothing()
    {
        string xml = InParagraph(
            $"""<mc:AlternateContent><mc:Choice Requires="w14">{Branch("choice")}</mc:Choice></mc:AlternateContent>""");

        Assert.Equal(Expected(), Dump(xml));
    }

    [Fact]
    public void ElementsInsideAlternateContentThatAreNotBranches_AreSkipped()
    {
        string xml = InParagraph(
            $"""<mc:AlternateContent>{Branch("stray")}text<mc:Choice>{Branch("choice")}</mc:Choice></mc:AlternateContent>""");

        Assert.Equal(Expected("choice"), Dump(xml));
    }

    [Fact]
    public void AlternateContent_AppliesAtBlockParagraphAndRunLevel()
    {
        string xml = Doc(
            Pick("<w:p><w:r><w:t>block</w:t></w:r></w:p>", "<w:p><w:r><w:t>no</w:t></w:r></w:p>")
            + "<w:p>"
            + Pick(Branch("para"), Branch("no"))
            + "<w:r>"
            + Pick("<w:t>run</w:t>", "<w:t>no</w:t>")
            + "</w:r></w:p>",
            s_declarations);

        string dump = Dump(xml);

        Assert.Equal(
            Lines(
                "<W:document>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"block\"",
                "      </W:t>",
                "    </W:r>",
                "  </W:p>",
                "  <W:p>",
                "    <W:r>",
                "      <W:t>",
                "        \"para\"",
                "      </W:t>",
                "    </W:r>",
                "    <W:r>",
                "      <W:t>",
                "        \"run\"",
                "      </W:t>",
                "    </W:r>",
                "  </W:p>",
                "</W:document>"),
            dump);
    }

    [Fact]
    public void NestedAlternateContent_SelectsABranchAtEachLevel()
    {
        string inner = $"""<mc:AlternateContent><mc:Choice Requires="w14">{Branch("no")}</mc:Choice><mc:Fallback>{Branch("inner-fallback")}</mc:Fallback></mc:AlternateContent>""";
        string xml = InParagraph(
            $"""<mc:AlternateContent><mc:Choice Requires="wps">{inner}</mc:Choice><mc:Fallback>{Branch("outer")}</mc:Fallback></mc:AlternateContent>""");

        Assert.Equal(Expected("inner-fallback"), Dump(xml));
    }

    [Fact]
    public void ChoiceOutsideAlternateContent_IsSkipped()
    {
        string xml = InParagraph($"<mc:Choice>{Branch("orphan")}</mc:Choice>");

        Assert.Equal(Expected(), Dump(xml));
    }

    [Fact]
    public void IgnorableNamespaceElement_IsSkippedLikeAnyOtherUnknownNamespace()
    {
        string withIgnorable = Doc(
            """<w:p mc:Ignorable="ext"><ext:note>hidden</ext:note><w:r><w:t>kept</w:t></w:r></w:p>""",
            $""" xmlns:mc="{Mc}" xmlns:ext="urn:ext" mc:Ignorable="ext" """);
        string withoutIgnorable = Doc(
            """<w:p><ext:note>hidden</ext:note><w:r><w:t>kept</w:t></w:r></w:p>""",
            """ xmlns:ext="urn:ext" """);

        string dump = Dump(withIgnorable, chunkSize: null, out OoxmlReader reader);

        Assert.Equal(Expected("kept"), dump);
        Assert.Equal(dump, Dump(withoutIgnorable));
        Assert.Equal(1, reader.SkippedUnknownNamespaceCount);
    }
}

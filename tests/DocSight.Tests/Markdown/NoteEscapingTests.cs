using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;

namespace DocSight.Tests.Markdown;

// What follows a note reference must not turn it into a link or a definition, and a literal [^ must not parse as a reference (MD-ESC-07).
public sealed class NoteEscapingTests
{
    private static readonly (string Id, string Target)[] s_links = [("rId1", "http://x.example/")];

    private static string Notes() => NotesXml.Footnotes(TextNote(1, "note"));

    private static string Convert(string body, string? notes = null, DocxLimits? limits = null) =>
        Md.Convert(DocxWithNotes(body, notes ?? Notes(), links: s_links), limits is null ? null : Options(limits));

    private static string Box(string content) =>
        "<w:r><w:drawing><wp:inline><a:graphic><a:graphicData><wps:wsp><wps:txbx><w:txbxContent>" + content + "</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:inline></w:drawing></w:r>";

    /// <summary>The cases and the Markdown that DocSight writes. A renderer must read each as one reference to the note and no extra link.</summary>
    public static TheoryData<string, string, string> Cases => new()
    {
        { "paren", P(R("Year"), FootnoteRef(1), R("(2009) here")), "Year[^1]\\(2009) here\n\n[^1]: note\n" },
        { "bracket", P(R("Year"), FootnoteRef(1), R("[x] here")), "Year[^1]\\[x] here\n\n[^1]: note\n" },
        { "leading colon", P(FootnoteRef(1), R(": text")), "[^1]\\: text\n\n[^1]: note\n" },
        { "colon after a hard break", P(R("a"), "<w:r><w:br/></w:r>", FootnoteRef(1), R(": text")), "a\\\n[^1]\\: text\n\n[^1]: note\n" },
        { "colon in the middle of a line", P(R("a"), FootnoteRef(1), R(": text")), "a[^1]: text\n\n[^1]: note\n" },
        { "bang", P(R("Wow!"), FootnoteRef(1), R(" end")), "Wow\\![^1] end\n\n[^1]: note\n" },
        { "link text", P(Link("rId1", R("see"), FootnoteRef(1), R(" here")), R(" end")), "[see here](http://x.example/)[^1] end\n\n[^1]: note\n" },
        { "link without text", P(R("a "), Link("rId1", FootnoteRef(1)), R(" end")), "a [http://x.example/](http://x.example/)[^1] end\n\n[^1]: note\n" },
        { "followed by a link", P(R("a"), FootnoteRef(1), Link("rId1", R("see"))), "a[^1][see](http://x.example/)\n\n[^1]: note\n" },
        { "two references", P(R("a"), FootnoteRef(1), FootnoteRef(1), R("(b)")), "a[^1][^1]\\(b)\n\n[^1]: note\n" },
        { "emphasis after a reference", P(R("a"), FootnoteRef(1), R("(b)", "<w:b/>")), "a[^1]**(b)**\n\n[^1]: note\n" },
        { "literal brackets", P(FootnoteRef(1), R(" [^1] and [^x]")), "[^1] \\[^1] and \\[^x]\n\n[^1]: note\n" },
        { "literal after a hard break", P(R("a"), FootnoteRef(1), "<w:r><w:br/></w:r>", R("[^1]: not a definition")), "a[^1]\\\n\\[^1]: not a definition\n\n[^1]: note\n" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void MD_ESC_07_TextAroundAReferenceIsWrittenSoThatItStaysOneReference(string name, string body, string expected)
    {
        Assert.False(string.IsNullOrEmpty(name));
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_ESC_07_ReferenceInTheTextOfALinkThatIsWrittenInPiecesFollowsItsPiece()
    {
        // The link is larger than the paragraph buffer, so it is written in pieces. Each piece is a complete link.
        string words = string.Join(' ', Enumerable.Repeat("word", 12));
        string body = P(Link("rId1", R(words), FootnoteRef(1), R(" " + words)));

        string markdown = Convert(body, limits: new DocxLimits { ParagraphBufferBytes = 64 });

        Assert.Equal(1, CountOf(markdown[..markdown.IndexOf("\n\n[^1]:", StringComparison.Ordinal)], "[^1]"));
        Assert.Matches(@"\]\(http://x\.example/\)\[\^1\]", markdown);
        Assert.DoesNotMatch(@"\[[^\]]*\[\^1\]", markdown);
    }

    [Fact]
    public void MD_ESC_07_ParenAfterAReferenceThatEndsAPieceIsEscapedInTheNextPiece()
    {
        string body = P(R(new string('a', 40) + " "), FootnoteRef(1), R("(2009) " + new string('b', 40)));

        string markdown = Convert(body, limits: new DocxLimits { ParagraphBufferBytes = 64, ParagraphBufferItems = 8 });

        Assert.DoesNotContain("[^1](", markdown, StringComparison.Ordinal);
        Assert.Contains("[^1]\\(2009)", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ESC_07_BracketCaretIsEscapedAtTheStartOfADefinitionLine()
    {
        string body = P(R("a"), FootnoteRef(1));
        string notes = NotesXml.Footnotes(Note("1", PT("[^2]: inside") + PT("second") + P(R("x"), "<w:r><w:br/></w:r>", R("[^3]: after break"))));

        Assert.Equal("a[^1]\n\n[^1]: \\[^2]: inside\n\n    second\n\n    x\\\n    \\[^3]: after break\n", Convert(body, notes));
    }

    [Fact]
    public void MD_ESC_07_ReferenceInATableCellIsWrittenInTheCell()
    {
        string body = Tbl.Table(Tbl.Row("h1", "h2"), Tbl.Tr(Tbl.Tc(P(R("a"), FootnoteRef(1), R("(b) | c"))), Tbl.Cell("d")));

        string markdown = Convert(body);

        Assert.Contains("a[^1]\\(b) \\| c", markdown, StringComparison.Ordinal);
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}

using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// Random paragraphs converted with tiny paragraph, item and table buffers. The seams force every piece boundary that a
// large document reaches only at 64 KiB or 4096 items. Three properties hold for every seed:
//   (a) the conversion throws nothing, so in particular no exception that is not a DocSightException;
//   (b) the text is the same with and without pieces;
//   (c) the output has no raw HTML from document text and no accidental image or entity.
public sealed class BufferBoundaryFuzzTests
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly string s_relationships = HyperlinkRelationships(("rId1", "https://example.com/a"), ("rId2", "docs/read.docx"));

    // The alphabet has no '*', '~', '(' or ')': the first two are the emphasis markers that the converter writes itself,
    // and the others end a link destination, so the checks below can tell syntax from text.
    private static readonly string[] s_words =
    [
        "alpha", "beta", "<", "&", "!", "<img src=x onerror=alert(1)>", "<script>", "</b>", "<!--", "<?x", "&lt;b&gt;", "&amp;", "&#65;", "&copy",
        "[x]", "]", "_", "`", "\\", "|", "#", "1.", "-", ">", "$5", "é☃\U0001F600", "https://e.com", " ", "  ", "wordwordwordwordwordword",
    ];

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(0, 500)];

    private static string Text(Random random)
    {
        var text = new StringBuilder();
        int count = random.Next(1, 6);
        for (int i = 0; i < count; i++)
        {
            text.Append(s_words[random.Next(s_words.Length)]);
            if (random.Next(3) == 0)
            {
                text.Append(' ');
            }
        }

        return text.ToString();
    }

    private static string Run(Random random)
    {
        string text = Text(random);
        return random.Next(10) switch
        {
            0 => R(text, "<w:b/>"),
            1 => R(text, "<w:i/>"),
            2 => R(text, "<w:strike/>"),
            3 => "<w:r><w:br/></w:r>",
            4 => Link(random.Next(2) == 0 ? "rId1" : "rId2", R(text), random.Next(2) == 0 ? R(Text(random), "<w:b/>") : string.Empty),
            5 => "<w:bookmarkStart w:id=\"" + random.Next(1, 1000).ToString(CultureInfo.InvariantCulture) + "\" w:name=\"bm" + random.Next(100).ToString(CultureInfo.InvariantCulture) + "\"/>",
            _ => R(text),
        };
    }

    private static string Paragraph(Random random) => Paragraph(random, out _);

    private static string Paragraph(Random random, out string[] content)
    {
        int runs = random.Next(1, 40);
        content = [.. Enumerable.Range(0, runs).Select(_ => Run(random))];
        return random.Next(6) switch
        {
            0 => PWith("<w:pStyle w:val=\"Heading1\"/>", content),
            1 => PWith("<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr>", content),
            _ => P(content),
        };
    }

    private static string Body(int seed, bool tables = true)
    {
        var random = new Random(seed);
        var body = new StringBuilder();
        int blocks = random.Next(1, 5);
        for (int i = 0; i < blocks; i++)
        {
            if (tables && random.Next(5) == 0)
            {
                body.Append(Table(Tr(Tc(Paragraph(random)), Tc(Paragraph(random))), Tr(Tc(Paragraph(random)), Tc(Paragraph(random)))));
            }
            else
            {
                body.Append(Paragraph(random));
            }
        }

        return body.ToString();
    }

    private static byte[] Package(string body) =>
        Docx(body, StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")), relationships: s_relationships, numbering: NumberingXml.BulletAndDecimal());

    private static string Convert(byte[] docx, DocxLimits? limits, long maxBytes = long.MaxValue)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        DocxMarkdown.Convert(stream, writer, Options(limits, maxBytes));
        return s_strictUtf8.GetString(writer.WrittenSpan);
    }

    private static DocxLimits TinyPieces(Random random) =>
        new() { ParagraphBufferBytes = random.Next(16, 120), ParagraphBufferItems = random.Next(InlineItemsMinimum, 30) };

    private const int InlineItemsMinimum = 8;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_LIM_02_TextIsTheSameInPiecesAndInOneParagraphAndOutputHasNoRawHtml(int seed)
    {
        byte[] docx = Package(Body(seed, tables: false));
        DocxLimits tiny = TinyPieces(new Random(seed + 7));

        string whole = Convert(docx, new DocxLimits());
        string pieces = Convert(docx, tiny);

        AssertNoRawHtml(whole);
        AssertNoRawHtml(pieces);
        Assert.Equal(PlainText(whole), PlainText(pieces));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_LIM_03_TinyParagraphAndTableBuffersConvertWithoutAnyException(int seed)
    {
        byte[] docx = Package(Body(seed));
        var random = new Random(seed + 13);
        DocxLimits tiny = TinyPieces(random) with { TableBufferRows = random.Next(2, 6), TableBufferBytes = random.Next(256, 2000) };

        string markdown = Convert(docx, tiny);

        AssertNoRawHtml(markdown);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void MD_DOC_06_TinyBuffersCutAtAnyLimitGiveOnlyTypedErrorsAndNoRawHtml(int seed)
    {
        byte[] docx = Package(Body(seed));
        var random = new Random(seed + 29);
        DocxLimits tiny = TinyPieces(random);
        string full = Convert(docx, tiny);

        for (int i = 0; i < 6; i++)
        {
            long limit = random.NextInt64(0, full.Length + 80);
            string cut = Convert(docx, tiny, limit);

            Assert.True(Encoding.UTF8.GetByteCount(cut) <= limit);
            AssertNoRawHtml(cut);
        }
    }

    // Each of the following pieces came out of a seed of the property above. They keep the cause visible.
    [Fact]
    public void MD_LIM_02_NameThatReachesTheEndOfAPieceDoesNotFormAnEntityWithTheNextPiece()
    {
        byte[] docx = Docx(PT(new string('a', 40) + "&amp; x"));

        string markdown = Convert(docx, new DocxLimits { ParagraphBufferBytes = 42 });

        Assert.Equal(new string('a', 40) + "&amp;amp; x\n", markdown);
    }

    [Fact]
    public void MD_LIM_02_LinkThatStartedInAnEarlierPieceStaysOpenUntilItsEnd()
    {
        string link = Link("rId1", R("one two three four five six seven eight nine ten"));
        byte[] docx = Docx(P(R("start "), link, R(" after")), relationships: s_relationships);

        string pieces = Convert(docx, new DocxLimits { ParagraphBufferBytes = 20 });

        Assert.Equal("start one two three four five six seven eight nine ten after", PlainText(pieces));
        Assert.EndsWith("](https://example.com/a) after\n", pieces, StringComparison.Ordinal);
        Assert.Equal(pieces.Count(static c => c == '['), pieces.Split("](https://example.com/a)").Length - 1);
    }

    [Fact]
    public void MD_LIM_02_WhiteSpaceThatFillsAPieceOnItsOwnStillSeparatesTheWordsAroundIt()
    {
        byte[] docx = Docx(P(R("abcdefghijklmnopqrst "), Link("rId1", R("link text"))), relationships: s_relationships);

        string markdown = Convert(docx, new DocxLimits { ParagraphBufferBytes = 20 });

        Assert.Equal("abcdefghijklmnopqrst link text", PlainText(markdown));
    }

    [Fact]
    public void MD_LIM_02_LinkTextThatBeginsWithWhiteSpaceKeepsTheSeparationWhenAPieceEndsThere()
    {
        byte[] docx = Docx(P(R("before_"), Link("rId1", R("  " + new string('w', 40)))), relationships: s_relationships);

        string pieces = Convert(docx, new DocxLimits { ParagraphBufferBytes = 28 });

        Assert.Equal("before_ " + new string('w', 40), PlainText(pieces));
    }

    [Fact]
    public void MD_LIM_02_BreaksUpToTheItemCapBeforeALongRunDoNotOverflowTheItemArray()
    {
        string body = P(string.Concat(Enumerable.Repeat("<w:r><w:br/></w:r>", 4095)), R(string.Concat(Enumerable.Repeat("a b ", 30000))));

        string markdown = Convert(Docx(body), new DocxLimits());

        Assert.Equal(30000, markdown.Count(static c => c == 'b'));
    }

    [Fact]
    public void MD_ESC_02_AngleBracketAtTheEndOfAPieceDoesNotFormATagWithTheNextPiece()
    {
        string body = PT(new string('a', 65535) + "<img src=x onerror=alert(1)>");

        string markdown = Convert(Docx(body), new DocxLimits());

        AssertNoRawHtml(markdown);
        Assert.Contains("\\<img", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_ESC_02_AmpersandAtTheEndOfAPieceDoesNotFormAnEntityWithTheNextPiece()
    {
        string body = PT(new string('a', 65535) + "&lt;b&gt;");

        string markdown = Convert(Docx(body), new DocxLimits());

        AssertNoRawHtml(markdown);
        Assert.Equal(new string('a', 65535) + "&amp;lt;b&amp;gt;\n", markdown);
    }

    [Fact]
    public void MD_ESC_02_ExclamationMarkAtTheEndOfAPieceDoesNotFormAnImageWithALinkInTheNextPiece()
    {
        string body = P(R(new string('a', 40) + "!"), Link("rId1", R("link")));
        var tiny = new DocxLimits { ParagraphBufferBytes = 41 };

        string markdown = Convert(Docx(body, relationships: s_relationships), tiny);

        AssertNoRawHtml(markdown);
    }

    // Text without syntax: escapes and entities are decoded, the converter's own markup (emphasis markers, link brackets and
    // destinations, anchors, breaks) is removed, and white space is one space. Equal text means equal rendering.
    private static string PlainText(string markdown)
    {
        var text = new StringBuilder();
        for (int i = 0; i < markdown.Length; i++)
        {
            char c = markdown[i];
            if (c == '\\' && i + 1 < markdown.Length)
            {
                // A delimiter is escaped only when a partner could pair with it, and a piece of a long paragraph cannot see the partners of the
                // pieces after it. The same delimiter is then escaped in one output and not in the other, so the comparison leaves all of them out.
                if (markdown[i + 1] is not ('*' or '~' or '['))
                {
                    text.Append(markdown[i + 1] == '\n' ? ' ' : markdown[i + 1]);
                }

                i++;
            }
            else if (At(markdown, i, "&amp;"))
            {
                text.Append('&');
                i += 4;
            }
            else if (At(markdown, i, "<a id=\""))
            {
                i = markdown.IndexOf("\"></a>", i, StringComparison.Ordinal) + 5;
            }
            else if (At(markdown, i, "<br>"))
            {
                text.Append(' ');
                i += 3;
            }
            else if (c is '*' or '~' or '[')
            {
                continue;
            }
            else if (At(markdown, i, "]("))
            {
                i = markdown.IndexOf(')', i);
            }
            else
            {
                text.Append(c);
            }
        }

        return string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    // The converter writes only its own <a id> anchors and <br> as HTML. A '<' or '&' of the document text is escaped, and '!' before '[' is escaped.
    private static void AssertNoRawHtml(string markdown)
    {
        for (int i = 0; i < markdown.Length; i++)
        {
            char c = markdown[i];
            if (c == '\\')
            {
                i++;
            }
            else if (c == '<')
            {
                if (At(markdown, i, "<a id=\""))
                {
                    int close = markdown.IndexOf("\"></a>", i, StringComparison.Ordinal);
                    Assert.True(close > 0, "unclosed anchor: " + Around(markdown, i));
                    i = close + 5;
                }
                else if (At(markdown, i, "<br>"))
                {
                    i += 3;
                }
                else
                {
                    // A '<' starts a tag, comment, declaration or instruction only before a letter, '/', '!' or '?'.
                    bool startsMarkup = i + 1 < markdown.Length && (char.IsAsciiLetter(markdown[i + 1]) || markdown[i + 1] is '/' or '!' or '?');
                    Assert.False(startsMarkup, "raw '<' from document text: " + Around(markdown, i));
                }
            }
            else if (c == '&')
            {
                if (At(markdown, i, "&amp;"))
                {
                    i += 4;
                    continue;
                }

                int end = i + 1;
                while (end < markdown.Length && char.IsAsciiLetterOrDigit(markdown[end]))
                {
                    end++;
                }

                bool reference = (i + 1 < markdown.Length && markdown[i + 1] == '#') || (end > i + 1 && end < markdown.Length && markdown[end] == ';');
                Assert.False(reference, "raw '&' that forms a reference: " + Around(markdown, i));
            }
            else if (c == '!')
            {
                Assert.False(i + 1 < markdown.Length && markdown[i + 1] == '[', "an image from document text: " + Around(markdown, i));
            }
        }
    }

    private static bool At(string text, int index, string value) => string.CompareOrdinal(text, index, value, 0, value.Length) == 0;

    private static string Around(string text, int index) => text[Math.Max(0, index - 40)..Math.Min(text.Length, index + 60)];
}

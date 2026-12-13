using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryXml;

namespace DocSight.Tests.Markdown;

/// <summary>The headers and footers that <see cref="DocxMarkdownOptions.IncludeHeadersAndFooters"/> writes (MD-DOC-10, MD-LIM-09).</summary>
public sealed class HeaderFooterTests
{
    private static byte[] Simple(string headerText = "Head", string footerText = "Foot") =>
        StoryXml.Docx(PT("Body"), H("header1.xml", Header(PT(headerText))), F("footer1.xml", Footer(PT(footerText))));

    [Fact]
    public void MD_DOC_05_HeadersAndFootersAreNotWrittenByDefault()
    {
        Assert.Equal("Body\n", Md.Convert(Simple()));
    }

    [Fact]
    public void MD_DOC_10_HeaderGoesBeforeTheBodyAndFooterAfterIt()
    {
        Assert.Equal(
            "<!-- header -->\n\nHead\n\n<!-- /header -->\n\nBody\n\n<!-- footer -->\n\nFoot\n\n<!-- /footer -->\n",
            StoryXml.Convert(Simple(), HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_TextThatRepeatsAcrossSectionsIsWrittenOnce()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            H("header1.xml", Header(PT("Company"))),
            H("header2.xml", Header(P(R("Com"), R("pany  ")))),
            H("header3.xml", Header(PT("Company"))));

        Assert.Equal("<!-- header -->\n\nCompany\n\n<!-- /header -->\n\nBody\n", StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_FirstEvenAndDefaultHeadersAreWrittenInTheOrderOfTheirRelationships()
    {
        string section = "<w:sectPr><w:headerReference w:type=\"even\" r:id=\"rIdS1\"/><w:headerReference w:type=\"default\" r:id=\"rIdS0\"/>"
            + "<w:headerReference w:type=\"first\" r:id=\"rIdS2\"/><w:titlePg/></w:sectPr>";
        byte[] docx = StoryXml.Docx(
            PT("Body") + section,
            H("header1.xml", Header(PT("Default"))),
            H("header2.xml", Header(PT("Even"))),
            H("header3.xml", Header(PT("First"))));

        Assert.Equal(
            "<!-- header -->\n\nDefault\n\n<!-- /header -->\n\n<!-- header -->\n\nEven\n\n<!-- /header -->\n\n<!-- header -->\n\nFirst\n\n<!-- /header -->\n\nBody\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_HeadersOfSeveralSectionsAreComparedAcrossSections()
    {
        string first = "<w:p><w:pPr><w:sectPr><w:headerReference w:type=\"default\" r:id=\"rIdS0\"/></w:sectPr></w:pPr></w:p>";
        string last = "<w:sectPr><w:headerReference w:type=\"default\" r:id=\"rIdS1\"/><w:footerReference w:type=\"default\" r:id=\"rIdS2\"/></w:sectPr>";
        byte[] docx = StoryXml.Docx(
            PT("One") + first + PT("Two") + last,
            H("header1.xml", Header(PT("Chapter one"))),
            H("header2.xml", Header(PT("Chapter two"))),
            F("footer1.xml", Footer(PT("Confidential"))),
            F("footer2.xml", Footer(PT("Confidential"))));

        Assert.Equal(
            "<!-- header -->\n\nChapter one\n\n<!-- /header -->\n\n<!-- header -->\n\nChapter two\n\n<!-- /header -->\n\nOne\n\nTwo\n\n"
                + "<!-- footer -->\n\nConfidential\n\n<!-- /footer -->\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_EmptyOrHiddenHeaderIsLeftOut()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            H("header1.xml", Header("<w:p/>")),
            H("header2.xml", Header(P(R("secret", "<w:vanish/>")))),
            H("header3.xml", Header(P(R("   ")))),
            F("footer1.xml", Footer()));

        Assert.Equal("Body\n", StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_MissingOrDamagedPartIsLeftOut()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            ("header", "missing.xml", null),
            H("header1.xml", "<w:hdr><w:p>"),
            H("header2.xml", Header(PT("Kept"))),
            ("header", "../word/document.xml", null));

        Assert.Equal("<!-- header -->\n\nKept\n\n<!-- /header -->\n\nBody\n", StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_FieldWritesItsCachedResult()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            F("footer1.xml", Footer(P(R("Page "), Field(" PAGE ", R("3")), R(" of "), Field(" NUMPAGES ", R("9"))))));

        Assert.Equal("Body\n\n<!-- footer -->\n\nPage 3 of 9\n\n<!-- /footer -->\n", StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_TableAndTextBoxInAHeaderAreWrittenAsInTheBody()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            H("header1.xml", Header(Tbl.Table(Tbl.Row("Name", "Rev"), Tbl.Row("Spec", "2")), P(R("Logo "), StoryHarness.Box(PT("Boxed"))))));

        Assert.Equal(
            "<!-- header -->\n\n| Name | Rev |\n| --- | --- |\n| Spec | 2 |\n\nLogo\n\nBoxed\n\n<!-- /header -->\n\nBody\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_NoteReferenceInAHeaderTakesTheFirstNumber()
    {
        byte[] docx = StoryXml.Docx(
            P(R("Body"), NotesXml.FootnoteRef(2)),
            NotesXml.SeparatedFootnotes(NotesXml.TextNote(1, "Header note"), NotesXml.TextNote(2, "Body note")),
            null,
            null,
            H("header1.xml", Header(P(R("Head"), NotesXml.FootnoteRef(1)))));

        Assert.Equal(
            "<!-- header -->\n\nHead[^1]\n\n<!-- /header -->\n\nBody[^2]\n\n[^1]: Header note\n\n[^2]: Body note\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_HeaderWithOnlyAFootnoteReferenceIsWrittenAndTakesTheFirstNumber()
    {
        byte[] docx = StoryXml.Docx(
            P(R("Body"), NotesXml.FootnoteRef(2)),
            NotesXml.SeparatedFootnotes(NotesXml.TextNote(1, "Header note"), NotesXml.TextNote(2, "Body note")),
            null,
            null,
            H("header1.xml", Header(P(NotesXml.FootnoteRef(1)))));

        Assert.Equal(
            "<!-- header -->\n\n[^1]\n\n<!-- /header -->\n\nBody[^2]\n\n[^1]: Header note\n\n[^2]: Body note\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_NOTE_03_HeadersThatDifferOnlyInTheirFootnoteAreBothWritten()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            NotesXml.SeparatedFootnotes(NotesXml.TextNote(1, "One"), NotesXml.TextNote(2, "Two")),
            null,
            null,
            H("header1.xml", Header(P(NotesXml.FootnoteRef(1)))),
            H("header2.xml", Header(P(NotesXml.FootnoteRef(2)))));

        Assert.Equal(
            "<!-- header -->\n\n[^1]\n\n<!-- /header -->\n\n<!-- header -->\n\n[^2]\n\n<!-- /header -->\n\nBody\n\n[^1]: One\n\n[^2]: Two\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_NOTE_04_HeaderWithOnlyAnEndnoteReferenceIsWritten()
    {
        byte[] docx = HeaderPackage(
            Header(P(NotesXml.EndnoteRef(1))),
            null,
            ("endnotes", "endnotes.xml", NotesXml.SeparatedEndnotes(NotesXml.TextNote(1, "End note", endnote: true))));

        Assert.Equal(
            "<!-- header -->\n\n[^1]\n\n<!-- /header -->\n\nBody\n\n[^1]: End note\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_NOTE_05_HeaderWithOnlyACommentReferenceIsWrittenWithItsMarker()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            H("header1.xml", Header(P(StoryXml.Ref(1)))),
            C(CommentsPart(Comment(1, "Ann", PT("Check this")))));

        string markdown = StoryXml.Convert(docx, Both);

        Assert.Equal("<!-- header -->\n\n<!-- comment 1 -->\n\n<!-- /header -->\n\nBody\n\n<!-- comments -->\n\n- Comment 1 (Ann): Check this\n\n<!-- /comments -->\n", markdown);
    }

    [Fact]
    public void MD_DOC_10_HeadersThatDifferOnlyInTheirChartAreBothWritten()
    {
        byte[] docx = HeaderPackage(
            Header(P(ChartXml.Run("rIdX"))),
            Header(P(ChartXml.Run("rIdX"))),
            extraParts:
            [
                ("word/charts/chartA.xml", ChartXml.Grid(1, 1, "alpha")),
                ("word/charts/chartB.xml", ChartXml.Grid(1, 1, "bravo")),
            ],
            firstHeaderRels: DiagramXml.Rels("rIdX", ChartXml.ChartType, "charts/chartA.xml"),
            secondHeaderRels: DiagramXml.Rels("rIdX", ChartXml.ChartType, "charts/chartB.xml"));

        string markdown = StoryXml.Convert(docx, HeadersAndFooters);

        Assert.Equal(2, markdown.Split("<!-- header -->").Length - 1);
        Assert.Contains("alpha", markdown, StringComparison.Ordinal);
        Assert.Contains("bravo", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_DOC_10_HeadersThatDifferOnlyInTheirDiagramAreBothWritten()
    {
        byte[] docx = HeaderPackage(
            Header(P(DiagramXml.Run("rIdX"))),
            Header(P(DiagramXml.Run("rIdX"))),
            extraParts:
            [
                ("word/diagrams/dataA.xml", DiagramXml.Data(DiagramXml.Pt("alpha"))),
                ("word/diagrams/dataB.xml", DiagramXml.Data(DiagramXml.Pt("bravo"))),
            ],
            firstHeaderRels: DiagramXml.Rels("rIdX", DiagramXml.DiagramDataType, "diagrams/dataA.xml"),
            secondHeaderRels: DiagramXml.Rels("rIdX", DiagramXml.DiagramDataType, "diagrams/dataB.xml"));

        string markdown = StoryXml.Convert(docx, HeadersAndFooters);

        Assert.Equal(2, markdown.Split("<!-- header -->").Length - 1);
        Assert.Contains("alpha", markdown, StringComparison.Ordinal);
        Assert.Contains("bravo", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_DOC_10_HeadersThatShowTheSameChartPartAreWrittenOnce()
    {
        byte[] docx = HeaderPackage(
            Header(P(ChartXml.Run("rIdX"))),
            Header(P(ChartXml.Run("rIdX"))),
            extraParts: [("word/charts/chartA.xml", ChartXml.Grid(1, 1, "alpha"))],
            firstHeaderRels: DiagramXml.Rels("rIdX", ChartXml.ChartType, "charts/chartA.xml"),
            secondHeaderRels: DiagramXml.Rels("rIdX", ChartXml.ChartType, "charts/chartA.xml"));

        Assert.Equal(1, StoryXml.Convert(docx, HeadersAndFooters).Split("<!-- header -->").Length - 1);
    }

    // A package whose body is "Body" and whose header parts have the given XML and relationships. The notes parts and the other parts are added as given.
    private static byte[] HeaderPackage(
        string firstHeader,
        string? secondHeader,
        (string Kind, string Name, string Xml)? notes = null,
        (string Name, string Content)[]? extraParts = null,
        string? firstHeaderRels = null,
        string? secondHeaderRels = null)
    {
        DocxBuilder builder = DocxBuilder.Standard(Md.DocumentXml(PT("Body")));
        var rels = new System.Text.StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        rels.Append(System.Globalization.CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdH1\" Type=\"{Md.RelationshipNamespace}/header\" Target=\"header1.xml\"/>");
        builder.Add("word/header1.xml", firstHeader);
        if (firstHeaderRels is not null)
        {
            builder.Add("word/_rels/header1.xml.rels", firstHeaderRels);
        }

        if (secondHeader is not null)
        {
            rels.Append(System.Globalization.CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdH2\" Type=\"{Md.RelationshipNamespace}/header\" Target=\"header2.xml\"/>");
            builder.Add("word/header2.xml", secondHeader);
            if (secondHeaderRels is not null)
            {
                builder.Add("word/_rels/header2.xml.rels", secondHeaderRels);
            }
        }

        if (notes is { } note)
        {
            rels.Append(System.Globalization.CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdN\" Type=\"{Md.RelationshipNamespace}/{note.Kind}\" Target=\"{note.Name}\"/>");
            builder.Add("word/" + note.Name, note.Xml);
        }

        foreach ((string name, string content) in extraParts ?? [])
        {
            builder.Add(name, content);
        }

        builder.Add("word/_rels/document.xml.rels", rels.Append("</Relationships>").ToString());
        return builder.ToBytes();
    }

    [Fact]
    public void MD_DOC_10_ListInAHeaderOrFooterLeavesTheListCountersAsItFoundThem()
    {
        string item = NumberingXml.NumPr(2, 0);
        byte[] docx = StoryXml.Docx(
            PWith(item, R("Body one")) + PWith(item, R("Body two")),
            NotesXml.SeparatedFootnotes(NotesXml.Note("1", PWith(item, R("Note item")))),
            NumberingXml.BulletAndDecimal(),
            null,
            H("header1.xml", Header(PWith(item, R("Header item")))),
            F("footer1.xml", Footer(PWith(item, R("Footer item")))));

        Assert.Equal(
            "<!-- header -->\n\n1. Header item\n\n<!-- /header -->\n\n1. Body one\n2. Body two\n\n<!-- footer -->\n\n3. Footer item\n\n<!-- /footer -->\n\n[^1]: 3. Note item\n",
            StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_CodeBlockAndListAtTheEndOfAHeaderCloseBeforeTheClosingLine()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Code", name: "Source Code"));
        byte[] docx = StoryXml.Docx(PT("Body"), null, null, styles, H("header1.xml", Header(PWith("<w:pStyle w:val=\"Code\"/>", R("x = 1")))));

        Assert.Equal("<!-- header -->\n\n```\nx = 1\n```\n\n<!-- /header -->\n\nBody\n", StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_WrapperLinesDoNotCountAsBlocks()
    {
        Assert.Equal(3, StoryXml.Counted(Simple(), HeadersAndFooters).BlockCount);
    }

    [Fact]
    public void MD_DOC_10_TruncationInsideTheHeaderLeavesItsClosingLineOut()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            H("header1.xml", Header(PT("First header paragraph"), PT("Second header paragraph that does not fit"))));
        long limit = "<!-- header -->\n\nFirst header paragraph\n\n".Length + TruncationTests.Notice(100).Length;

        string output = StoryXml.Convert(docx, HeadersAndFooters, maxOutputBytes: limit);

        Assert.Equal("<!-- header -->\n\nFirst header paragraph\n\n" + TruncationTests.Notice(limit), output);
    }

    [Fact]
    public void MD_DOC_10_EveryOutputCapEndsAtAUnitWithTheNotice()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body text"),
            H("header1.xml", Header(PT("Head one"), PT("Head two"))),
            F("footer1.xml", Footer(PT("Foot one"))));
        string full = StoryXml.Convert(docx, HeadersAndFooters);

        for (long limit = 0; limit <= full.Length + 1; limit++)
        {
            string output = StoryXml.Convert(docx, HeadersAndFooters, maxOutputBytes: limit);
            Assert.True(output.Length <= limit, $"limit {limit}: {output.Length} bytes");
            if (output.Length > 0 && !string.Equals(output, full, StringComparison.Ordinal))
            {
                Assert.EndsWith(TruncationTests.Notice(limit), output, StringComparison.Ordinal);
                Assert.StartsWith(output[..^TruncationTests.Notice(limit).Length], full, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void MD_ORD_03_InputChunkSizeChangesNeitherTheMarkdownNorTheBlockCountWithHeaders()
    {
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            H("header1.xml", Header(PT("Company name"), P(R("Page "), Field(" PAGE ", R("1"))))),
            H("header2.xml", Header(P(R("Company "), R("name")), P(R("Page "), Field(" PAGE ", R("1"))))),
            F("footer1.xml", Footer(Tbl.Table(Tbl.Row("a", "b")))));
        var reference = StoryXml.Counted(docx, HeadersAndFooters, new DocxLimits());

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(reference, StoryXml.Counted(docx, HeadersAndFooters, new DocxLimits { LexerReadSize = readSize }));
        }
    }

    [Fact]
    public void MD_LIM_09_PartsAfterTheBudgetAreLeftOut()
    {
        string big = string.Concat(Enumerable.Repeat(PT("Long header text"), 40));
        byte[] docx = StoryXml.Docx(
            PT("Body"),
            H("header1.xml", Header(PT("Small"))),
            H("header2.xml", Header(big)),
            F("footer1.xml", Footer(PT("Foot"))));
        var limits = new DocxLimits { MaxStoryPartBytes = 6000 };

        Assert.Equal("<!-- header -->\n\nSmall\n\n<!-- /header -->\n\nBody\n", StoryXml.Convert(docx, HeadersAndFooters, limits));
    }

    [Fact]
    public void MD_LIM_09_PartOverTheAuxiliaryLimitFailsTheConversion()
    {
        byte[] docx = StoryXml.Docx(PT("Body"), H("header1.xml", Header(string.Concat(Enumerable.Repeat(PT("Header text"), 50)))));
        var options = new DocxMarkdownOptions { IncludeHeadersAndFooters = true, Limits = new DocxLimits { MaxAuxiliaryPartBytes = 1000 } };

        (string _, DocSightException? error) = TryConvert(docx, options);

        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);
    }
}

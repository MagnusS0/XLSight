using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.DiagramXml;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.NotesXml;
using static DocSight.Tests.TestSupport.NumberingXml;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

// SmartArt diagrams (MD-SPC-09) and the budget for drawing parts (MD-LIM-08): the data part is read when the drawing ends, and every point with text is a bullet.
public sealed class SmartArtTests
{
    private static readonly string s_numbering = BulletAndDecimal();

    private static string Out(string body, string? data = null, DocxLimits? limits = null) =>
        Convert(Doc(body, data ?? Data(Pt("One"), Pt("Two"))), Options(limits));

    // ---- The points ----

    public static TheoryData<string, string?, string> DiagramCases => new()
    {
        // The points with text are bullets between the text around the drawing.
        { P(R("before"), Run(), R("after")), null, "before\n\n- One\n- Two\n\nafter\n" },
        // A drawing that holds only the diagram writes the list and no alt text.
        { Para(), null, "- One\n- Two\n" },
        // A point without text and a point of white space are skipped.
        { Para(), Data(PtWithoutText, Pt("   "), Pt("Kept"), PtOf("<a:p/>")), "- Kept\n" },
        // Points without any text write no list.
        { PT("a") + Para() + PT("b"), Data(PtWithoutText, Pt(" ")), "a\n\nb\n" },
        // The paragraphs of one point are joined without a separator.
        { Para(), Data(PtOf("<a:p><a:r><a:t>One</a:t></a:r></a:p><a:p><a:r><a:t>Two</a:t></a:r></a:p>")), "- OneTwo\n" },
        // The text of a point is cleaned as text.
        { Para(), Data(Pt("a&b c")), "- a&b c\n" },
        // The point text is cut at one KiB.
        { Para(), Data(Pt(new string('a', 1500))), "- " + new string('a', 1024) + "\n" },
        // A list in a cell is one line with a bullet for each point.
        { Table(Tr(Tc(P(R("before"), Run(), R("after"))), Cell("other"))), null, "|  |  |\n| --- | --- |\n| before<br>• One<br>• Two<br>after | other |\n" },
    };

    [Theory]
    [MemberData(nameof(DiagramCases))]
    public void MD_SPC_09_PointsWithTextAreBulletsAtThePositionOfTheDrawing(string body, string? data, string expected)
    {
        Assert.Equal(expected, Out(body, data));
    }

    [Fact]
    public void MD_SPC_09_ListHoldsAtMost1024Items()
    {
        string markdown = Out(Para(), Numbered(1025));

        string[] lines = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1024, lines.Length);
        Assert.Equal("- P1024", lines[^1]);
    }

    // ---- Position ----

    [Fact]
    public void MD_SPC_09_ListIsNotNestedInTheItemOfItsParagraph()
    {
        string body = PWith(NumPr(2, 0), R("a"), Run());

        Assert.Equal("1. a\n\n- One\n- Two\n", Convert(WithNumbering(body)));
    }

    private static byte[] WithNumbering(string body)
    {
        DocxBuilder builder = DocxBuilder.Standard(DocumentXml(body))
            .Add("word/_rels/document.xml.rels", Rels())
            .Add(DataPath, Data(Pt("One"), Pt("Two")))
            .Add("word/numbering.xml", s_numbering);
        return builder.ToBytes();
    }

    [Fact]
    public void MD_SPC_09_ListInANoteIsIndentedWithItsDefinition()
    {
        Assert.Equal("a[^1]\n\n[^1]: - One\n    - Two\n", Convert(NotePackage(relationshipInNotesPart: true, Data(Pt("One"), Pt("Two")))));
    }

    [Fact]
    public void MD_SPC_09_ReferenceOfANotesPartIsResolvedAgainstTheRelationshipsOfThatPart()
    {
        // The relationship exists in the main part only, so the note has no content and is not written.
        Assert.Equal("a\n", Convert(NotePackage(relationshipInNotesPart: false, Data(Pt("One")))));
    }

    private static byte[] NotePackage(bool relationshipInNotesPart, string data)
    {
        string main = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + $"<Relationship Id=\"rIdF\" Type=\"{RelationshipNamespace}/footnotes\" Target=\"footnotes.xml\"/>"
            + (relationshipInNotesPart ? "" : $"<Relationship Id=\"rIdD\" Type=\"{DiagramDataType}\" Target=\"diagrams/data1.xml\"/>")
            + "</Relationships>";
        DocxBuilder builder = DocxBuilder.Standard(DocumentXml(P(R("a"), FootnoteRef(1))))
            .Add("word/_rels/document.xml.rels", main)
            .Add("word/footnotes.xml", Footnotes(Note("1", Para())))
            .Add(DataPath, data);
        return (relationshipInNotesPart ? builder.Add("word/_rels/footnotes.xml.rels", Rels()) : builder).ToBytes();
    }

    [Fact]
    public void MD_NOTE_02_NoteWhoseDiagramRelationshipNamesNoPartIsBlank()
    {
        string main = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + $"<Relationship Id=\"rIdF\" Type=\"{RelationshipNamespace}/footnotes\" Target=\"footnotes.xml\"/></Relationships>";
        byte[] docx = DocxBuilder.Standard(DocumentXml(P(R("a"), FootnoteRef(1))))
            .Add("word/_rels/document.xml.rels", main)
            .Add("word/footnotes.xml", Footnotes(Note("1", Para())))
            .Add("word/_rels/footnotes.xml.rels", Rels())
            .ToBytes();

        Assert.Equal("a\n", Convert(docx));
    }

    // ---- Shown or not (3.1 rule 3) ----

    [Fact]
    public void MD_SPC_09_DiagramInAHiddenRunOrADeletedRowWritesNothingAndOpensNoPart()
    {
        // A part above the auxiliary limit is a limit error when it is opened, so a drawing that must not open it shows that it does not.
        var limits = new DocxLimits { MaxAuxiliaryPartBytes = 2048 };
        string big = Numbered(400);

        Assert.Equal("text\n", Convert(Doc(P(R("text"), Run(runProperties: "<w:vanish/>")), big), Options(limits)));
        Assert.DoesNotContain("P1", Convert(Doc(PT("text") + Table(TrWith(DeletedRow, Tc(P(Run())))), big), Options(limits)), StringComparison.Ordinal);
        Assert.Throws<DocSightException>(() => Convert(Doc(P(R("text"), Run()), big), Options(limits)));
    }

    // ---- Where the part comes from (3.1 rule 2) ----

    public static TheoryData<string, string?> UnusableRelationshipCases => new()
    {
        // The relationship is missing.
        { P(R("text"), Run("rIdOther")), null },
        // The relationship is external.
        { P(R("text"), Run()), Rels(external: true, target: "https://example.com/data1.xml") },
        // The relationship is of another kind.
        { P(R("text"), Run()), Rels(type: Md.RelationshipNamespace + "/image") },
        // The target part is missing.
        { P(R("text"), Run()), Rels(target: "diagrams/missing.xml") },
    };

    [Theory]
    [MemberData(nameof(UnusableRelationshipCases))]
    public void MD_SPC_09_RelationshipThatIsMissingExternalOrOfAnotherKindWritesNothing(string body, string? relationships)
    {
        Assert.Equal("text\n", Convert(Doc(body, Data(Pt("One")), relationships), Options()));
    }

    [Fact]
    public void MD_SPC_09_RelationshipToTheMainPartWritesNothingAndDoesNotFail()
    {
        string markdown = Convert(Doc(P(R("text"), Run()), relationships: Rels(target: "document.xml")), Options());

        Assert.Equal("text\n", markdown);
    }

    // ---- A damaged part (3.1 rule 7) ----

    [Fact]
    public void MD_SPC_09_PartDamagedAfterSomePointsKeepsThePointsBeforeTheDamage()
    {
        const int Points = 400;
        string prefix = Data([.. Enumerable.Range(1, Points).Select(static i => Pt(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Point {i}")))]);
        prefix = prefix[..prefix.IndexOf("</dgm:ptLst>", StringComparison.Ordinal)];
        byte[] docx = RawZip.Write(
        [
            ("_rels/.rels", Encoding.UTF8.GetBytes(DocxBuilder.PackageRelationshipsXml()), false, 0),
            ("word/document.xml", Encoding.UTF8.GetBytes(DocumentXml(Para())), false, 0),
            ("word/_rels/document.xml.rels", Encoding.UTF8.GetBytes(Rels()), false, 0),
            (DataPath, RawZip.DeflateThenDamage(Encoding.UTF8.GetBytes(prefix)), true, prefix.Length * 2),
        ]);

        // The inflater fails when it reaches the damaged block, so the points of its last read are lost with it.
        string markdown = Convert(docx, Options(new DocxLimits { LexerReadSize = 1024 }));

        string[] items = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.InRange(items.Length, Points - 40, Points - 1);
        Assert.Equal("- Point 1", items[0]);
    }

    [Fact]
    public void MD_SPC_09_PartDamagedInsideAnItemEndsTheListWithoutAPartialLineOrAStrayBlock()
    {
        string complete = Data([.. Enumerable.Range(1, 400).Select(static i => Pt(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Point {i}")))]);
        string prefix = complete[..complete.IndexOf("</dgm:ptLst>", StringComparison.Ordinal)]
            + "<dgm:pt modelId=\"{9}\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:p><a:r><a:t>Unfinished";
        byte[] docx = RawZip.Write(
        [
            ("_rels/.rels", Encoding.UTF8.GetBytes(DocxBuilder.PackageRelationshipsXml()), false, 0),
            ("word/document.xml", Encoding.UTF8.GetBytes(DocumentXml(PT("a") + Para() + PT("b"))), false, 0),
            ("word/_rels/document.xml.rels", Encoding.UTF8.GetBytes(Rels()), false, 0),
            (DataPath, RawZip.DeflateThenDamage(Encoding.UTF8.GetBytes(prefix)), true, prefix.Length * 2),
        ]);

        string markdown = Convert(docx, Options(new DocxLimits { LexerReadSize = 1024 }));

        string[] lines = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("a", lines[0]);
        Assert.Equal("- Point 1", lines[1]);
        Assert.Equal("b", lines[^1]);
        Assert.All(lines[1..^1], static line => Assert.Matches(@"^- Point \d+$", line));
        Assert.DoesNotContain("Unfinished", markdown, StringComparison.Ordinal);
    }

    // ---- The budget (MD-LIM-08) ----

    [Fact]
    public void MD_LIM_08_ManyDrawingsOfOnePartStopWhenTheBudgetIsSpent()
    {
        string data = PaddedData(pad: 1_000_000, points: 1);
        long partBytes = Encoding.UTF8.GetByteCount(data);
        string body = string.Concat(Enumerable.Repeat(Para(), 2000));

        string markdown = Convert(Doc(body, data), Options());

        int written = markdown.Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(static l => l.EndsWith("P1", StringComparison.Ordinal));
        Assert.Equal(new DocxLimits().MaxDrawingPartBytes / partBytes, written);
    }

    [Fact]
    public void MD_LIM_08_BudgetThatEndsInsideAPartKeepsTheWrittenPointsAndCountsTheDrawing()
    {
        var limits = new DocxLimits { MaxDrawingPartBytes = 100 * 1024 };
        // Each point is followed by about 1 KiB that the lexer must read, so the budget ends about the hundredth point.
        string data = PaddedData(pad: 0, points: 300, padPerPoint: 1024);

        var output = new System.Buffers.ArrayBufferWriter<byte>();
        using var input = new MemoryStream(Doc(Para(), data));
        using DocSight.Internal.Conversion.DocxConversion conversion = DocSight.Internal.Conversion.DocxConversion.Open(DocxPackage.Open(input, limits), new DocxMarkdownOptions());
        while (conversion.Pump(output) == DocSight.Internal.Conversion.ConversionStatus.MoreOutput)
        {
        }

        int written = Encoding.UTF8.GetString(output.WrittenSpan).Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(static l => l.StartsWith("- P", StringComparison.Ordinal));
        Assert.InRange(written, 50, 110);
        Assert.Equal(1, conversion.DroppedDrawings);
    }

    [Fact]
    public void MD_LIM_08_DrawingAfterTheBudgetIsSpentWritesNothingAndTheConversionGoesOn()
    {
        var limits = new DocxLimits { MaxDrawingPartBytes = 100 * 1024 };
        string data = PaddedData(pad: 60 * 1024, points: 1);

        string markdown = Convert(Doc(PT("a") + Para() + Para() + PT("b"), data), Options(limits));

        Assert.Equal("a\n\n- P1\n\nb\n", markdown);
    }

    [Fact]
    public void MD_LIM_08_DrawingsWhoseTargetIsMissingUseUpTheBudgetAtTheMinimumCharge()
    {
        var limits = new DocxLimits { MaxDrawingPartBytes = 100 * 1024 };
        string body = PT("a") + string.Concat(Enumerable.Repeat(Para(), 40)) + PT("b");

        var output = new System.Buffers.ArrayBufferWriter<byte>();
        using var input = new MemoryStream(Doc(body, data: null));
        using DocSight.Internal.Conversion.DocxConversion conversion = DocSight.Internal.Conversion.DocxConversion.Open(DocxPackage.Open(input, limits), new DocxMarkdownOptions());
        while (conversion.Pump(output) == DocSight.Internal.Conversion.ConversionStatus.MoreOutput)
        {
        }

        Assert.Equal("a\n\nb\n", Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.Equal(40 - 100 / 4, conversion.DroppedDrawings);
    }

    [Fact]
    public void MD_LIM_08_PartThatPassesTheBudgetAndTheAuxiliaryLimitInOneReadEndsAtTheBudget()
    {
        var limits = new DocxLimits { MaxDrawingPartBytes = 4 * 1024, MaxAuxiliaryPartBytes = 8 * 1024 };

        string markdown = Convert(Doc(PT("a") + Para() + PT("b"), PaddedData(pad: 64 * 1024, points: 1)), Options(limits));

        Assert.Equal("a\n\nb\n", markdown);
    }

    [Fact]
    public void MD_LIM_08_PartThatPassesTheAuxiliaryLimitBeforeTheBudgetIsALimitError()
    {
        var limits = new DocxLimits { MaxDrawingPartBytes = 1024 * 1024, MaxAuxiliaryPartBytes = 8 * 1024 };

        DocSightException error = Assert.Throws<DocSightException>(() => Convert(Doc(Para(), PaddedData(pad: 64 * 1024, points: 1)), Options(limits)));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    [Fact]
    public void MD_LIM_08_PartAboveTheAuxiliaryLimitIsALimitError()
    {
        var limits = new DocxLimits { MaxAuxiliaryPartBytes = 8 * 1024 };

        DocSightException error = Assert.Throws<DocSightException>(() => Convert(Doc(Para(), PaddedData(pad: 64 * 1024, points: 1)), Options(limits)));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
    }

    // A data part with a comment of the given length before the points, and one after each point. The lexer reads all of it.
    private static string PaddedData(int pad, int points, int padPerPoint = 0)
    {
        var data = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\"?><dgm:dataModel xmlns:dgm=\"{DiagramNamespace}\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><!--");
        data.Append('x', pad).Append("--><dgm:ptLst>");
        for (int i = 1; i <= points; i++)
        {
            data.Append(Pt(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"P{i}")));
            if (padPerPoint > 0)
            {
                data.Append("<!--").Append('y', padPerPoint).Append("-->");
            }
        }

        return data.Append("</dgm:ptLst></dgm:dataModel>").ToString();
    }
}

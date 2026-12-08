using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.Tbl;

namespace DocSight.Tests.Markdown;

public sealed class InvarianceTests
{
    private static readonly string s_styles = StyleXml.StylesPart(
        StyleXml.Style("Heading1", name: "heading 1", runProperties: "<w:b/>")
        + StyleXml.Style("Heading2", name: "heading 2", paragraphProperties: NumberingXml.NumPr(2))
        + StyleXml.Style("Hid", type: "character", name: "Hid", runProperties: "<w:vanish/>")
        + StyleXml.Style("Quote", name: "Quote")
        + StyleXml.Style("Code", name: "Source Code"));

    private static readonly string s_relationships = HyperlinkRelationships(("rId1", "https://example.com/a b(c)"), ("rId2", "docs/read me.docx"));

    private const string DeletedMark = "<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>";

    // numId 1: bullets. numId 2: decimal, roman, composite and legal levels. numId 3: lower letters, shares the definition of numId 2 with a start override.
    private static readonly string s_numbering = NumberingXml.Part(
        NumberingXml.Abstract(0, NumberingXml.Levels("bullet"))
        + NumberingXml.Abstract(1, NumberingXml.Level(0) + NumberingXml.Level(1, "lowerRoman", "%2)") + NumberingXml.Level(2, text: "%1.%2.%3") + NumberingXml.Level(3, "upperLetter", "(%4)", start: 26, pStyle: "Heading2"))
        + NumberingXml.Num(1, 0)
        + NumberingXml.Num(2, 1)
        + NumberingXml.Num(3, 1, NumberingXml.Override(0, 4)));

    private static string Equation(string inner) => "<m:oMath>" + inner + "</m:oMath>";

    private static string Item(int numId, int level, string text) => PWith(NumberingXml.NumPr(numId, level), R(text));

    // Items of every marker kind, nesting, hard breaks, empty items, adjacent lists and the blocks that end a list.
    private static readonly string[] s_listFixtures =
    [
        Item(1, 0, "bullet") + Item(1, 1, "nested") + Item(1, 0, "back") + PT("end"),
        Item(2, 0, "one") + Item(2, 1, "roman") + Item(2, 2, "composite") + Item(2, 3, "letter") + Item(2, 0, "two") + PT("gap") + Item(2, 0, "three"),
        Item(2, 0, "a") + Item(3, 0, "b") + Item(1, 0, "c") + Item(1, 0, "d") + Item(2, 0, "e"),
        PWith(NumberingXml.NumPr(2, 0), R("hard"), "<w:r><w:br/></w:r>", R("break")) + PWith(NumberingXml.NumPr(2, 1), R("child"), "<w:r><w:br/></w:r>", R("more", "<w:b/>")) + PWith(NumberingXml.NumPr(1, 0)) + Item(1, 0, " "),
        Item(1, 2, "deep first") + Item(1, 0, "shallow") + Item(1, 1, "child") + Item(1, 99, "clamped"),
        Item(2, 0, "before table") + Table(Row("a", "b"), Tr(Tc(Item(1, 0, "in cell") + Item(2, 0, "numbered") + Item(2, 1, "composite")), Cell("x"))) + Item(2, 0, "after table"),
        Table(Tr(Tc(Item(2, 0, "layout item") + Item(2, 1, "nested") + PT("para")))) + Item(2, 0, "tail"),
        PWith("<w:pStyle w:val=\"Heading2\"/>", R("Numbered heading ")) + Item(2, 0, "item") + PWith("<w:pStyle w:val=\"Heading2\"/>", R("Next")),
        PWith(DeletedMark + NumberingXml.NumPr(2, 0), R("merged ")) + Item(2, 0, "survivor") + PWith(DeletedMark + NumberingXml.NumPr(2, 0), R("last held")),
        Item(2, 0, string.Join(' ', Enumerable.Repeat("long item text", 150))) + Item(2, 0, "short"),
    ];

    // Text boxes in every position that changes where the anchor paragraph splits: after text, in a heading, in a list item, in a link,
    // in a cell, nested, empty, hidden, from a fallback branch and past the size that lets the anchor text wait.
    private static readonly string[] s_boxFixtures =
    [
        P(R("before "), R("bold", "<w:b/>"), StoryHarness.Box(PT("inside") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("boxed head"))), R(" after")),
        PWith("<w:pStyle w:val=\"Heading1\"/>", StoryHarness.Box(PT("first")), R("Title "), R("tail", "<w:i/>")),
        Item(2, 0, "one") + PWith(NumberingXml.NumPr(2, 0), R("item "), StoryHarness.Box(Item(2, 0, "boxed") + PT("plain")), R("rest")) + Item(2, 0, "three"),
        PWith(NumberingXml.NumPr(2, 0), R(" "), StoryHarness.Box(PT("only box"))) + Item(2, 0, "next"),
        P(Link("rId1", R("the "), StoryHarness.Box("<w:p/>"), R("link"))) + P(Link("rId1", R("split "), StoryHarness.Box(PT("inside")), R("link"))),
        Table(Tr(Tc(P(R("lead"), StoryHarness.Box(PT("one") + Table(Row("a", "b"), Row("c", "d"))), R("tail"))), Cell("other"))),
        Table(Tr(Tc(P(R("lead"), StoryHarness.Box(PT("one") + PT("two")), R("tail"))))) + PT("after layout"),
        P(R("outer"), StoryHarness.Box(P(R("mid"), StoryHarness.Box(PT("inner")), R("tail"))), R("end")),
        P(R("a "), StoryHarness.Box("<w:p/>"), R("b "), StoryHarness.Box(PT("   ")), R("c")),
        P(R("keep "), StoryHarness.HiddenBox(PT("secret")), R("more")),
        P("<w:r><mc:AlternateContent><mc:Choice Requires=\"wps\">" + StoryHarness.Drawing(PT("copy")) + "</mc:Choice><mc:Fallback><w:pict><v:shape><v:textbox><w:txbxContent>" + PT("copy") + "</w:txbxContent></v:textbox></v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r>", R("tail")),
        P(R(string.Join(' ', Enumerable.Repeat("long anchor text", 400))), StoryHarness.Box("<w:p/>"), R("tail")),
        P(R(string.Join(' ', Enumerable.Repeat("long anchor text", 400))), StoryHarness.Box(PT("inside")), R("tail")),
        P(R("one"), StoryHarness.Box(PT("x")), R("two"), StoryHarness.Box(PT("y")), R("three")) + Item(2, 0, "after"),
        QuoteTests.Q("first") + PWith(QuoteTests.UseQuote, R("before "), StoryHarness.Box(PT("boxed") + QuoteTests.Q("quoted in box") + QuoteTests.Q("more")), R("after")) + QuoteTests.Q("last"),
        QuoteTests.Q("a") + PWith(QuoteTests.UseQuote, R("b "), StoryHarness.Box("<w:p/>")) + QuoteTests.Q("c"),
    ];

    public static TheoryData<string> Fixtures()
    {
        TheoryData<string> data = BaseFixtures();
        foreach (string fixture in s_listFixtures)
        {
            data.Add(fixture);
        }

        foreach (string fixture in s_boxFixtures)
        {
            data.Add(fixture);
        }

        return data;
    }

    private static TheoryData<string> BaseFixtures() => new()
    {
        RefTo("a") + RefTo("b") + P(R("one fo"), "<w:bookmarkStart w:id=\"1\" w:name=\"a\"/>", R("o two "), "<w:bookmarkStart w:id=\"2\" w:name=\"b\"/>", R("x")) + P("<w:bookmarkStart w:id=\"3\" w:name=\"c\"/>", R("pass ")) + P(BookmarkLink("c", R("back"))),
        P(R("see "), Link("rId1", R("a link ", "<w:b/>"), R("with [brackets] and café ☃ \U0001F600")), R(" and "), BookmarkLink("tgt", R("internal")), R(" end")),
        P("<w:bookmarkStart w:id=\"1\" w:name=\"a&amp;b\"/>", R("x"), "<w:bookmarkStart w:id=\"2\" w:name=\"c\"/>", R(" y", "<w:b/>")) + "<w:bookmarkStart w:id=\"3\" w:name=\"loose\"/>" + PT("next"),
        P(R("page "), Field("HYPERLINK \"https://e.com/field\"", R("field link ", "<w:i/>")), R(" tail"), Field("PAGE", R("4"))),
        "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + "</w:p>" + P(Link("rId1", R("Entry"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("3")))) + "<w:p>" + FldEnd + "</w:p>" + PT("after toc"),
        "<w:p>" + FldBegin + FldInstr("BROKEN") + "</w:p>" + PT("after abandoned"),
        P(R("a "), Sdt("<w:showingPlcHdr/>", R("placeholder")), R("b")) + P(Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒")), R(" agreed")),
        PWith(DeletedMark, R("merged ")) + PWith(DeletedMark, R("chain ")) + PT("end") + P(R("kept "), "<w:ins w:id=\"1\" w:author=\"a\">" + R("inserted ") + "</w:ins>", "<w:del w:id=\"2\" w:author=\"a\"><w:r><w:delText>deleted</w:delText></w:r></w:del>"),
        PT("plain") + PT("second"),
        QuoteTests.MixedBody(),
        PT("a") + CodeTests.C("x") + CodeTests.C(R("b"), "<w:r><w:tab/></w:r>", R("c")) + PWith(CodeTests.UseCode) + CodeTests.C("```") + CodeTests.C("y") + PT("z"),
        string.Concat(Enumerable.Range(0, 40).Select(static i => CodeTests.C("line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)))) + CodeTests.C("```") + CodeTests.C("~~~~") + CodeTests.C("`") + PT("end"),
        CodeTests.C(R("one"), "<w:r><w:br/></w:r>", R("two"), "<w:r><w:br/></w:r>", "<w:r><w:br/></w:r>") + QuoteTests.Q("q") + CodeTests.C("   ```"),
        Table(Tr(Tc(CodeTests.C("cell a") + CodeTests.C("cell b") + PT("plain") + CodeTests.C("c")), Cell("x")), Row("p", "q")) + Table(Tr(Tc(CodeTests.C("layout a") + CodeTests.C("layout b")))) + CodeTests.C("after"),
        P(R("lead "), StoryHarness.Box(CodeTests.C("boxed") + CodeTests.C("more")), R("tail")) + PWith(CodeTests.UseCode, R("before "), StoryHarness.Box(PT("boxed")), R("after")),
        PWith(DeletedMark, R("held "), "<w:r><w:tab/></w:r>") + PWith(CodeTests.UseCode, R("code"), "<w:r><w:tab/></w:r>", R("end")),
        QuoteTests.Q("a") + PWith(QuoteTests.UseQuote + DeletedMark, R("held ")) + QuoteTests.Q("kept") + PWith(DeletedMark, R("plain held ")) + PT("end"),
        Table(Tr(Tc(QuoteTests.Q("layout a") + QuoteTests.Q("layout b")))) + QuoteTests.Q(new string('q', 100) + " " + new string('r', 100)),
        PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head"), R(" ing", "<w:i/>")) + PT("after"),
        P(R("a &amp; b &lt;c&gt; &#x1F600; café ☃ \U0001F600"), "<w:r><w:t>line\r\nend&#13;&#10;more</w:t></w:r>"),
        P("<w:r><w:t><![CDATA[cdata <text> & stuff]]></w:t></w:r>", R("tail")),
        P(R("bold ", "<w:b/>"), R("and"), R(" italic", "<w:i/>"), "<w:r><w:br/></w:r>", R("# not heading")),
        P(R("hidden", "<w:vanish/>"), R("shown"), "<w:r><w:rPr><w:rStyle w:val=\"Hid\"/></w:rPr><w:t>gone</w:t></w:r>"),
        P(R("well"), "<w:r><w:noBreakHyphen/></w:r>", R("known"), "<w:r><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/></w:r>", "<w:r><w:tab/></w:r>"),
        PT("1. numbered * star _ under ` tick [x] $5 \\ back") + PT("- dash"),
        P(R("n=5"), Equation("<m:r><m:t>x</m:t></m:r>"), R("6 end"), Equation("<m:r><m:t>y</m:t></m:r>"), R(" 7")),
        P(R("US$"), Equation("<m:sSub><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sub><m:r><m:t>\U0001D41A\U0001D41B</m:t></m:r></m:sub></m:sSub>"), R("$5 "), R("bold", "<w:b/>"), Equation("<m:r><m:t>a|b</m:t></m:r>"), R(" &amp; $$")),
        P(Link("rId1", R("see "), Equation("<m:r><m:t>y</m:t></m:r>"), R(" end"))) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head "), Equation("<m:r><m:t>z</m:t></m:r>")) + Table(Tr(Tc(PT("$5") + P(Equation("<m:r><m:t>a_b</m:t></m:r>"))), Cell("q"))),
        P(string.Concat(Enumerable.Range(0, 300).Select(static i => R("w" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ") + Equation("<m:r><m:t>q</m:t></m:r>")))),
        P(R("a *"), "<w:bookmarkStart w:id=\"1\" w:name=\"x\"/>", R(" b c*"), "<w:r><w:br/></w:r>", R("-:"), "<w:r><w:br/></w:r>", R("| a | b")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("Invoice #")),
        Table(2, Tr(Tc(PT("x_") + PT("y_ z") + PT("*a") + P(R("[b"), "<w:r><w:br/></w:r>", R("c](u) `d")) + PT("$5 and e$")), Cell("q")), Row("p", "q")),
        P(R("**a** "), R("*b", "<w:b/>"), R(" ~~c~~ "), R("~d", "<w:strike/>"), R("*e")),
        "<w:tbl><w:tr><w:tc>" + PT("cell a") + "</w:tc><w:tc>" + PT("cell b") + "</w:tc></w:tr></w:tbl>" + PT("after table"),
        PT(string.Join(' ', Enumerable.Repeat("long paragraph text", 120))),
        PT("before") + Table(Row("Item", "Qty"), Row("a|b `x` [l]", "4"), Tr(Cell("wide", Span(2))), Tr(Cell("m", VMergeRestart), Cell("n")), Tr(Cell("hidden", VMergeContinue), Cell("o"))) + PT("after"),
        Table(2, TrWith(HeaderRow, Cell("h1"), Cell("h2")), Tr(Tc(P(R("a"), "<w:r><w:br/></w:r>", R("b", "<w:b/>")) + PWith("<w:pStyle w:val=\"Heading1\"/>", R("title"))), Tc(Table(Row("x", "y"), Row("", "z"))))),
        Table(Tr(Tc(PT("layout paragraph") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("layout heading")) + Table(Row("n", "m"))))) + PT("after layout"),
        Table(Row("a", "b"), TrWith(DeletedRow, Cell("gone"), Cell("x")), Tr(Sdt(string.Empty, Cell("c")), "<w:customXml w:element=\"c\">" + Cell("d") + "</w:customXml>")),
        Table(TrWith("<w:gridBefore w:val=\"1\"/><w:gridAfter w:val=\"1\"/>", Cell("mid")), Tr(Cell("start"), Cell("cont", HMergeContinue), Cell("end")), Row("", "")),
    };

    private static readonly string s_bigCell = Tc(string.Concat(Enumerable.Range(0, 12).Select(static i => PT("paragraph " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + new string('x', 60)))));

    // Tables that pass a small table buffer: row by row, a row cell block by cell block, and a layout container that is unwrapped.
    public static TheoryData<string> OverflowFixtures() => new()
    {
        Table(2, Row("h1", "h2"), Row("1", "a"), Row("2", "b"), Row("3", "c"), Row("4", "d"), Row("5", "e"), Row("", "")),
        Table(2, Tr(s_bigCell, Cell("side")), Row("tail", "end")),
        Table(1, Tr(s_bigCell)) + PT("after"),
        Table(1, Tr(s_bigCell), Row("second row")),
        Table(2, Tr(Tc(PT("intro") + Table(Tr(s_bigCell, Cell("n")))), Cell("x")), Row("y", "z")),
        Table(3, Tr(Cell("a"), s_bigCell, Cell("wide", Span(2))), Tr(Cell("m", VMergeRestart), Cell("c"), Cell("d")), Tr(Cell("n", VMergeContinue), Cell("e"), Cell("f"))),
    };

    private static (string Markdown, string Ordinals, string Sidecar) Run(string body, DocxLimits limits, long maxBytes = long.MaxValue)
    {
        var log = new BlockLog();
        using var sidecar = new MemoryStream();
        var output = new ArrayBufferWriter<byte>();
        using (var recorder = new DeviationRecorder(sidecar, writeStats: true))
        using (var input = new MemoryStream(Docx(body, s_styles, relationships: s_relationships, numbering: s_numbering)))
        {
            DocxMarkdown.Convert(input, output, Options(limits, maxBytes, log, recorder));
        }

        string ordinals = string.Join(';', log.Blocks.Select(static b => $"{b.Ordinal}:{b.Kind}:{b.Offset}"));
        return (Encoding.UTF8.GetString(output.WrittenSpan), ordinals, Encoding.UTF8.GetString(sidecar.ToArray()));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_ORD_03_InputChunkSizeChangesNeitherTheMarkdownNorTheOrdinalsNorTheSidecar(string body)
    {
        var reference = Run(body, new DocxLimits());

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(reference, Run(body, new DocxLimits { LexerReadSize = readSize }));
        }
    }

    [Theory]
    [MemberData(nameof(OverflowFixtures))]
    public void MD_ORD_03_InputChunkSizeChangesNothingWhenTablesPassTheTableBuffer(string body)
    {
        var small = new DocxLimits { TableBufferRows = 3, TableBufferBytes = 400 };
        var reference = Run(body, small);

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(reference, Run(body, small with { LexerReadSize = readSize }));
        }
    }

    [Theory]
    [MemberData(nameof(OverflowFixtures))]
    public void MD_DOC_06_OutputPumpSizeDoesNotChangeTheOutputWhenTablesPassTheTableBuffer(string body)
    {
        var small = new DocxLimits { TableBufferRows = 3, TableBufferBytes = 400 };
        string reference = Run(body, small).Markdown;

        foreach (int flushBytes in new[] { 1, 7, 64, 1000 })
        {
            Assert.Equal(reference, Pump(body, flushBytes, small).Markdown);
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_ORD_03_InputChunkSizeAndTinyParagraphBufferGiveTheSameWordsAndOrdinals(string body)
    {
        var small = new DocxLimits { ParagraphBufferBytes = 32 };
        var reference = Run(body, small);

        foreach (int readSize in new[] { 1, 16, 64, 257 })
        {
            Assert.Equal(reference, Run(body, small with { LexerReadSize = readSize }));
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_DOC_06_OutputPumpSizeDoesNotChangeTheOutput(string body)
    {
        string reference = Run(body, new DocxLimits()).Markdown;

        foreach (int flushBytes in new[] { 1, 7, 64, 1000 })
        {
            Assert.Equal(reference, Pump(body, flushBytes).Markdown);
        }
    }

    [Fact]
    public void MD_DOC_06_PumpReturnsOnlyAfterACompleteBlockHasBeenWritten()
    {
        string body = PT("one") + PT("two") + PT("three") + PT("four");

        (string markdown, List<string> chunks) = Pump(body, 1);

        Assert.Equal("one\n\ntwo\n\nthree\n\nfour\n", markdown);
        Assert.Equal(["one\n", "\ntwo\n", "\nthree\n", "\nfour\n"], chunks);
    }

    [Fact]
    public void MD_DOC_06_PumpWithALargeThresholdWritesTheWholeDocumentInOneCall()
    {
        (_, List<string> chunks) = Pump(PT("one") + PT("two"), 1 << 20);

        Assert.Equal(["one\n\ntwo\n"], chunks);
    }

    [Fact]
    public void MD_DOC_06_PumpAfterCompletionWritesNothing()
    {
        byte[] docx = Docx(PT("one"));
        using var stream = new MemoryStream(docx);
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream), new DocxMarkdownOptions());
        var writer = new ArrayBufferWriter<byte>();

        Assert.Equal(ConversionStatus.Completed, conversion.Pump(writer));
        int length = writer.WrittenCount;

        Assert.Equal(ConversionStatus.Completed, conversion.Pump(writer));
        Assert.Equal(length, writer.WrittenCount);
    }

    [Fact]
    public void MD_DOC_06_SinkThatHandsOutSmallSpansGetsTheSameOutput()
    {
        string body = PT(string.Join(' ', Enumerable.Repeat("word", 5000)));
        using var input = new MemoryStream(Docx(body));
        var sink = new ExactSpanWriter();

        DocxMarkdown.Convert(input, sink);

        Assert.Equal(Run(body, new DocxLimits()).Markdown, Encoding.UTF8.GetString(sink.ToArray()));
    }

    private static (string Markdown, List<string> Chunks) Pump(string body, int flushBytes, DocxLimits? limits = null)
    {
        using var stream = new MemoryStream(Docx(body, s_styles, relationships: s_relationships, numbering: s_numbering));
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream, (limits ?? new DocxLimits()) with { OutputFlushBytes = flushBytes }), new DocxMarkdownOptions());
        var writer = new ArrayBufferWriter<byte>();
        var chunks = new List<string>();
        ConversionStatus status;
        do
        {
            int before = writer.WrittenCount;
            status = conversion.Pump(writer);
            chunks.Add(Encoding.UTF8.GetString(writer.WrittenSpan[before..]));
        }
        while (status == ConversionStatus.MoreOutput);

        return (Encoding.UTF8.GetString(writer.WrittenSpan), [.. chunks.Where(static c => c.Length > 0)]);
    }

    private sealed class ExactSpanWriter : IBufferWriter<byte>
    {
        private readonly List<byte> _bytes = [];
        private byte[] _current = [];

        public void Advance(int count)
        {
            _bytes.AddRange(_current.AsSpan(0, count).ToArray());
        }

        public Memory<byte> GetMemory(int sizeHint = 0) => _current = new byte[Math.Max(sizeHint, 1)];

        public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;

        public byte[] ToArray() => [.. _bytes];
    }
}

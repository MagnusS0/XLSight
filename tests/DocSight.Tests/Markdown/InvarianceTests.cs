using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class InvarianceTests
{
    private static readonly string s_styles = StyleXml.StylesPart(
        StyleXml.Style("Heading1", name: "heading 1", runProperties: "<w:b/>")
        + StyleXml.Style("Hid", type: "character", name: "Hid", runProperties: "<w:vanish/>"));

    private static readonly string s_relationships = HyperlinkRelationships(("rId1", "https://example.com/a b(c)"), ("rId2", "docs/read me.docx"));

    private const string DeletedMark = "<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>";

    public static TheoryData<string> Fixtures() => new()
    {
        P(R("see "), Link("rId1", R("a link ", "<w:b/>"), R("with [brackets] and café ☃ \U0001F600")), R(" and "), BookmarkLink("tgt", R("internal")), R(" end")),
        P("<w:bookmarkStart w:id=\"1\" w:name=\"a&amp;b\"/>", R("x"), "<w:bookmarkStart w:id=\"2\" w:name=\"c\"/>", R(" y", "<w:b/>")) + "<w:bookmarkStart w:id=\"3\" w:name=\"loose\"/>" + PT("next"),
        P(R("page "), Field("HYPERLINK \"https://e.com/field\"", R("field link ", "<w:i/>")), R(" tail"), Field("PAGE", R("4"))),
        "<w:p>" + FldBegin + FldInstr("TOC \\o \"1-3\"") + FldSeparate + "</w:p>" + P(Link("rId1", R("Entry"), "<w:r><w:tab/></w:r>", Field("PAGEREF _Toc1 \\h", R("3")))) + "<w:p>" + FldEnd + "</w:p>" + PT("after toc"),
        "<w:p>" + FldBegin + FldInstr("BROKEN") + "</w:p>" + PT("after abandoned"),
        P(R("a "), Sdt("<w:showingPlcHdr/>", R("placeholder")), R("b")) + P(Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒")), R(" agreed")),
        PWith(DeletedMark, R("merged ")) + PWith(DeletedMark, R("chain ")) + PT("end") + P(R("kept "), "<w:ins w:id=\"1\" w:author=\"a\">" + R("inserted ") + "</w:ins>", "<w:del w:id=\"2\" w:author=\"a\"><w:r><w:delText>deleted</w:delText></w:r></w:del>"),
        PT("plain") + PT("second"),
        PWith("<w:pStyle w:val=\"Heading1\"/>", R("Head"), R(" ing", "<w:i/>")) + PT("after"),
        P(R("a &amp; b &lt;c&gt; &#x1F600; café ☃ \U0001F600"), "<w:r><w:t>line\r\nend&#13;&#10;more</w:t></w:r>"),
        P("<w:r><w:t><![CDATA[cdata <text> & stuff]]></w:t></w:r>", R("tail")),
        P(R("bold ", "<w:b/>"), R("and"), R(" italic", "<w:i/>"), "<w:r><w:br/></w:r>", R("# not heading")),
        P(R("hidden", "<w:vanish/>"), R("shown"), "<w:r><w:rPr><w:rStyle w:val=\"Hid\"/></w:rPr><w:t>gone</w:t></w:r>"),
        P(R("well"), "<w:r><w:noBreakHyphen/></w:r>", R("known"), "<w:r><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/></w:r>", "<w:r><w:tab/></w:r>"),
        PT("1. numbered * star _ under ` tick [x] $5 \\ back") + PT("- dash"),
        "<w:tbl><w:tr><w:tc>" + PT("cell a") + "</w:tc><w:tc>" + PT("cell b") + "</w:tc></w:tr></w:tbl>" + PT("after table"),
        PT(string.Join(' ', Enumerable.Repeat("long paragraph text", 120))),
    };

    private static (string Markdown, string Ordinals, string Sidecar) Run(string body, DocxLimits limits, long maxBytes = long.MaxValue)
    {
        var log = new BlockLog();
        using var sidecar = new MemoryStream();
        var output = new ArrayBufferWriter<byte>();
        using (var recorder = new DeviationRecorder(sidecar))
        using (var input = new MemoryStream(Docx(body, s_styles, relationships: s_relationships)))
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

    private static (string Markdown, List<string> Chunks) Pump(string body, int flushBytes)
    {
        using var stream = new MemoryStream(Docx(body, s_styles, relationships: s_relationships));
        using DocxConversion conversion = DocxConversion.Open(DocxPackage.Open(stream, new DocxLimits { OutputFlushBytes = flushBytes }), new DocxMarkdownOptions());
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

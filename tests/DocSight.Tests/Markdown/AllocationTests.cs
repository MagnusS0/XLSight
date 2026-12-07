using System.Buffers;
using System.Globalization;
using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class AllocationTests
{
    // One block of every shape that the converter handles: heading, escaped text, emphasis, breaks, hidden text and symbols.
    private static string Paragraphs(int count)
    {
        var body = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            if (i % 7 == 3)
            {
                // Links, anchors, fields, a check box, a placeholder, and a chain of paragraphs with deleted marks.
                body.Append(P(
                    "<w:bookmarkStart w:id=\"" + n + "\" w:name=\"bm" + n + "\"/>",
                    R("Link: "),
                    Link("rId1", R("label " + n + " [x]", "<w:b/>")),
                    BookmarkLink("bm" + n, R(" internal")),
                    Field("HYPERLINK \"https://example.com/" + n + "\"", R(" field")),
                    Field("PAGE", R(" 7")),
                    Sdt("<w14:checkbox><w14:checked w14:val=\"1\"/></w14:checkbox>", R("☒")),
                    Sdt("<w:showingPlcHdr/>", R("placeholder"))));
                body.Append(PWith("<w:rPr><w:del w:id=\"1\" w:author=\"a\"/></w:rPr>", R("merged ")) + PT("chain " + n));
                continue;
            }

            body.Append(i % 5 == 0
                ? PWith("<w:pStyle w:val=\"Heading1\"/>", R("Heading " + n))
                : P(
                    R("Plain text " + n + " with * star and café &amp; more. "),
                    R("bold", "<w:b/>"),
                    "<w:r><w:br/></w:r>",
                    R("# line after break", "<w:i/>"),
                    R("hidden", "<w:vanish/>"),
                    "<w:r><w:tab/><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/><w:noBreakHyphen/></w:r>"));
        }

        return body.ToString();
    }

    private static byte[] Document(int paragraphs) =>
        Docx(Paragraphs(paragraphs), StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1")), relationships: HyperlinkRelationships(("rId1", "https://example.com/a")));

    private static long Allocated(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        var sink = new DiscardingWriter();
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocxMarkdown.Convert(stream, sink);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfParagraphsAfterWarmUp()
    {
        byte[] small = Document(200);
        byte[] large = Document(20_000);
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
        }

        long smallBytes = Allocated(small);
        long largeBytes = Allocated(large);

        // The two documents differ by 19,800 paragraphs. A fixed per-conversion cost is allowed (JIT and pool warm-up can add a few KiB to either run); a per-paragraph cost would add at least 19,800 bytes.
        Assert.True(Math.Abs(largeBytes - smallBytes) < 16 * 1024, $"small: {smallBytes} bytes, large: {largeBytes} bytes");
    }

    [Fact]
    public void MD_LIM_01_ConversionOfALongParagraphDoesNotAllocateMoreThanAShortOneAfterWarmUp()
    {
        byte[] shortParagraph = Docx(PT(new string('x', 1000)));
        byte[] longParagraph = Docx(PT(string.Join(' ', Enumerable.Repeat("word", 200_000))));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(shortParagraph);
            _ = Allocated(longParagraph);
        }

        long shortBytes = Allocated(shortParagraph);
        long longBytes = Allocated(longParagraph);

        Assert.True(Math.Abs(longBytes - shortBytes) < 16 * 1024, $"short: {shortBytes} bytes, long: {longBytes} bytes");
    }

    private sealed class DiscardingWriter : IBufferWriter<byte>
    {
        private readonly byte[] _buffer = new byte[1 << 20];

        public void Advance(int count)
        {
        }

        public Memory<byte> GetMemory(int sizeHint = 0) => _buffer;

        public Span<byte> GetSpan(int sizeHint = 0) => _buffer;
    }
}

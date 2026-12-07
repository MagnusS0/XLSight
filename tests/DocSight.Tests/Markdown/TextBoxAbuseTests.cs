using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryHarness;

namespace DocSight.Tests.Markdown;

// Hostile text boxes (MD-SPC-01, MD-LIM-05, MD-LIM-01): deep nesting, large counts, truncated XML and very large content. Each test goes through
// the whole converter. A conversion stays bounded, ends with Markdown or with a typed error, and never throws any other exception.
public sealed class TextBoxAbuseTests
{
    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static string Nested(int levels)
    {
        string inner = PT("core");
        for (int i = 0; i < levels; i++)
        {
            inner = P(R("t" + i.ToString(CultureInfo.InvariantCulture)), Box(inner));
        }

        return inner;
    }

    private static string Choice(string requires, string content) => $"<mc:Choice Requires=\"{requires}\">{content}</mc:Choice>";

    private static string Alternate(string choice, string fallback) => $"<mc:AlternateContent>{choice}<mc:Fallback>{fallback}</mc:Fallback></mc:AlternateContent>";

    private static string VmlPict(string blocks) => $"<w:pict><v:shape><v:textbox><w:txbxContent>{blocks}</w:txbxContent></v:textbox></v:shape></w:pict>";

    private static (string Markdown, long Bytes, DocSightException? Error) Run(byte[] docx)
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(docx);
        try
        {
            DocxMarkdown.Convert(stream, writer);
            return (s_strictUtf8.GetString(writer.WrittenSpan), writer.WrittenCount, null);
        }
        catch (DocSightException error)
        {
            return (s_strictUtf8.GetString(writer.WrittenSpan), writer.WrittenCount, error);
        }
    }

    // ---- Nesting ----

    [Fact]
    public void MD_LIM_05_BoxesNestedEightDeepConvertWithEveryAnchorInOrder()
    {
        (string markdown, _, DocSightException? error) = Run(Docx(Nested(8)));

        Assert.Null(error);
        Assert.Equal("t7\n\nt6\n\nt5\n\nt4\n\nt3\n\nt2\n\nt1\n\nt0\n\ncore\n", markdown);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(40)]
    public void MD_LIM_05_BoxesNestedMoreThanEightDeepGiveALimitErrorAfterValidMarkdown(int levels)
    {
        (string markdown, _, DocSightException? error) = Run(Docx(Nested(levels)));

        Assert.NotNull(error);
        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);

        // What was written before the error is whole blocks, and it has no part of the box that was refused.
        Assert.DoesNotContain("core", markdown, StringComparison.Ordinal);
        Assert.True(markdown.Length == 0 || markdown.EndsWith('\n'), "The output ends with a complete line.");
    }

    [Fact]
    public void MD_LIM_05_LimitErrorInABoxWritesTheCompleteBlocksButNotTheOpenAnchorParagraphs()
    {
        // The anchor text of the eight open boxes waits in the stash, and the ninth box's anchor is in the paragraph buffer. All of them
        // are paragraphs that are still open when the error comes, and an open paragraph is never written.
        (string markdown, _, DocSightException? error) = Run(Docx(PT("closed") + Nested(9)));

        Assert.Equal(DocSightErrorKind.LimitExceeded, error?.Kind);
        Assert.Equal("closed\n", markdown);
    }

    // ---- Counts ----

    [Fact]
    public void MD_SPC_01_TenThousandBoxesInOneDocumentEachWriteTheirBlocks()
    {
        var body = new StringBuilder();
        for (int i = 0; i < 10_000; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            body.Append(P(R("a" + n), Box(PT("b" + n)), R("c" + n)));
        }

        (string markdown, _, DocSightException? error) = Run(Docx(body.ToString()));

        Assert.Null(error);
        Assert.StartsWith("a0\n\nb0\n\nc0\n\na1\n\nb1\n\nc1\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("a9999\n\nb9999\n\nc9999\n", markdown, StringComparison.Ordinal);
        Assert.Equal(30_000, markdown.Split("\n\n").Length);
    }

    [Fact]
    public void MD_SPC_01_TenThousandBoxesInOneParagraphKeepTheirOrderAndTheTextAroundThem()
    {
        var body = new StringBuilder("<w:p>" + R("lead"));
        for (int i = 0; i < 10_000; i++)
        {
            body.Append(Box(PT("b" + i.ToString(CultureInfo.InvariantCulture))));
        }

        body.Append(R("tail") + "</w:p>");

        (string markdown, _, DocSightException? error) = Run(Docx(body.ToString()));

        Assert.Null(error);
        Assert.StartsWith("lead\n\nb0\n\nb1\n\nb2\n", markdown, StringComparison.Ordinal);
        Assert.EndsWith("b9998\n\nb9999\n\ntail\n", markdown, StringComparison.Ordinal);
        Assert.Equal(10_002, markdown.Split("\n\n").Length);
    }

    [Fact]
    public void MD_SPC_01_TenThousandEmptyBoxesInOneParagraphLeaveTheParagraphWhole()
    {
        string body = P(R("before ") + string.Concat(Enumerable.Repeat(Box("<w:p/>"), 10_000)) + R("after"));

        Assert.Equal("before after\n", Md.Convert(Docx(body)));
    }

    [Fact]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheNumberOfBoxesInOneParagraphAfterWarmUp()
    {
        byte[] small = Docx(P(R("lead") + string.Concat(Enumerable.Repeat(Box(PT("box")), 100)) + R("tail")));
        byte[] large = Docx(P(R("lead") + string.Concat(Enumerable.Repeat(Box(PT("box")), 10_000)) + R("tail")));
        byte[] emptyBoxes = Docx(P(R("lead") + string.Concat(Enumerable.Repeat(Box("<w:p/>"), 10_000)) + R("tail")));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            _ = Allocated(small);
            _ = Allocated(large);
            _ = Allocated(emptyBoxes);
        }

        long smallBytes = Allocated(small);

        Assert.True(Math.Abs(Allocated(large) - smallBytes) < 16 * 1024, "boxes with text");
        Assert.True(Math.Abs(Allocated(emptyBoxes) - smallBytes) < 16 * 1024, "empty boxes");
    }

    // ---- Damaged XML ----

    [Fact]
    public void MD_SPC_01_XmlCutOffInsideABoxIsRepairedAndWritesWholeBlocksUpToTheCut()
    {
        string full = DocumentXml(P(R("before "), Box(PT("first") + PT("second words here")), R("after")));
        int cut = full.IndexOf("second", StringComparison.Ordinal) + 3;

        // Every cut from before the box to inside the second paragraph of the box: the reader closes what is open, and the output is whole blocks.
        for (int length = full.IndexOf("<w:p>", StringComparison.Ordinal); length <= cut; length++)
        {
            (string markdown, _, DocSightException? error) = Run(Docx("", documentXml: full[..length]));

            Assert.Null(error);
            Assert.True(markdown.Length == 0 || (markdown.EndsWith('\n') && !markdown.EndsWith("\n\n", StringComparison.Ordinal)), $"cut {length}");
            Assert.StartsWith(markdown.TrimEnd('\n'), "before\n\nfirst\n\nsecond words here", StringComparison.Ordinal);
        }

        Assert.Equal("before\n\nfirst\n\nsec\n", Run(Docx("", documentXml: full[..cut])).Markdown);
    }

    [Fact]
    public void MD_SPC_01_BoxWithoutItsEndTagIsRepairedAndTheTextAfterItIsNotLost()
    {
        string body = P(R("before "), Box(PT("inside")), R("after"));
        string broken = DocumentXml(body).Replace("</w:txbxContent>", string.Empty, StringComparison.Ordinal);

        (string markdown, _, DocSightException? error) = Run(Docx("", documentXml: broken));

        Assert.Null(error);
        Assert.Equal("before\n\ninside\n\nafter\n", markdown);
    }

    // ---- Boxes that are not read, or read once ----

    [Fact]
    public void MD_SPC_01_BoxInAFieldInstructionIsShown()
    {
        string body = P(FldBegin, FldInstr("X"), Box(PT("inside")), FldSeparate, R("result"), FldEnd);

        Assert.Equal("inside\n\nresult\n", Md.Convert(Docx(body)));
    }

    [Fact]
    public void MD_SPC_04_BoxInADeletedRunIsNotRead()
    {
        string deleted = "<w:del w:id=\"1\" w:author=\"a\">" + Box(PT("deleted words")) + "</w:del>";

        Assert.Equal("keep\n", Md.Convert(Docx(P(R("keep"), deleted))));
    }

    [Fact]
    public void MD_SPC_12_FallbackOfAnUnderstoodChoiceIsSkippedAndNothingIsReported()
    {
        string run = "<w:r>"
            + Alternate(
                Choice("wps", "<w:drawing><wp:anchor><a:graphic><a:graphicData><wps:wsp><wps:txbx><w:txbxContent>" + PT("choice words") + "</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing>"),
                VmlPict(PT("fallback words")))
            + "</w:r>";

        (string markdown, string[] deviations) = ConvertWithDeviations(P(R("lead "), run));

        Assert.Equal("lead\n\nchoice words\n", markdown);
        Assert.Empty(deviations);
    }

    [Fact]
    public void MD_SPC_12_DrawingMlAndVmlCopiesOfOneBoxWriteTheWordsOnce()
    {
        string drawing = "<w:drawing><wp:anchor><a:graphic><a:graphicData><wps:wsp><wps:txbx><w:txbxContent>" + PT("unique phrase") + "</w:txbxContent></wps:txbx></wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing>";
        string drawingFirst = "<w:r>" + Alternate(Choice("wps", drawing), VmlPict(PT("unique phrase"))) + "</w:r>";
        string vmlFirst = "<w:r>" + Alternate(Choice("v", VmlPict(PT("unique phrase"))), drawing) + "</w:r>";

        foreach (string run in new[] { drawingFirst, vmlFirst })
        {
            string markdown = Md.Convert(Docx(P(R("a"), run, R("b"))));

            Assert.Equal("a\n\nunique phrase\n\nb\n", markdown);
        }
    }

    // ---- Very large content ----

    private static long Allocated(byte[] docx)
    {
        using var stream = new MemoryStream(docx);
        return Allocated(stream);
    }

    private static long Allocated(Stream stream)
    {
        var sink = new DiscardingWriter();
        long before = GC.GetAllocatedBytesForCurrentThread();
        DocxMarkdown.Convert(stream, sink);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // A package whose main part is streamed into the archive, so a test can make a box of any size without holding the XML.
    // The words come from a pool, so that the part compresses by a ratio that real text has, and stays under the inflate limit.
    private static byte[] BoxPackage(long boxBytes, bool oneParagraph, bool inBox = true)
    {
        (string head, string tail) = Around(DocumentXml("\u0001"), "\u0001");
        (string boxHead, string boxTail) = Around(Box("\u0002"), "\u0002");
        string[] pool = WordPool();
        var random = new Random(7);

        using var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var rels = new StreamWriter(archive.CreateEntry("_rels/.rels", CompressionLevel.Fastest).Open(), new UTF8Encoding(false)))
            {
                rels.Write(DocxBuilder.PackageRelationshipsXml());
            }

            using var part = new StreamWriter(archive.CreateEntry("word/document.xml", CompressionLevel.Fastest).Open(), new UTF8Encoding(false), 1 << 16);
            part.Write(head);
            part.Write(inBox ? "<w:p>" + R("lead ") + boxHead : string.Empty);
            long written = 0;
            if (oneParagraph)
            {
                part.Write("<w:p><w:r><w:t>");
            }

            while (written < boxBytes)
            {
                if (!oneParagraph)
                {
                    part.Write("<w:p><w:r><w:t>");
                }

                for (int line = 0; line < 150; line++)
                {
                    string word = pool[random.Next(pool.Length)];
                    part.Write(word);
                    part.Write(' ');
                    written += word.Length + 1;
                }

                if (!oneParagraph)
                {
                    part.Write("</w:t></w:r></w:p>");
                    written += 40;
                }
            }

            if (oneParagraph)
            {
                part.Write("</w:t></w:r></w:p>");
            }

            part.Write(inBox ? boxTail + R(" tail") + "</w:p>" : string.Empty);
            part.Write(tail);
        }

        return package.ToArray();
    }

    private static (string Head, string Tail) Around(string text, string marker)
    {
        int index = text.IndexOf(marker, StringComparison.Ordinal);
        return (text[..index], text[(index + marker.Length)..]);
    }

    private static string[] WordPool()
    {
        var random = new Random(3);
        return [.. Enumerable.Range(0, 4096).Select(_ => string.Create(3 + random.Next(7), random, static (span, r) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = (char)('a' + r.Next(26));
            }
        }))];
    }

    // A 50 MiB box that was held in memory would allocate more than 50 MiB. A conversion that runs while other tests do can lose pooled buffers
    // to a garbage collection and rent them again, which costs a few hundred KiB, so the bound is far below the size of the box and above that noise.
    private const long Tolerance = 512 * 1024;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MD_LIM_01_AllocationDoesNotGrowWithTheSizeOfOneBoxAfterWarmUp(bool oneParagraph)
    {
        byte[] small = BoxPackage(256 * 1024, oneParagraph);
        _ = Allocated(small);
        _ = Allocated(small);
        long smallBytes = Allocated(small);

        // A box of 50 MiB of text: the part, not the box, decides the size of the input.
        using var large = new MemoryStream(BoxPackage(50L * 1024 * 1024, oneParagraph));
        long largeBytes = Allocated(large);

        Assert.True(Math.Abs(largeBytes - smallBytes) < Tolerance, $"small box: {smallBytes} bytes, 50 MiB box: {largeBytes} bytes");

        // The same text in the body allocates the same: a box costs no more memory than the body does.
        using var body = new MemoryStream(BoxPackage(50L * 1024 * 1024, oneParagraph, inBox: false));
        long bodyBytes = Allocated(body);
        Assert.True(Math.Abs(largeBytes - bodyBytes) < Tolerance, $"50 MiB body: {bodyBytes} bytes, 50 MiB box: {largeBytes} bytes");
    }
}

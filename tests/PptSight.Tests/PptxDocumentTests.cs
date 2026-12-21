using System.Buffers;
using System.Text;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

public sealed class PptxDocumentTests
{
    private static DeckBuilder Deck()
    {
        var deck = new DeckBuilder();
        for (int i = 1; i <= 6; i++)
        {
            deck.Slide(Pml.Title($"Title {i}") + Pml.Body("Body"), hidden: i == 3);
        }

        return deck.Section("Main", 1, 2, 3).Section("Extra", 4, 5, 6);
    }

    private static string ExpectedAll => TestSupport.Convert.ToMarkdown(Deck());

    [Fact]
    public void ConvertToMarkdown_BufferWriterWritesTheSameBytesAsConvertToString()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        var writer = new ArrayBufferWriter<byte>();

        PptxMarkdownResult result = document.ConvertToMarkdown(writer);

        Assert.Equal(ExpectedAll, Encoding.UTF8.GetString(writer.WrittenSpan));
        Assert.Equal(writer.WrittenCount, result.BytesWritten);
    }

    [Fact]
    public void ConvertToMarkdown_StreamWritesTheSameBytesAsConvertToString()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        using var output = new MemoryStream();

        PptxMarkdownResult result = document.ConvertToMarkdown(output);

        Assert.Equal(ExpectedAll, Encoding.UTF8.GetString(output.ToArray()));
        Assert.Equal(output.Length, result.BytesWritten);
    }

    [Fact]
    public async Task ConvertToMarkdownAsync_WritesTheSameBytesAsConvertToString()
    {
        await using PptxDocument document = await PptxDocument.OpenAsync(Deck().ToStream(), TestContext.Current.CancellationToken);
        using var output = new MemoryStream();

        PptxMarkdownResult result = await document.ConvertToMarkdownAsync(output, null, TestContext.Current.CancellationToken);

        Assert.Equal(ExpectedAll, Encoding.UTF8.GetString(output.ToArray()));
        Assert.Equal(6, result.SlidesWritten);
    }

    [Fact]
    public void OneDocumentConvertsWithDifferentOptions()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());

        string all = document.ConvertToString();
        string visible = document.ConvertToString(new PptxMarkdownOptions { IncludeHiddenSlides = false });
        string range = document.ConvertToString(new PptxMarkdownOptions { Slides = new SlideRange(2, 2) });

        Assert.Contains("Title 3", all, StringComparison.Ordinal);
        Assert.DoesNotContain("Title 3", visible, StringComparison.Ordinal);
        Assert.StartsWith("# Slide 2: Title 2", range, StringComparison.Ordinal);
        Assert.Equal(all, document.ConvertToString());
    }

    [Fact]
    public void Open_FromAPathReadsTheFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"pptsight-{Guid.NewGuid():N}.pptx");
        File.WriteAllBytes(path, Deck().ToBytes());
        try
        {
            using PptxDocument document = PptxDocument.Open(path);

            Assert.Equal(ExpectedAll, document.ConvertToString());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task FileBackedDocumentConvertsOnSeveralThreadsAtOnce()
    {
        string path = Path.Combine(Path.GetTempPath(), $"pptsight-{Guid.NewGuid():N}.pptx");
        File.WriteAllBytes(path, Deck().ToBytes());
        try
        {
            await using PptxDocument document = await PptxDocument.OpenAsync(path, TestContext.Current.CancellationToken);
            string expected = ExpectedAll;

            string[] results = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => document.ConvertToString())));

            Assert.All(results, result => Assert.Equal(expected, result));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task StreamBackedDocumentRefusesASecondConversionWhileOneRuns()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        using var gate = new ManualResetEventSlim();
        using var entered = new ManualResetEventSlim();
        using var blocking = new BlockingStream(entered, gate);

        Task<PptxMarkdownResult> first = Task.Run(() => document.ConvertToMarkdown(blocking));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.Throws<InvalidOperationException>(() => document.ConvertToString());
        gate.Set();
        await first;
    }

    [Fact]
    public async Task StreamBackedDocumentRefusesAnOutlineWhileAConversionRuns()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        using var gate = new ManualResetEventSlim();
        using var entered = new ManualResetEventSlim();
        using var blocking = new BlockingStream(entered, gate);

        Task<PptxMarkdownResult> first = Task.Run(() => document.ConvertToMarkdown(blocking), TestContext.Current.CancellationToken);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        Assert.Throws<InvalidOperationException>(() => document.ReadOutline(TestContext.Current.CancellationToken));
        gate.Set();
        await first;
    }

    [Fact]
    public void Open_NonSeekableStreamNeedsTheAsyncOverload()
    {
        using var stream = new NonSeekableStream(Deck().ToBytes());

        Assert.Throws<InvalidOperationException>(() => PptxDocument.Open(stream));
    }

    [Fact]
    public async Task OpenAsync_NonSeekableStreamIsCopiedAndConverted()
    {
        using var stream = new NonSeekableStream(Deck().ToBytes(), chunk: 7);

        await using PptxDocument document = await PptxDocument.OpenAsync(stream, TestContext.Current.CancellationToken);

        Assert.Equal(ExpectedAll, document.ConvertToString());
    }

    [Fact]
    public void Dispose_DoesNotCloseACallersStreamAndStopsFurtherUse()
    {
        using MemoryStream stream = Deck().ToStream();
        PptxDocument document = PptxDocument.Open(stream);

        document.Dispose();
        document.Dispose();

        Assert.True(stream.CanRead);
        Assert.Throws<ObjectDisposedException>(() => document.ConvertToString());
    }

    [Fact]
    public async Task DisposeAsync_StopsFurtherUse()
    {
        PptxDocument document = PptxDocument.Open(Deck().ToStream());

        await document.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await document.ConvertToMarkdownAsync(new MemoryStream(), null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Arguments_AreChecked()
    {
        Assert.Throws<ArgumentNullException>(() => PptxDocument.Open((string)null!));
        Assert.Throws<ArgumentNullException>(() => PptxDocument.Open((Stream)null!));
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        Assert.Throws<ArgumentNullException>(() => document.ConvertToMarkdown((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => document.ConvertToMarkdown((IBufferWriter<byte>)null!));
    }

    [Fact]
    public void PS_TRN_01_OutputStopsAfterTheLastHeadingThatFitsAndNamesTheCut()
    {
        DeckBuilder deck = Deck();
        string full = TestSupport.Convert.ToMarkdown(deck);
        int firstTwo = "# Slide 1: Title 1\n\n<!-- slide 1 section=\"Main\" -->\n\n# Slide 2: Title 2\n\n<!-- slide 2 section=\"Main\" -->\n".Length;

        using PptxDocument document = PptxDocument.Open(deck.ToStream());
        using var output = new MemoryStream();
        PptxMarkdownResult result = document.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = firstTwo + 120 });
        string markdown = Encoding.UTF8.GetString(output.ToArray());

        Assert.True(result.IsTruncated);
        Assert.True(result.BytesWritten <= firstTwo + 120);
        Assert.Equal(output.Length, result.BytesWritten);
        Assert.StartsWith(full[..firstTwo], markdown, StringComparison.Ordinal);
        int dropped = result.SlidesWritten + 1;
        Assert.EndsWith(
            $"> **[PptSight: output truncated at {firstTwo + 120} bytes in slide {dropped} of 6; continue from slide {dropped}]**\n",
            markdown,
            StringComparison.Ordinal);
        Assert.True(result.SlidesWritten >= 2);
        Assert.True(result.SlidesWritten < 6);
        Assert.Equal(result.SlidesWritten, result.LastCompleteSlide);
        Assert.Equal(6, result.SlideCount);
    }

    [Fact]
    public void PS_TRN_01_OutputThatFitsTheLimitExactlyIsNotTruncated()
    {
        DeckBuilder deck = Deck();
        long size = Encoding.UTF8.GetByteCount(TestSupport.Convert.ToMarkdown(deck));

        PptxMarkdownResult result = TestSupport.Convert.ToResult(deck, new PptxMarkdownOptions { MaxOutputBytes = size });

        Assert.False(result.IsTruncated);
        Assert.Equal(size, result.BytesWritten);
        Assert.Equal(6, result.SlidesWritten);
    }

    [Fact]
    public void PS_TRN_01_LimitSmallerThanTheNoticeGivesEmptyOutput()
    {
        PptxMarkdownResult result = TestSupport.Convert.ToResult(Deck(), new PptxMarkdownOptions { MaxOutputBytes = 10 });

        Assert.True(result.IsTruncated);
        Assert.Equal(0, result.BytesWritten);
        Assert.Equal(0, result.SlidesWritten);
        Assert.Equal(0, result.LastCompleteSlide);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(257)]
    public void ReadSizeDoesNotChangeTheOutput(int readSize)
    {
        DeckBuilder deck = Deck()
            .Slide(Pml.Shape("type=\"title\"", "<p:txBody><a:bodyPr/><a:p><a:r><a:t>R&amp;D é &#128512; </a:t></a:r><a:br/><a:r><a:t>x</a:t></a:r></a:p></p:txBody>"))
            .Slide(Pml.Group(Pml.Title("In group")));

        string reference = TestSupport.Convert.ToMarkdown(deck);
        string actual = TestSupport.Convert.ToMarkdown(deck, limits: new PptxLimits { LexerReadSize = readSize });

        Assert.Equal(reference, actual);
        Assert.Contains("R&D é", actual, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConvertToMarkdownAsync_CanceledTokenThrowsBeforeAnyOutput()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        using var output = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await document.ConvertToMarkdownAsync(output, null, cancellation.Token));

        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task ConvertToMarkdownAsync_CancelsBetweenSlidesAndKeepsTheCompletedOutput()
    {
        // The limit makes the conversion return to its caller after each slide. The stream cancels when it receives the first slide.
        using var cancellation = new CancellationTokenSource();
        using PptxDocument document = PptxDocument.Open(Deck().ToStream(), new PptxLimits { OutputFlushBytes = 1 });
        using var output = new CancelOnWriteStream(cancellation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await document.ConvertToMarkdownAsync(output, null, cancellation.Token));

        string markdown = Encoding.UTF8.GetString(output.ToArray());
        Assert.StartsWith("# Slide 1: Title 1\n", markdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Slide 3", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void ExceptionOfTheCallersWriterKeepsItsOwnType()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());

        Assert.Throws<NotSupportedException>(() => document.ConvertToMarkdown(new ThrowingWriter()));
    }

    [Fact]
    public void CancellationFromTheCallersWriterReachesTheCallerAndTheWriterIsNotCalledAgain()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        var failure = new OperationCanceledException("the writer gave up");
        var writer = new FailingWriter(failure);

        OperationCanceledException thrown = Assert.Throws<OperationCanceledException>(() => document.ConvertToMarkdown(writer));

        Assert.Same(failure, thrown);
        Assert.Equal(1, writer.Advances);
        Assert.Equal(writer.CallsAtFailure, writer.Calls);
    }

    [Fact]
    public void IOExceptionFromTheCallersWriterReachesTheCallerAndTheWriterIsNotCalledAgain()
    {
        using PptxDocument document = PptxDocument.Open(Deck().ToStream());
        var failure = new IOException("the writer failed");
        var writer = new FailingWriter(failure);

        IOException thrown = Assert.Throws<IOException>(() => document.ConvertToMarkdown(writer));

        Assert.Same(failure, thrown);
        Assert.Equal(1, writer.Advances);
        Assert.Equal(writer.CallsAtFailure, writer.Calls);
    }

    private sealed class FailingWriter(Exception failure) : IBufferWriter<byte>
    {
        public int Calls { get; private set; }

        public int Advances { get; private set; }

        public int CallsAtFailure { get; private set; }

        public void Advance(int count)
        {
            Calls++;
            Advances++;
            CallsAtFailure = Calls;
            throw failure;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            Calls++;
            return new byte[Math.Max(sizeHint, 16)];
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            Calls++;
            return new byte[Math.Max(sizeHint, 16)];
        }
    }

    private sealed class ThrowingWriter : IBufferWriter<byte>
    {
        public void Advance(int count) => throw new NotSupportedException();

        public Memory<byte> GetMemory(int sizeHint = 0) => new byte[Math.Max(sizeHint, 16)];

        public Span<byte> GetSpan(int sizeHint = 0) => new byte[Math.Max(sizeHint, 16)];
    }

    private sealed class CancelOnWriteStream(CancellationTokenSource cancellation) : MemoryStream
    {
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            base.Write(buffer.Span);
            cancellation.Cancel();
            return ValueTask.CompletedTask;
        }
    }

    // Blocks the first write until the test lets it go, so that a conversion is running while the test starts another.
    private sealed class BlockingStream(ManualResetEventSlim entered, ManualResetEventSlim gate) : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            entered.Set();
            gate.Wait(TimeSpan.FromSeconds(10));
            base.Write(buffer);
        }
    }
}

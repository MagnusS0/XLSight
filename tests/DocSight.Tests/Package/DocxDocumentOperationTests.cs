using System.Buffers;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.ImagePackage;

namespace DocSight.Tests.Package;

// DocxDocument as a unit of work: operations of every kind on one handle, how they share its archives, and the one error contract.
public sealed class DocxDocumentOperationTests
{
    private const int ImageCount = 8;

    // A document with many paragraphs and a picture per image, so that conversions and copies run long enough to overlap.
    private static (byte[] Docx, Dictionary<string, byte[]> Images) Illustrated(int paragraphs = 1500)
    {
        var body = new StringBuilder();
        for (int i = 0; i < paragraphs; i++)
        {
            body.Append(CultureInfo.InvariantCulture, $"<w:p><w:r><w:t>Paragraph {i} with some words in it.</w:t></w:r></w:p>");
            if (i % 100 == 0)
            {
                body.Append("<w:p>").Append(ImageXml.PicRun("picture " + i.ToString(CultureInfo.InvariantCulture), $"r:embed=\"rId{i / 100 % ImageCount}\"")).Append("</w:p>");
            }
        }

        var package = new ImagePackage(body.ToString());
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        for (int i = 0; i < ImageCount; i++)
        {
            byte[] bytes = new byte[150_000 + i];
            new Random(i).NextBytes(bytes);
            string name = $"word/media/image{i}.png";
            package.Image(MainPart, $"rId{i}", "/" + name).Entry(name, bytes);
            images[name] = bytes;
        }

        return (package.ToBytes(), images);
    }

    private static byte[] Copy(DocxDocument document, DocxImage image)
    {
        using var output = new MemoryStream();
        document.CopyImageTo(image, output);
        return output.ToArray();
    }

    // ---- Concurrency on a file-backed document ----

    [Fact]
    public async Task ConvertToMarkdown_ConcurrentConversionsOnAFileBackedDocumentMatchASingleConversion()
    {
        (byte[] docx, _) = Illustrated();
        using var file = new TempFile(docx);
        string expected;
        using (var input = new MemoryStream(docx))
        using (DocxDocument single = DocxDocument.Open(input))
        {
            expected = single.ConvertToString();
        }

        using DocxDocument document = DocxDocument.Open(file.Path);
        string[] outputs = await Task.WhenAll(Enumerable.Range(0, 24).Select(i => Task.Run(() => ConvertOnce(document, i), TestContext.Current.CancellationToken)));

        Assert.All(outputs, output => Assert.Equal(expected, output));
    }

    [Fact]
    public async Task ConvertToMarkdown_RunsBesideImageCopiesOnAFileBackedDocument()
    {
        (byte[] docx, Dictionary<string, byte[]> images) = Illustrated();
        using var file = new TempFile(docx);
        using DocxDocument document = DocxDocument.Open(file.Path);
        string expected = document.ConvertToString();
        DocxImage[] list = [.. document.GetImages()];

        Task<string>[] conversions = [.. Enumerable.Range(0, 8).Select(i => Task.Run(() => ConvertOnce(document, i), TestContext.Current.CancellationToken))];
        Task<byte[]>[] copies = [.. Enumerable.Range(0, 24).Select(i => Task.Run(() => Copy(document, list[i % list.Length]), TestContext.Current.CancellationToken))];
        await Task.WhenAll([.. conversions, .. copies]);

        Assert.All(conversions, conversion => Assert.Equal(expected, conversion.Result));
        for (int i = 0; i < copies.Length; i++)
        {
            Assert.Equal(images[list[i % list.Length].PartName], copies[i].Result);
        }
    }

    [Theory]
    [InlineData(4096)]
    [InlineData(1)]
    public async Task CallersFileStream_RunsConcurrentConversionsAndCopiesWithTheirOwnBytes(int bufferSize)
    {
        (byte[] docx, Dictionary<string, byte[]> images) = Illustrated();
        using var file = new TempFile(docx);
        string expected;
        using (var input = new MemoryStream(docx))
        using (DocxDocument single = DocxDocument.Open(input))
        {
            expected = single.ConvertToString();
        }

        using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize);
        using DocxDocument document = DocxDocument.Open(stream);
        DocxImage[] list = [.. document.GetImages()];

        Task<string>[] conversions = [.. Enumerable.Range(0, 12).Select(i => Task.Run(() => ConvertOnce(document, i), TestContext.Current.CancellationToken))];
        Task<byte[]>[] copies = [.. Enumerable.Range(0, 24).Select(i => Task.Run(() => Copy(document, list[i % list.Length]), TestContext.Current.CancellationToken))];
        await Task.WhenAll([.. conversions, .. copies]);

        Assert.All(conversions, conversion => Assert.Equal(expected, conversion.Result));
        for (int i = 0; i < copies.Length; i++)
        {
            Assert.Equal(images[list[i % list.Length].PartName], copies[i].Result);
        }
    }

    // Each output kind, so that the sync, the async and the string paths all run at once.
    private static async Task<string> ConvertOnce(DocxDocument document, int kind)
    {
        switch (kind % 4)
        {
            case 0:
                return document.ConvertToString();
            case 1:
                var writer = new ArrayBufferWriter<byte>();
                document.ConvertToMarkdown(writer);
                return Encoding.UTF8.GetString(writer.WrittenSpan);
            case 2:
                using (var output = new MemoryStream())
                {
                    document.ConvertToMarkdown(output);
                    return Encoding.UTF8.GetString(output.ToArray());
                }

            default:
                using (var output = new MemoryStream())
                {
                    await document.ConvertToMarkdownAsync(output, cancellationToken: TestContext.Current.CancellationToken);
                    return Encoding.UTF8.GetString(output.ToArray());
                }
        }
    }

    // ---- A stream-backed document ----

    [Fact]
    public async Task StreamBackedDocument_RefusesEveryOtherOperationWhileACopyRunsButReadsTheBuiltList()
    {
        (byte[] docx, Dictionary<string, byte[]> images) = Illustrated();
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        IReadOnlyList<DocxImage> list = document.GetImages();
        DocxImage image = list[0];
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var blocking = new BlockingStream(entered, release);

        Task first = Task.Run(() => document.CopyImageTo(image, blocking), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        try
        {
            Assert.Throws<InvalidOperationException>(() => document.CopyImageTo(image, new MemoryStream()));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await document.CopyImageToAsync(image, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken));
            Assert.Throws<InvalidOperationException>(() => document.ConvertToString());
            Assert.Throws<InvalidOperationException>(() => document.ConvertToMarkdown(new MemoryStream()));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await document.ConvertToMarkdownAsync(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken));

            Assert.Same(list, document.GetImages());
            Assert.True(document.TryGetImage(image.PartName, out DocxImage? found));
            Assert.Same(image, found);
        }
        finally
        {
            release.Set();
        }

        await first;
        Assert.Equal(images[image.PartName], blocking.ToArray());
        Assert.Equal(images[image.PartName], Copy(document, image));
    }

    [Fact]
    public async Task StreamBackedDocument_RefusesToBuildTheListWhileAConversionRuns()
    {
        (byte[] docx, _) = Illustrated();
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var blocking = new BlockingStream(entered, release);

        Task<DocxMarkdownResult> conversion = Task.Run(() => document.ConvertToMarkdown(blocking), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        try
        {
            Assert.Throws<InvalidOperationException>(() => document.GetImages());
            Assert.Throws<InvalidOperationException>(() => document.TryGetImage("word/media/image0.png", out _));
        }
        finally
        {
            release.Set();
        }

        await conversion;
        Assert.Equal(ImageCount, document.GetImages().Count);
        Assert.Equal(document.ConvertToString(), Encoding.UTF8.GetString(blocking.ToArray()));
    }

    // ---- Which streams are file-backed ----

    [Fact]
    public void FileStreamSubclass_ThatShowsAWindowOfALargerFileListsCopiesAndConvertsTheWindow()
    {
        (byte[] docx, Dictionary<string, byte[]> images) = Illustrated();
        byte[] prefix = new byte[4099];
        new Random(7).NextBytes(prefix);
        using var file = new TempFile([.. prefix, .. docx]);
        string expected;
        using (DocxDocument reference = DocxDocument.Open(new MemoryStream(docx)))
        {
            expected = reference.ConvertToString();
        }

        using var window = new WindowFileStream(file.Path, prefix.Length);
        using DocxDocument document = DocxDocument.Open(window);

        Assert.Equal(images.Keys, document.GetImages().Select(static image => image.PartName));
        Assert.All(document.GetImages(), image => Assert.Equal(images[image.PartName], Copy(document, image)));
        Assert.Equal(expected, document.ConvertToString());
    }

    [Fact]
    public async Task FileStreamSubclass_MakesTheDocumentStreamBacked()
    {
        (byte[] docx, _) = Illustrated();
        using var file = new TempFile(docx);
        using var window = new WindowFileStream(file.Path, 0);
        using DocxDocument document = DocxDocument.Open(window);
        DocxImage image = document.GetImages()[0];
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var blocking = new BlockingStream(entered, release);

        Task first = Task.Run(() => document.CopyImageTo(image, blocking), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        try
        {
            Assert.Throws<InvalidOperationException>(() => document.ConvertToString());
        }
        finally
        {
            release.Set();
        }

        await first;
    }

    // ---- The list ----

    [Fact]
    public void GetImages_ReturnsOneReadOnlyListThatCannotBeCastBackOrChanged()
    {
        (byte[] docx, _) = Illustrated();
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));

        IReadOnlyList<DocxImage> list = document.GetImages();

        Assert.IsNotType<DocxImage[]>(list);
        Assert.IsType<ReadOnlyCollection<DocxImage>>(list);
        Assert.Same(list, document.GetImages());
        var asList = (IList<DocxImage>)list;
        Assert.True(asList.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => asList[0] = asList[1]);
        Assert.Throws<NotSupportedException>(() => asList.Clear());
    }

    [Fact]
    public void DocxImage_DoesNotKeepItsDocumentAlive()
    {
        (DocxImage image, WeakReference document) = ImageOfADisposedDocument();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(document.IsAlive);
        Assert.Equal("word/media/image0.png", image.PartName);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (DocxImage Image, WeakReference Document) ImageOfADisposedDocument()
    {
        (byte[] docx, _) = Illustrated();
        DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        DocxImage image = document.GetImages()[0];
        document.Dispose();
        return (image, new WeakReference(document));
    }

    [Fact]
    public void CopyImageTo_ThrowsObjectDisposedForAnImageOfItsDisposedDocument()
    {
        (byte[] docx, _) = Illustrated();
        DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        DocxImage image = document.GetImages()[0];
        document.Dispose();

        Assert.Throws<ObjectDisposedException>(() => document.CopyImageTo(image, new MemoryStream()));
    }

    // ---- One error contract ----

    [Fact]
    public void GetImages_WrapsAnUnexpectedExceptionAsInternalErrorWithTheOriginalAsInner()
    {
        var defect = new KeyNotFoundException("simulated");
        using var input = new FaultingStream(Illustrated().Docx, defect);
        using DocxDocument document = DocxDocument.Open(input);
        input.Armed = true;

        DocSightException error = Assert.Throws<DocSightException>(() => document.GetImages());

        Assert.Equal(DocSightErrorKind.InternalError, error.Kind);
        Assert.Same(defect, error.InnerException);
        input.Armed = false;
        Assert.Equal(ImageCount, document.GetImages().Count);
    }

    [Fact]
    public async Task CopyImageTo_WrapsAnUnexpectedExceptionOfThePackageAsInternalError()
    {
        var defect = new KeyNotFoundException("simulated");
        using var input = new FaultingStream(Illustrated().Docx, defect);
        using DocxDocument document = DocxDocument.Open(input);
        DocxImage image = document.GetImages()[0];
        input.Armed = true;

        DocSightException sync = Assert.Throws<DocSightException>(() => document.CopyImageTo(image, new MemoryStream()));
        DocSightException async = await Assert.ThrowsAsync<DocSightException>(async () => await document.CopyImageToAsync(image, new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.InternalError, sync.Kind);
        Assert.Same(defect, sync.InnerException);
        Assert.Equal(DocSightErrorKind.InternalError, async.Kind);
        Assert.Same(defect, async.InnerException);
    }

    [Fact]
    public async Task CopyImageTo_PassesAnExceptionOfTheDestinationThroughWithItsType()
    {
        using DocxDocument document = DocxDocument.Open(new MemoryStream(Illustrated().Docx));
        DocxImage image = document.GetImages()[0];
        var failure = new InvalidOperationException("the destination is broken");

        InvalidOperationException sync = Assert.Throws<InvalidOperationException>(() => document.CopyImageTo(image, new ThrowingStream(failure)));
        InvalidOperationException async = await Assert.ThrowsAsync<InvalidOperationException>(async () => await document.CopyImageToAsync(image, new ThrowingStream(failure), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Same(failure, sync);
        Assert.Same(failure, async);
    }

    [Fact]
    public void ConvertToMarkdown_WrapsAnUnexpectedExceptionAsInternalError()
    {
        var defect = new KeyNotFoundException("simulated");
        using var input = new FaultingStream(Illustrated().Docx, defect);
        using DocxDocument document = DocxDocument.Open(input);
        input.Armed = true;

        DocSightException error = Assert.Throws<DocSightException>(() => document.ConvertToString());

        Assert.Equal(DocSightErrorKind.InternalError, error.Kind);
        Assert.Same(defect, error.InnerException);
    }

    // ---- Dispose and a changed file while an operation runs ----

    // How a document is opened, for the tests of Dispose: from a path, from a stream that cannot seek (OpenAsync copies it into a stream that
    // the document owns), and from a caller's seekable stream, which Dispose leaves open.
    public enum Source
    {
        Path,
        OwnedStream,
        CallersStream,
    }

    private static async Task<DocxDocument> OpenFrom(Source source, string path, byte[] docx) => source switch
    {
        Source.Path => DocxDocument.Open(path),
        Source.OwnedStream => await DocxDocument.OpenAsync(new NonSeekableStream(docx), TestContext.Current.CancellationToken),
        _ => DocxDocument.Open(new MemoryStream(docx)),
    };

    // Dispose disposes the archives and the streams that the document owns, so an operation that reads them then fails, always with
    // ObjectDisposedException. A caller's stream stays open, so an operation that already reads it can also complete.
    private static void AssertDisposedFailure(Source source, Exception? error)
    {
        if (source == Source.CallersStream && error is null)
        {
            return;
        }

        Assert.IsType<ObjectDisposedException>(error);
    }

    [Theory]
    [InlineData(Source.Path)]
    [InlineData(Source.OwnedStream)]
    [InlineData(Source.CallersStream)]
    public async Task Dispose_DuringAConversionMakesItThrowObjectDisposed(Source source)
    {
        (byte[] docx, _) = Illustrated(paragraphs: 30_000);
        using var file = new TempFile(docx);
        DocxDocument document = await OpenFrom(source, file.Path, docx);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var output = new BlockingStream(entered, release);

        Task conversion = Task.Run(() => document.ConvertToMarkdown(output), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        document.Dispose();
        release.Set();

        AssertDisposedFailure(source, await Record.ExceptionAsync(() => conversion));
    }

    [Theory]
    [InlineData(Source.Path)]
    [InlineData(Source.OwnedStream)]
    [InlineData(Source.CallersStream)]
    public async Task Dispose_DuringACopyMakesItThrowObjectDisposed(Source source)
    {
        (byte[] docx, _) = Illustrated();
        using var file = new TempFile(docx);
        DocxDocument document = await OpenFrom(source, file.Path, docx);
        DocxImage image = document.GetImages()[1];
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var output = new BlockingStream(entered, release);

        Task copy = Task.Run(() => document.CopyImageToAsync(image, output, cancellationToken: TestContext.Current.CancellationToken).AsTask(), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        document.Dispose();
        release.Set();

        AssertDisposedFailure(source, await Record.ExceptionAsync(() => copy));
    }

    [Fact]
    public async Task Dispose_DuringConcurrentOperationsOnAFileBackedDocumentGivesOnlyObjectDisposed()
    {
        (byte[] docx, _) = Illustrated(paragraphs: 10_000);
        using var file = new TempFile(docx);
        for (int round = 0; round < 5; round++)
        {
            DocxDocument document = DocxDocument.Open(file.Path);
            DocxImage[] list = [.. document.GetImages()];
            Task[] operations =
            [
                .. Enumerable.Range(0, 12).Select(i => Task.Run(
                    async () =>
                    {
                        if (i % 2 == 0)
                        {
                            document.ConvertToString();
                        }
                        else
                        {
                            await document.CopyImageToAsync(list[i % list.Length], new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
                        }
                    },
                    TestContext.Current.CancellationToken)),
            ];
            Thread.Sleep(round);
            document.Dispose();

            foreach (Task operation in operations)
            {
                Exception? error = await Record.ExceptionAsync(() => operation);
                Assert.True(error is null or ObjectDisposedException, $"Round {round}: {error}");
            }
        }
    }

    [Fact]
    public async Task FileCutShortAfterOpen_MakesAnOperationOnANewArchiveThrowIOException()
    {
        // Windows refuses to write a file that a FileShare.Read handle holds, so the file cannot change there.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The open document blocks writers on Windows.");
        (byte[] docx, _) = Illustrated();
        using var file = new TempFile(docx);
        using DocxDocument document = DocxDocument.Open(file.Path);
        DocxImage image = document.GetImages()[1];
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var output = new BlockingStream(entered, release);

        // The copy holds the first archive, so the next operation opens a new one over the cut file.
        Task copy = Task.Run(() => document.CopyImageTo(image, output), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        foreach (long length in new long[] { 10, 1000, docx.Length / 2 })
        {
            using (var writer = new FileStream(file.Path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                writer.SetLength(length);
            }

            IOException error = Assert.Throws<IOException>(() => document.ConvertToString());
            Assert.Contains("changed after the document was opened", error.Message, StringComparison.Ordinal);
        }

        release.Set();
        await Assert.ThrowsAsync<IOException>(() => copy);
    }

    [Fact]
    public void FileGrownByOneByteAfterOpen_MakesTheNextCopyAndConversionThrowIOException()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The open document blocks writers on Windows.");
        (byte[] docx, Dictionary<string, byte[]> images) = Illustrated();
        using var file = new TempFile(docx);
        using DocxDocument document = DocxDocument.Open(file.Path);
        DocxImage image = document.GetImages()[1];
        Assert.Equal(images[image.PartName], Copy(document, image));

        // The archive that the first copy used is idle again, and an idle archive must not read the changed file unnoticed.
        using (var writer = new FileStream(file.Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            writer.WriteByte(0);
        }

        Assert.Throws<IOException>(() => Copy(document, image));
        Assert.Throws<IOException>(() => document.ConvertToString());
    }

    [Fact]
    public async Task FileRewrittenWithADirectoryOverTheLimits_FailsANewArchiveBeforeItReadsTheDirectory()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The open document blocks writers on Windows.");
        (byte[] docx, _) = Illustrated();
        int entries;
        using (var original = new System.IO.Compression.ZipArchive(new MemoryStream(docx), System.IO.Compression.ZipArchiveMode.Read))
        {
            entries = original.Entries.Count;
        }

        DocxLimits limits = DocxLimits.Default with { MaxPackageEntries = entries + 2 };
        using var file = new TempFile(docx);
        using DocxDocument document = DocxDocument.Open(file.Path, limits);
        DocxImage image = document.GetImages()[1];
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var output = new BlockingStream(entered, release);

        // The copy holds the first archive. The rewrite keeps the length, so only the new archive's directory shows the change.
        Task copy = Task.Run(() => document.CopyImageTo(image, output), TestContext.Current.CancellationToken);
        entered.Wait(TestContext.Current.CancellationToken);
        File.WriteAllBytes(file.Path, ZipOfLength(entries + 20, docx.Length));
        IOException error = Assert.Throws<IOException>(() => document.ConvertToString());
        release.Set();
        await Record.ExceptionAsync(() => copy);

        Assert.Contains("changed after the document was opened", error.Message, StringComparison.Ordinal);
        DocSightException limit = Assert.IsType<DocSightException>(error.InnerException);
        Assert.Equal(DocSightErrorKind.LimitExceeded, limit.Kind);
    }

    // A zip with the given entry count and exactly the given length: a stored filler entry takes up the rest.
    private static byte[] ZipOfLength(int entryCount, int length)
    {
        byte[] Build(int filler)
        {
            var output = new MemoryStream();
            using (var archive = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                for (int i = 0; i < entryCount - 1; i++)
                {
                    archive.CreateEntry("e" + i.ToString(CultureInfo.InvariantCulture), System.IO.Compression.CompressionLevel.NoCompression);
                }

                using Stream stream = archive.CreateEntry("filler", System.IO.Compression.CompressionLevel.NoCompression).Open();
                stream.Write(new byte[filler]);
            }

            return output.ToArray();
        }

        byte[] first = Build(0);
        byte[] sized = Build(length - first.Length);
        Assert.Equal(length, sized.Length);
        return sized;
    }

    // ---- Exceptions of the caller's output ----

    [Fact]
    public async Task ConvertToMarkdown_AnOutputThatDisposesTheDocumentAndThrowsKeepsItsException()
    {
        (byte[] docx, _) = Illustrated();
        using var file = new TempFile(docx);
        var thrown = new InvalidDataException("The output failed.");

        DocxDocument syncDocument = DocxDocument.Open(file.Path);
        using (var output = new DisposingStream(syncDocument, thrown))
        {
            Assert.Same(thrown, Assert.Throws<InvalidDataException>(() => syncDocument.ConvertToMarkdown(output)));
        }

        DocxDocument asyncDocument = DocxDocument.Open(file.Path);
        using (var output = new DisposingStream(asyncDocument, thrown))
        {
            Assert.Same(thrown, await Assert.ThrowsAsync<InvalidDataException>(
                async () => await asyncDocument.ConvertToMarkdownAsync(output, cancellationToken: TestContext.Current.CancellationToken)));
        }

        DocxDocument writerDocument = DocxDocument.Open(file.Path);
        Assert.Same(thrown, Assert.Throws<InvalidDataException>(() => writerDocument.ConvertToMarkdown(new DisposingWriter(writerDocument, thrown))));
    }

    [Fact]
    public async Task CopyImageTo_ADestinationThatDisposesTheDocumentAndThrowsKeepsItsException()
    {
        (byte[] docx, _) = Illustrated();
        using var file = new TempFile(docx);
        var thrown = new InvalidDataException("The destination failed.");

        DocxDocument syncDocument = DocxDocument.Open(file.Path);
        DocxImage syncImage = syncDocument.GetImages()[1];
        using (var destination = new DisposingStream(syncDocument, thrown))
        {
            Assert.Same(thrown, Assert.Throws<InvalidDataException>(() => syncDocument.CopyImageTo(syncImage, destination)));
        }

        DocxDocument asyncDocument = DocxDocument.Open(file.Path);
        DocxImage asyncImage = asyncDocument.GetImages()[1];
        using (var destination = new DisposingStream(asyncDocument, thrown))
        {
            Assert.Same(thrown, await Assert.ThrowsAsync<InvalidDataException>(
                async () => await asyncDocument.CopyImageToAsync(asyncImage, destination, cancellationToken: TestContext.Current.CancellationToken)));
        }
    }

    // ---- Helpers ----

    private sealed class TempFile : IDisposable
    {
        public TempFile(byte[] bytes)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "docsight-operations-" + Guid.NewGuid().ToString("N") + ".docx");
            File.WriteAllBytes(Path, bytes);
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }

    // A FileStream that shows the bytes of its file from an offset on, as a stream of its own: position 0 is the byte at the offset.
    private sealed class WindowFileStream : FileStream
    {
        private readonly long _offset;

        public WindowFileStream(string path, long offset)
            : base(path, FileMode.Open, FileAccess.Read, FileShare.Read)
        {
            _offset = offset;
            base.Seek(offset, SeekOrigin.Begin);
        }

        public override long Length => base.Length - _offset;

        public override long Position
        {
            get => base.Position - _offset;
            set => base.Position = value + _offset;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            origin == SeekOrigin.Begin ? base.Seek(offset + _offset, SeekOrigin.Begin) - _offset : base.Seek(offset, origin) - _offset;
    }

    // A writable stream that blocks its first write until the test releases it, after it stores the bytes.
    private sealed class BlockingStream(ManualResetEventSlim entered, ManualResetEventSlim release) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, count);
            entered.Set();
            release.Wait(TestContext.Current.CancellationToken);
        }

        public override void Write(ReadOnlySpan<byte> buffer) => Write(buffer.ToArray(), 0, buffer.Length);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Write(buffer.Span);
            return ValueTask.CompletedTask;
        }
    }

    // An input stream whose reads throw a chosen exception while it is armed.
    private sealed class FaultingStream(byte[] data, Exception exception) : MemoryStream(data)
    {
        public bool Armed { get; set; }

        public override int Read(byte[] buffer, int offset, int count) =>
            Armed ? throw exception : base.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Armed ? throw exception : base.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Armed ? throw exception : base.ReadAsync(buffer, cancellationToken);
    }

    // An output whose first write disposes the document and then throws, as a caller's stream might.
    private sealed class DisposingStream(DocxDocument document, Exception exception) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => Fail();

        public override void Write(ReadOnlySpan<byte> buffer) => Fail();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Fail();
            return ValueTask.CompletedTask;
        }

        private void Fail()
        {
            document.Dispose();
            throw exception;
        }
    }

    private sealed class DisposingWriter(DocxDocument document, Exception exception) : IBufferWriter<byte>
    {
        private readonly byte[] _buffer = new byte[64 * 1024];

        public void Advance(int count)
        {
            document.Dispose();
            throw exception;
        }

        public Memory<byte> GetMemory(int sizeHint = 0) => _buffer;

        public Span<byte> GetSpan(int sizeHint = 0) => _buffer;
    }

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    private sealed class ThrowingStream(Exception exception) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => throw exception;

        public override void Write(ReadOnlySpan<byte> buffer) => throw exception;

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => throw exception;
    }
}

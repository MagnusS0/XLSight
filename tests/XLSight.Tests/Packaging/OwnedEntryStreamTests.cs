using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Sight.Common.Packaging;
using XLSight.Internal.Packaging;
using Xunit;

namespace XLSight.Tests.Packaging;

/// <summary>
/// Tests for OwnedEntryStream through OpcPackage,
/// exercised through <see cref="OpcPackage.TryOpenFreshEntry"/> which requires
/// a file-backed (FileStream) package.
/// </summary>
public sealed class OwnedEntryStreamTests : IDisposable
{
    private readonly string _tempFile;

    public OwnedEntryStreamTests()
    {
        // Write a small xlsx-shaped zip to a temp file in the test output dir
        _tempFile = Path.Combine(AppContext.BaseDirectory, $"TestData_Temp_{Guid.NewGuid():N}.xlsx");
        CreateSmallPackage(_tempFile);
    }

    public void Dispose()
    {
        if (File.Exists(_tempFile))
        {
            File.Delete(_tempFile);
        }
    }

    private static void CreateSmallPackage(string path)
    {
        using var fs = File.Create(path);
        using var archive = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);
        ZipArchiveEntry entry = archive.CreateEntry("xl/workbook.xml");
        using Stream entryStream = entry.Open();
        using var writer = new StreamWriter(entryStream, Encoding.UTF8, leaveOpen: true);
        writer.Write("<workbook/>");
    }

    private OpcPackage OpenFileBacked()
    {
        var fs = new FileStream(_tempFile, FileMode.Open, FileAccess.Read, FileShare.Read);
        return OpcPackage.Open(fs, ownsStream: true);
    }

    // ── IsFileBacked ──────────────────────────────────────────────────────────

    [Fact]
    public void IsFileBacked_WhenOpenedFromFileStream_IsTrue()
    {
        using var package = OpenFileBacked();
        Assert.True(package.IsFileBacked);
    }

    // ── TryOpenFreshEntry — OwnedEntryStream.CanRead / CanSeek / CanWrite ────

    [Fact]
    public void TryOpenFreshEntry_CanRead_IsTrue()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        Assert.True(stream!.CanRead);
    }

    [Fact]
    public void TryOpenFreshEntry_CanSeek_IsFalse()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        // Zip entry contents go through DeflateStream which is non-seekable
        Assert.False(stream!.CanSeek);
    }

    [Fact]
    public void TryOpenFreshEntry_CanWrite_IsFalse()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        Assert.False(stream!.CanWrite);
    }

    // ── Read ─────────────────────────────────────────────────────────────────

    [Fact]
    public void TryOpenFreshEntry_Read_ReturnsBytesFromEntry()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);

        using var reader = new StreamReader(stream!, Encoding.UTF8);
        string content = reader.ReadToEnd();
        Assert.Equal("<workbook/>", content);
    }

    [Fact]
    public void TryOpenFreshEntry_ReadSpan_ReturnsBytesFromEntry()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);

        var buf = new byte[64];
        int read = stream!.Read(buf.AsSpan());
        Assert.True(read > 0);
    }

    [Fact]
    public void TryOpenFreshEntry_ReadByte_ReturnsByteFromEntry()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);

        Assert.NotEqual(-1, stream!.ReadByte());
    }


    [Fact]
    public void TryOpenFreshEntry_Length_Getter_IsInvoked()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);

        if (!stream!.CanSeek)
        {
            Assert.Throws<NotSupportedException>(() => _ = stream.Length);
        }
        else
        {
            _ = stream.Length;
        }
    }

    [Fact]
    public void TryOpenFreshEntry_Position_GetSet_AreInvoked()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);

        if (!stream!.CanSeek)
        {
            Assert.Throws<NotSupportedException>(() => _ = stream.Position);
            Assert.Throws<NotSupportedException>(() => stream.Position = 0);
        }
        else
        {
            long position = stream.Position;
            stream.Position = position;
        }
    }

    // ── Flush ─────────────────────────────────────────────────────────────────

    [Fact]
    public void TryOpenFreshEntry_Flush_DoesNotThrow()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        stream!.Flush(); // must not throw
    }

    // ── Seek / SetLength / Write throw on non-seekable inner stream ───────────

    [Fact]
    public void TryOpenFreshEntry_Seek_ThrowsWhenNotSeekable()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        if (!stream!.CanSeek)
        {
            Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        }
    }

    [Fact]
    public void TryOpenFreshEntry_Write_ThrowsWhenNotWritable()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        if (!stream!.CanWrite)
        {
            Assert.Throws<NotSupportedException>(
                () => stream.Write(new byte[] { 1, 2, 3 }, 0, 3));
        }
    }

    [Fact]
    public void TryOpenFreshEntry_SetLength_ThrowsWhenNotSupported()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        if (!stream!.CanWrite)
        {
            Assert.ThrowsAny<NotSupportedException>(() => stream.SetLength(10));
        }
    }

    // ── ReadAsync ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task TryOpenFreshEntry_ReadAsyncMemory_ReturnsBytesFromEntry()
    {
        using var package = OpenFileBacked();
        Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        await using (stream)
        {
            var buf = new byte[64];
            int read = await stream!.ReadAsync(buf.AsMemory(), TestContext.Current.CancellationToken);
            Assert.True(read > 0);
        }
    }

    // The pooled archive's FileStream is opened for synchronous I/O, so ReadAsync would only run
    // the same blocking read on a thread-pool thread. It must complete inline instead.
    [Fact]
    public async Task TryOpenFreshEntry_ReadAsync_CompletesSynchronouslyWithEntryBytes()
    {
        using var package = OpenFileBacked();
        using Stream? stream = package.TryOpenFreshEntryUnbuffered("xl/workbook.xml");
        Assert.NotNull(stream);

        var buf = new byte[64];
        ValueTask<int> pending = stream!.ReadAsync(buf.AsMemory(), TestContext.Current.CancellationToken);
        Assert.True(pending.IsCompletedSuccessfully);
        int read = await pending;
        Assert.Equal("<workbook/>", Encoding.UTF8.GetString(buf, 0, read).TrimStart('\uFEFF'));

        Task<int> end = stream.ReadAsync(buf, 0, buf.Length, TestContext.Current.CancellationToken);
        Assert.True(end.IsCompletedSuccessfully);
        Assert.Equal(0, await end);
    }

    // A UI or single-threaded caller must still be moved off its thread by the first read, so
    // the inline path is skipped while a SynchronizationContext is current.
    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, 0, 1)]
    public async Task ReadAsync_InlinesOnlyWithoutSynchronizationContext(bool withContext, int expectedSync, int expectedAsync)
    {
        var inner = new RecordingStream();
        await using var stream = new OwnedEntryStream(inner, new NoopDisposable(), completeAsyncReadsSynchronously: true);
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(withContext ? new SynchronizationContext() : null);
        try
        {
            _ = await stream.ReadAsync(new byte[4].AsMemory(), TestContext.Current.CancellationToken);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.Equal((expectedSync, expectedAsync), (inner.SyncReads, inner.AsyncReads));
    }

    private sealed class NoopDisposable : IDisposable
    {
        public void Dispose() { }
    }

    private sealed class RecordingStream : MemoryStream
    {
        public int SyncReads { get; private set; }
        public int AsyncReads { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            SyncReads++;
            return 0;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            AsyncReads++;
            return ValueTask.FromResult(0);
        }
    }

    [Fact]
    public async Task TryOpenFreshEntry_ReadAsync_PreCanceled_ThrowsWithoutConsumingBytes()
    {
        using var package = OpenFileBacked();
        Stream? stream = package.TryOpenFreshEntryUnbuffered("xl/workbook.xml");
        Assert.NotNull(stream);
        await using (stream)
        {
            using var source = new CancellationTokenSource();
            await source.CancelAsync();
            var buf = new byte[64];

            ValueTask<int> canceled = stream!.ReadAsync(buf.AsMemory(), source.Token);
            Assert.True(canceled.IsCanceled);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await canceled);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => stream.ReadAsync(buf, 0, buf.Length, source.Token));

            int read = await stream.ReadAsync(buf.AsMemory(), TestContext.Current.CancellationToken);
            Assert.Equal("<workbook/>", Encoding.UTF8.GetString(buf, 0, read).TrimStart('\uFEFF'));
        }
    }

    [Fact]
    public async Task TryOpenFreshEntry_ReadAsyncAfterDispose_FaultsInsteadOfThrowingSynchronously()
    {
        using var package = OpenFileBacked();
        Stream? stream = package.TryOpenFreshEntryUnbuffered("xl/workbook.xml");
        Assert.NotNull(stream);
        stream!.Dispose();

        ValueTask<int> faulted = stream.ReadAsync(new byte[8].AsMemory(), TestContext.Current.CancellationToken);
        Assert.True(faulted.IsFaulted);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await faulted);
    }

    // ── Dispose closes the archive owner ─────────────────────────────────────

    [Fact]
    public void TryOpenFreshEntry_DisposeStream_ClosesOwnerArchive()
    {
        using var package = OpenFileBacked();
        Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        stream!.Dispose(); // should dispose both BufferedStream and ZipArchive owner
        // Attempting to read after dispose should throw
        Assert.Throws<ObjectDisposedException>(() => stream.Read(new byte[1], 0, 1));
    }

    // ── DisposeAsync ──────────────────────────────────────────────────────────

    [Fact]
    public async Task TryOpenFreshEntry_DisposeAsync_DisposesCorrectly()
    {
        using var package = OpenFileBacked();
        Stream? stream = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.NotNull(stream);
        await stream!.DisposeAsync();
        await stream.DisposeAsync();
        stream.Dispose();
    }

    // ── Entry not found returns null ──────────────────────────────────────────

    [Fact]
    public void TryOpenFreshEntry_MissingEntry_ReturnsNull()
    {
        using var package = OpenFileBacked();
        Stream? stream = package.TryOpenFreshEntry("xl/nonexistent.xml");
        Assert.Null(stream);
    }

    [Fact]
    public void TryOpenFreshEntry_WhenEntryOpenFails_ReturnsArchiveToPool()
    {
        SetUnsupportedCompressionMethod(_tempFile);
        using var package = OpenFileBacked();

        Assert.Throws<InvalidDataException>(() => package.TryOpenFreshEntry("xl/workbook.xml"));

        Assert.Equal(1, package.PooledArchiveCount);
    }

    [Fact]
    public void TryOpenFreshEntry_AfterParallelSpike_CapsIdlePool()
    {
        using var package = OpenFileBacked();
        Stream[] streams = [.. Enumerable.Range(0, 8).Select(_ =>
            Assert.IsAssignableFrom<Stream>(package.TryOpenFreshEntry("xl/workbook.xml")))];

        foreach (Stream stream in streams)
        {
            stream.Dispose();
        }

        Assert.Equal(4, package.PooledArchiveCount);
    }

    // ── Non-file-backed package returns null ─────────────────────────────────

    [Fact]
    public void TryOpenFreshEntry_MemoryBackedPackage_ReturnsNull()
    {
        // MemoryStream backing → _backing.Stream is NOT FileStream → returns null
        var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.CreateEntry("xl/workbook.xml");
            using Stream entryStream = entry.Open();
            using var w = new StreamWriter(entryStream, Encoding.UTF8, leaveOpen: true);
            w.Write("<workbook/>");
        }
        ms.Position = 0;

        using OpcPackage package = OpcPackage.Open(ms);
        Stream? result = package.TryOpenFreshEntry("xl/workbook.xml");
        Assert.Null(result);
    }

    private static void SetUnsupportedCompressionMethod(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        for (int i = 0; i <= bytes.Length - sizeof(uint); i++)
        {
            uint signature = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i));
            int methodOffset = signature switch
            {
                0x04034b50 => i + 8,
                0x02014b50 => i + 10,
                _ => -1,
            };

            if (methodOffset >= 0)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(methodOffset), 99);
            }
        }

        File.WriteAllBytes(path, bytes);
    }
}

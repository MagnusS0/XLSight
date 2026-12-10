using System.Buffers.Binary;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;

namespace DocSight.Tests.Package;

// Packages whose memory cost depends on their shape, not on their size. Each must fail with a limit error before the
// archive builds one object for each entry, and no shape may cost more than the limits allow.
public sealed class HostilePackageShapeTests
{
    private const string Hello = "Hello\n";

    private static byte[] WithEntries(int extraEntries, int nameLength = 8)
    {
        DocxBuilder builder = DocxBuilder.Standard();
        for (int i = 0; i < extraEntries; i++)
        {
            string name = "x/" + i.ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            builder.Add(nameLength > 8 ? name.PadRight(nameLength, 'n') : name, string.Empty);
        }

        return builder.ToBytes();
    }

    private static DocSightException AssertLimit(Action action)
    {
        DocSightException ex = Assert.Throws<DocSightException>(action);
        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
        return ex;
    }

    private sealed class NonSeekableStream(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override int Read(Span<byte> buffer) => inner.Read(buffer);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // A stream that never ends. Reading it to the end would exhaust memory.
    private sealed class EndlessStream : Stream
    {
        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            buffer.Clear();
            BytesRead += buffer.Length;
            return buffer.Length;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromResult(Read(buffer.Span));

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void Open_PackageWithMoreEntriesThanTheLimitFailsBeforeTheArchiveReadsTheDirectory()
    {
        byte[] bytes = WithEntries(5000);

        AssertLimit(() => DocxMarkdown.ConvertToString(new MemoryStream(bytes)));
    }

    [Fact]
    public void Open_PackageWithAnEntryCountAtTheLimitStillConverts()
    {
        var limits = new DocxLimits { MaxPackageEntries = 100 };
        byte[] atLimit = WithEntries(100 - 2);
        byte[] overLimit = WithEntries(100 - 1);

        Assert.Equal(Hello, DocxMarkdown.ConvertToString(new MemoryStream(atLimit), new DocxMarkdownOptions { Limits = limits }));
        AssertLimit(() => DocxMarkdown.ConvertToString(new MemoryStream(overLimit), new DocxMarkdownOptions { Limits = limits }));
    }

    [Fact]
    public void Open_PackageWithMoreEntriesThanTheLimitFailsForAFilePath()
    {
        string path = Path.Combine(Path.GetTempPath(), "docsight-entries-" + Guid.NewGuid().ToString("N") + ".docx");
        File.WriteAllBytes(path, WithEntries(5000));
        try
        {
            AssertLimit(() => DocxMarkdown.ConvertToString(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task OpenAsync_PackageWithMoreEntriesThanTheLimitFails()
    {
        byte[] bytes = WithEntries(5000);

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(async () => await DocxMarkdown.ConvertAsync(new MemoryStream(bytes), new MemoryStream(), null, TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public void Open_CentralDirectoryLargerThanTheLimitFailsWithFewEntries()
    {
        // 40 entries with 40000-byte names: a directory of 1.6 MB with only 42 entries.
        byte[] bytes = WithEntries(40, nameLength: 40000);

        AssertLimit(() => DocxMarkdown.ConvertToString(new MemoryStream(bytes)));
    }

    [Fact]
    public void Open_EndRecordThatUnderstatesTheEntryCountDoesNotHideALargeDirectory()
    {
        byte[] bytes = WithEntries(40, nameLength: 40000);
        int end = bytes.Length - 22;
        Assert.Equal(0x06054b50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(end)));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(end + 8), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(end + 10), 1);

        AssertLimit(() => DocxMarkdown.ConvertToString(new MemoryStream(bytes)));
    }

    [Fact]
    public void Open_Zip64EndRecordWithAMillionEntriesFails()
    {
        byte[] bytes = Zip64Package(entries: 1_000_000);

        AssertLimit(() => DocxMarkdown.ConvertToString(new MemoryStream(bytes)));
    }

    // Both directions of a disagreement between the guard and ZipArchive: the end record and the zip64 record state
    // different counts, and each reader picks the record by its own rule. The archive must open only what the guard approved.
    [Theory]
    [InlineData(ZipRecordRule.DiskNumberAsTrigger)]
    [InlineData(ZipRecordRule.DirectorySizeAsTrigger)]
    public void Open_Zip64RecordThatTheArchiveReadsAndTheEndRecordDisagreeOnEntriesIsHeldToTheLimit(ZipRecordRule rule)
    {
        byte[] bytes = Zip64Disagreement(WithEntries(5000), rule);

        AssertLimit(() => DocxMarkdown.ConvertToString(new MemoryStream(bytes)));
    }

    [Fact]
    public void Open_Zip64RecordPlacedAfterTheEndRecordIsHeldToTheLimit()
    {
        byte[] bytes = Zip64Disagreement(WithEntries(5000), ZipRecordRule.RecordAfterEndRecord);

        AssertLimit(() => DocxMarkdown.ConvertToString(new MemoryStream(bytes)));
    }

    public enum ZipRecordRule
    {
        // The archive reads the zip64 record when the disk number is 0xFFFF. The end record states one entry.
        DiskNumberAsTrigger,

        // The archive ignores the zip64 record unless the disk number, the offset or the count is at the maximum.
        // The directory size at the maximum is no trigger. The end record states 5000 entries, the zip64 record one.
        DirectorySizeAsTrigger,

        // The locator points to a zip64 record after the end record, inside the comment.
        RecordAfterEndRecord,
    }

    private static void ApplyRule(byte[] endRecord, ZipRecordRule rule)
    {
        switch (rule)
        {
            case ZipRecordRule.DiskNumberAsTrigger:
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(4), ushort.MaxValue);
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(6), ushort.MaxValue);
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(8), 1);
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(10), 1);
                break;
            case ZipRecordRule.DirectorySizeAsTrigger:
                BinaryPrimitives.WriteUInt32LittleEndian(endRecord.AsSpan(12), uint.MaxValue);
                break;
            case ZipRecordRule.RecordAfterEndRecord:
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(4), ushort.MaxValue);
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(6), ushort.MaxValue);
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(8), 1);
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(10), 1);
                BinaryPrimitives.WriteUInt16LittleEndian(endRecord.AsSpan(20), 56);
                break;
        }
    }

    private static byte[] Zip64Disagreement(byte[] docx, ZipRecordRule rule)
    {
        int end = docx.Length - 22;
        Assert.Equal(0x06054b50u, BinaryPrimitives.ReadUInt32LittleEndian(docx.AsSpan(end)));
        ushort entries = BinaryPrimitives.ReadUInt16LittleEndian(docx.AsSpan(end + 10));
        uint directoryOffset = BinaryPrimitives.ReadUInt32LittleEndian(docx.AsSpan(end + 16));

        bool afterEnd = rule == ZipRecordRule.RecordAfterEndRecord;
        ulong zip64Entries = rule == ZipRecordRule.DirectorySizeAsTrigger ? 1UL : entries;
        byte[] record = new byte[56];
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x06064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(4), 44);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(12), 45);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(14), 45);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(24), zip64Entries);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(32), zip64Entries);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(40), (ulong)end - directoryOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(48), directoryOffset);

        byte[] locator = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(locator, 0x07064b50);
        BinaryPrimitives.WriteUInt32LittleEndian(locator.AsSpan(16), 1);

        byte[] endRecord = docx.AsSpan(end, 22).ToArray();
        ApplyRule(endRecord, rule);

        using var result = new MemoryStream();
        result.Write(docx, 0, end);
        if (afterEnd)
        {
            // The locator sits before the end record, as the archive expects, and names the record in the comment.
            BinaryPrimitives.WriteUInt64LittleEndian(locator.AsSpan(8), (ulong)(end + 20 + 22));
            result.Write(locator);
            result.Write(endRecord);
            result.Write(record);
        }
        else
        {
            BinaryPrimitives.WriteUInt64LittleEndian(locator.AsSpan(8), (ulong)end);
            result.Write(record);
            result.Write(locator);
            result.Write(endRecord);
        }

        return result.ToArray();
    }

    [Fact]
    public void Open_EndRecordInsideACommentOrTruncatedDataIsLeftToTheArchive()
    {
        foreach (byte[] bytes in new[] { [], [0x50, 0x4b, 0x05, 0x06], new byte[100], Encoding.ASCII.GetBytes("PK\x05\x06 not a record") })
        {
            DocSightException ex = Assert.Throws<DocSightException>(() => DocxMarkdown.ConvertToString(new MemoryStream(bytes)));

            Assert.Equal(DocSightErrorKind.InvalidPackage, ex.Kind);
        }
    }

    [Fact]
    public void Open_GuardRestoresTheStreamPosition()
    {
        using var stream = new MemoryStream(WithEntries(3));
        stream.Position = 0;

        ZipDirectoryGuard.Check(stream, DocxLimits.Default);

        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public async Task ConvertAsync_NonSeekableStreamLargerThanTheCopyLimitFailsWithoutReadingItAll()
    {
        var limits = new DocxLimits { MaxBufferedInputBytes = 1024 * 1024 };
        using var endless = new EndlessStream();

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(async () =>
            await DocxMarkdown.ConvertAsync(endless, new MemoryStream(), new DocxMarkdownOptions { Limits = limits }, TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
        Assert.True(endless.BytesRead <= limits.MaxBufferedInputBytes + 81920, "the copy stopped after the limit, read " + endless.BytesRead);
    }

    [Fact]
    public async Task ConvertAsync_NonSeekableStreamWithinTheCopyLimitConverts()
    {
        byte[] docx = WithEntries(0);
        var limits = new DocxLimits { MaxBufferedInputBytes = docx.Length };
        using var input = new NonSeekableStream(new MemoryStream(docx));
        using var output = new MemoryStream();

        await DocxMarkdown.ConvertAsync(input, output, new DocxMarkdownOptions { Limits = limits }, TestContext.Current.CancellationToken);

        Assert.Equal(Hello, Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public async Task ConvertAsync_NonSeekableStreamOneByteOverTheCopyLimitFails()
    {
        byte[] docx = WithEntries(0);
        var limits = new DocxLimits { MaxBufferedInputBytes = docx.Length - 1 };
        using var input = new NonSeekableStream(new MemoryStream(docx));

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(async () =>
            await DocxMarkdown.ConvertAsync(input, new MemoryStream(), new DocxMarkdownOptions { Limits = limits }, TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    [Fact]
    public async Task ConvertAsync_NonSeekableStreamWithManyEntriesFailsOnTheEntryLimit()
    {
        byte[] docx = WithEntries(5000);
        using var input = new NonSeekableStream(new MemoryStream(docx));

        DocSightException ex = await Assert.ThrowsAsync<DocSightException>(async () => await DocxMarkdown.ConvertAsync(input, new MemoryStream(), null, TestContext.Current.CancellationToken));

        Assert.Equal(DocSightErrorKind.LimitExceeded, ex.Kind);
    }

    // A zip64 end record that states more entries than the limit, with the locator and the end record that point to it.
    private static byte[] Zip64Package(ulong entries)
    {
        byte[] bytes = new byte[56 + 20 + 22];
        Span<byte> record = bytes.AsSpan(0, 56);
        BinaryPrimitives.WriteUInt32LittleEndian(record, 0x06064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(record[4..], 44);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], 45);
        BinaryPrimitives.WriteUInt16LittleEndian(record[14..], 45);
        BinaryPrimitives.WriteUInt64LittleEndian(record[24..], entries);
        BinaryPrimitives.WriteUInt64LittleEndian(record[32..], entries);
        BinaryPrimitives.WriteUInt64LittleEndian(record[40..], entries * 46);

        Span<byte> locator = bytes.AsSpan(56, 20);
        BinaryPrimitives.WriteUInt32LittleEndian(locator, 0x07064b50);
        BinaryPrimitives.WriteUInt64LittleEndian(locator[8..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(locator[16..], 1);

        Span<byte> end = bytes.AsSpan(76, 22);
        BinaryPrimitives.WriteUInt32LittleEndian(end, 0x06054b50);
        BinaryPrimitives.WriteUInt16LittleEndian(end[8..], ushort.MaxValue);
        BinaryPrimitives.WriteUInt16LittleEndian(end[10..], ushort.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(end[12..], uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(end[16..], uint.MaxValue);
        return bytes;
    }
}

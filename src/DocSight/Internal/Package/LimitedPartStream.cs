using System.IO.Compression;

namespace DocSight.Internal.Package;

/// <summary>
/// A read-only stream over one part that enforces the part-size and inflate-ratio limits and
/// reports a damaged part as a <see cref="DocSightException"/>.
/// </summary>
/// <remarks>
/// <para>
/// The stream counts the bytes it returns, not the size the zip directory declares, because a
/// hostile archive can declare any size. A part fails with
/// <see cref="DocSightErrorKind.LimitExceeded"/> when the count passes the size limit, or when it
/// passes the ratio-check threshold and exceeds the compressed size multiplied by the ratio limit.
/// </para>
/// <para>
/// A stream can also share a byte budget with other streams. When the part has more bytes than the budget, the stream ends at the budget
/// and sets <see cref="BudgetEnded"/>. That end is not an error, so the reader can keep what it has read (MD-LIM-08).
/// </para>
/// <para>
/// The stream owns the inner stream. It does not support seeking.
/// </para>
/// </remarks>
internal sealed class LimitedPartStream : Stream
{
    private readonly Stream _inner;
    private readonly long _maxBytes;
    private readonly long _ratioThreshold;
    private readonly long _maxRatioBytes;
    private readonly long _budget;
    private long _count;
    private bool _budgetEnded;

    /// <summary>Creates a stream over <paramref name="inner"/> with the limits that apply to <paramref name="entry"/>.</summary>
    /// <param name="inner">The inflating stream of the entry.</param>
    /// <param name="entry">The entry. Its compressed size sets the inflate-ratio limit.</param>
    /// <param name="maxBytes">The most inflated bytes the part may have.</param>
    /// <param name="limits">The ratio settings.</param>
    /// <param name="budgetBytes">The bytes that the stream may still return for a shared budget. The stream ends there without an error (MD-LIM-08).</param>
    public LimitedPartStream(Stream inner, ZipArchiveEntry entry, long maxBytes, DocxLimits limits, long budgetBytes = long.MaxValue)
    {
        _inner = inner;
        _maxBytes = maxBytes;
        _budget = budgetBytes;
        _ratioThreshold = limits.RatioCheckThresholdBytes;
        _maxRatioBytes = entry.CompressedLength * limits.MaxInflateRatio;
    }

    public long BytesRead => _count;

    /// <summary>Gets a value indicating whether the stream ended at the budget while the part had more bytes.</summary>
    public bool BudgetEnded => _budgetEnded;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        if (_budgetEnded)
        {
            return 0;
        }

        int read;
        try
        {
            read = _inner.Read(buffer[..ReadSize(buffer.Length)]);
        }
        catch (InvalidDataException ex)
        {
            throw new DocSightException(
                DocSightErrorKind.InvalidPackage,
                "A part of the package is damaged and cannot be decompressed.",
                ex);
        }

        _count += read;
        if (_count > _maxBytes)
        {
            throw new DocSightException(
                DocSightErrorKind.LimitExceeded,
                $"A part of the package is larger than the limit of {_maxBytes} bytes.");
        }

        if (_count > _ratioThreshold && _count > _maxRatioBytes)
        {
            throw new DocSightException(
                DocSightErrorKind.LimitExceeded,
                "A part of the package inflates by more than the allowed ratio of its compressed size.");
        }

        if (_count > _budget)
        {
            // The part has more bytes than the shared budget allows. The stream ends here: this is not an error (MD-LIM-08).
            int beyond = (int)(_count - _budget);
            _count = _budget;
            _budgetEnded = true;
            return read - beyond;
        }

        return read;
    }

    // A read stops one byte after the nearest boundary (part size, inflate ratio or budget), so the check that follows sees the earliest boundary
    // that the read crossed, and bytes beyond it are never inflated.
    private int ReadSize(int requested)
    {
        long boundary = Math.Min(Math.Min(_maxBytes, Math.Max(_ratioThreshold, _maxRatioBytes)), _budget);
        long room = Math.Max(0, boundary - _count);
        return room < requested ? (int)room + 1 : requested;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

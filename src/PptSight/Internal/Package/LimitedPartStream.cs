using System.IO.Compression;

namespace PptSight.Internal.Package;

/// <summary>
/// A read-only stream over one part that enforces the part-size and inflate-ratio limits, charges the
/// inflate budget of the operation, and reports a damaged part as a <see cref="PptSightException"/>.
/// </summary>
/// <remarks>
/// <para>
/// The stream counts the bytes it returns, not the size the zip directory declares, because a
/// hostile archive can declare any size. A part fails with
/// <see cref="PptSightErrorKind.LimitExceeded"/> when the count passes the size limit, or when it
/// passes the ratio-check threshold and exceeds the compressed size multiplied by the ratio limit.
/// </para>
/// <para>The stream owns the inner stream. It does not support seeking.</para>
/// </remarks>
internal sealed class LimitedPartStream : Stream
{
    private readonly Stream _inner;
    private readonly long _maxBytes;
    private readonly long _ratioThreshold;
    private readonly long _maxRatioBytes;
    private readonly InflateBudget? _budget;
    private long _count;

    /// <summary>Creates a stream over <paramref name="inner"/> with the limits that apply to <paramref name="entry"/>.</summary>
    /// <param name="inner">The inflating stream of the entry.</param>
    /// <param name="entry">The entry. Its compressed size sets the inflate-ratio limit.</param>
    /// <param name="maxBytes">The most inflated bytes the part may have.</param>
    /// <param name="limits">The ratio settings.</param>
    /// <param name="budget">The inflate budget that the part charges, or <see langword="null"/> for none.</param>
    public LimitedPartStream(Stream inner, ZipArchiveEntry entry, long maxBytes, PptxLimits limits, InflateBudget? budget = null)
    {
        _inner = inner;
        _maxBytes = maxBytes;
        _budget = budget;
        _ratioThreshold = limits.RatioCheckThresholdBytes;
        _maxRatioBytes = entry.CompressedLength * limits.MaxInflateRatio;
    }

    /// <summary>Gets the number of bytes that the stream returned.</summary>
    public long BytesRead => _count;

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
        int read;
        try
        {
            read = _inner.Read(buffer[..ReadSize(buffer.Length)]);
        }
        catch (InvalidDataException ex)
        {
            throw new PptSightException(
                PptSightErrorKind.InvalidPackage,
                "A part of the package is damaged and cannot be decompressed.",
                ex);
        }

        _count += read;
        if (_count > _maxBytes)
        {
            throw new PptSightException(
                PptSightErrorKind.LimitExceeded,
                $"A part of the package is larger than the limit of {_maxBytes} bytes.");
        }

        if (_count > _ratioThreshold && _count > _maxRatioBytes)
        {
            throw new PptSightException(
                PptSightErrorKind.LimitExceeded,
                "A part of the package inflates by more than the allowed ratio of its compressed size.");
        }

        _budget?.Charge(read);
        return read;
    }

    // A read stops one byte after the nearest boundary (part size or inflate ratio), so the check that follows sees the earliest
    // boundary that the read crossed, and bytes beyond it are never inflated.
    private int ReadSize(int requested)
    {
        long boundary = Math.Min(_maxBytes, Math.Max(_ratioThreshold, _maxRatioBytes));
        if (_budget is not null)
        {
            boundary = Math.Min(boundary, _count + _budget.Remaining);
        }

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

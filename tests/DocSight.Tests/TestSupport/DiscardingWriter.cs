using System.Buffers;

namespace DocSight.Tests.TestSupport;

/// <summary>An output sink that keeps nothing, so a test can convert a large output without holding it.</summary>
internal sealed class DiscardingWriter : IBufferWriter<byte>
{
    private readonly byte[] _buffer = new byte[1 << 20];

    /// <summary>Gets the number of bytes written.</summary>
    public long BytesWritten { get; private set; }

    public void Advance(int count) => BytesWritten += count;

    public Memory<byte> GetMemory(int sizeHint = 0) => _buffer;

    public Span<byte> GetSpan(int sizeHint = 0) => _buffer;
}

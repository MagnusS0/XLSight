using System.Buffers;

namespace DocSight.Benchmarks;

/// <summary>A buffer writer that keeps nothing: it hands out one reusable buffer and counts the bytes written.</summary>
public sealed class DiscardingBufferWriter : IBufferWriter<byte>
{
    private readonly byte[] _buffer = new byte[64 * 1024];

    public long Written { get; private set; }

    public void Advance(int count) => Written += count;

    public Memory<byte> GetMemory(int sizeHint = 0) => _buffer;

    public Span<byte> GetSpan(int sizeHint = 0) => _buffer;
}

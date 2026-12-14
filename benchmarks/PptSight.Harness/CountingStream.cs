namespace PptSight.Harness;

/// <summary>An output stream that keeps nothing: it counts the bytes and notes whether one of them is not whitespace.</summary>
internal sealed class CountingStream : Stream
{
    public long Count { get; private set; }

    public bool NonWhitespace { get; private set; }

    public void Reset()
    {
        Count = 0;
        NonWhitespace = false;
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Count += buffer.Length;
        if (!NonWhitespace)
        {
            NonWhitespace = buffer.IndexOfAnyExceptInRange((byte)0, (byte)32) >= 0;
        }
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => Count;

    public override long Position { get => Count; set => throw new NotSupportedException(); }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}

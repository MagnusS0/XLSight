namespace PptSight.Internal.Package;

/// <summary>
/// A read-only, seekable stream over a <see cref="FileStream"/> that knows its length from the start. <see cref="FileStream.Length"/> asks the file
/// system each time, and <see cref="System.IO.Compression.ZipArchive"/> asks for the length every time that it opens an entry.
/// </summary>
/// <remarks>The stream does not own the inner stream. It gives the length that the file had when the stream was created.</remarks>
internal sealed class FixedLengthStream(Stream inner) : Stream
{
    private readonly long _length = inner.Length;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    public override int Read(Span<byte> buffer) => inner.Read(buffer);

    public override int ReadByte() => inner.ReadByte();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        inner.ReadAsync(buffer, offset, count, cancellationToken);

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        inner.ReadAsync(buffer, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

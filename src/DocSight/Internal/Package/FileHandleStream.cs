using Microsoft.Win32.SafeHandles;

namespace DocSight.Internal.Package;

/// <summary>
/// A read-only, seekable view of a file that reads with positional reads (<see cref="RandomAccess"/>). It keeps its own position and never moves
/// the position of the handle, so several views can read one handle at the same time, also while a <see cref="FileStream"/> reads it.
/// </summary>
/// <remarks>The view does not own the handle. Its length is the length of the file when the view was created.</remarks>
internal sealed class FileHandleStream : Stream
{
    private readonly SafeFileHandle _handle;
    private readonly long _length;
    private long _position;

    public FileHandleStream(SafeFileHandle handle)
    {
        _handle = handle;
        _length = RandomAccess.GetLength(handle);
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        if (_position >= _length || buffer.IsEmpty)
        {
            return 0;
        }

        int read = RandomAccess.Read(_handle, buffer[..(int)Math.Min(buffer.Length, _length - _position)], _position);
        _position += read;
        return read;
    }

    // The ValueTask of an async method without pooling wraps a Task, which AsTask returns without a second allocation.
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_position >= _length || buffer.IsEmpty)
        {
            return 0;
        }

        int read = await RandomAccess.ReadAsync(_handle, buffer[..(int)Math.Min(buffer.Length, _length - _position)], _position, cancellationToken)
            .ConfigureAwait(false);
        _position += read;
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };

        // The Stream contract: a seek before the start is an IOException. A zip directory that points before the start, as in a file that was
        // cut short after the document opened, gets here.
        if (position < 0)
        {
            throw new IOException("An attempt was made to move the position before the beginning of the stream.");
        }

        _position = position;
        return position;
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

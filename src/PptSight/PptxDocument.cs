using System.Buffers;
using System.Text;
using PptSight.Internal;
using PptSight.Internal.Package;
using PptSight.Internal.Slides;
using Sight.Common.Markdown;

namespace PptSight;

/// <summary>
/// An open PowerPoint presentation (.pptx). It converts the presentation to Markdown in one streaming pass.
/// </summary>
/// <remarks>
/// <para>
/// The Markdown follows the
/// <see href="https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md">PptSight Markdown output contract</see>.
/// A conversion reads each slide part once and writes the output as it goes. Fixed buffers bound its memory use, so it does not grow
/// with the size of a slide. <see cref="ConvertToString"/> also holds the whole output. Each call takes its own
/// <see cref="PptxMarkdownOptions"/>, so one presentation can be converted with different options.
/// </para>
/// <para>
/// Opening reads the zip directory, the presentation part and its relationships. It checks that the main part is a PresentationML
/// presentation, and it reads the slide list, the sections and the number of the first slide. A package with more than 4096 zip
/// entries or more than 1000 slides fails at open with <see cref="PptSightErrorKind.LimitExceeded"/>. The slide parts are read by
/// the conversions, not by the open.
/// </para>
/// <para>
/// Errors: a presentation that PptSight cannot read throws <see cref="PptSightException"/>. A defect in PptSight is also reported as a
/// <see cref="PptSightException"/>, with the kind <see cref="PptSightErrorKind.InternalError"/> and the original exception as the inner
/// exception, by every conversion member; the open members are the exception, as their failures come from the file or the stream before
/// PptSight reads a part. Argument errors, misuse (<see cref="ObjectDisposedException"/> and <see cref="InvalidOperationException"/>),
/// I/O errors, exceptions of the caller's stream or writer, and cancellation keep their own types. Output that a conversion completed
/// before an error is valid Markdown that ends at a block boundary. The members that write to a stream or a buffer writer keep it: they
/// write it before they rethrow, and a failure of that last write leaves the original error. <see cref="ConvertToString"/> throws and
/// returns no partial output.
/// </para>
/// <para>
/// Concurrency depends on the stream behind the presentation. A presentation is file-backed when it reads a seekable stream whose type is
/// exactly <see cref="FileStream"/>: this is true for <see cref="Open(string)"/> and <see cref="OpenAsync(string, CancellationToken)"/>, and
/// for the stream overloads when you pass such a stream. A file-backed presentation allows several conversions at once: each reads through
/// its own zip archive, with positional reads of the same file handle. It never opens the file again by its path. A subclass of
/// <see cref="FileStream"/>, and any other stream, makes the presentation stream-backed. A stream-backed presentation runs one conversion
/// at a time: starting another while one runs throws <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// Lifetime: a presentation opened from a path holds one file handle, opened with <see cref="FileShare.Read"/>. On Windows that blocks
/// writers and deletes of the file until the presentation is disposed. On Linux a replace by rename leaves the presentation reading the
/// old file. A file-backed presentation detects two changes of its file and reports them with <see cref="IOException"/>: a length that
/// differs from the length at open, which every operation checks when it starts, and a zip directory that differs from the one read at
/// open, which an operation checks when it opens a new archive. A presentation opened with <see cref="OpenAsync(Stream, CancellationToken)"/>
/// from a stream that cannot seek holds a copy of up to 64 MiB until it is disposed. Open a presentation per request rather than keeping one
/// open for each idle user.
/// </para>
/// <para>
/// The presentation disposes a stream that it opened itself and leaves a caller's stream open. Keep a caller's stream open until the
/// presentation is disposed. <see cref="Dispose"/> does not wait for operations that run on other threads. Those operations then fail with
/// <see cref="ObjectDisposedException"/>, or complete when they read a caller's stream that is still open. Dispose the presentation after
/// its operations end.
/// </para>
/// </remarks>
public sealed partial class PptxDocument : IDisposable, IAsyncDisposable
{
    private const string DisposedDuringOperation = "The PptxDocument was disposed while the operation ran.";

    private readonly PptxPackage _package;
    private readonly ArchivePool _archives;
    private int _disposed;

    private PptxDocument(PptxPackage package)
    {
        _package = package;
        _archives = new ArchivePool(package);
    }

    private bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Opens the presentation in a file.</summary>
    /// <param name="path">The path of a .pptx, .pptm, .potx, .potm, .ppsx or .ppsm file.</param>
    /// <returns>The open presentation. Dispose it to close the file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="PptSightException">The file is not a readable PowerPoint presentation. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static PptxDocument Open(string path) => Open(path, limits: null);

    /// <summary>Opens the presentation in a seekable stream.</summary>
    /// <param name="stream">A seekable stream with the .pptx bytes. The presentation leaves it open.</param>
    /// <returns>The open presentation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="stream"/> is not seekable. Use <see cref="OpenAsync(Stream, CancellationToken)"/>.</exception>
    /// <exception cref="PptSightException">The stream is not a readable PowerPoint presentation. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException"><paramref name="stream"/> cannot be read.</exception>
    public static PptxDocument Open(Stream stream) => Open(stream, limits: null);

    /// <summary>Opens the presentation in a file, asynchronously.</summary>
    /// <param name="path">The path of a .pptx, .pptm, .potx, .potm, .ppsx or .ppsm file.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the asynchronous read of the end record of the zip directory. The entries of the directory are then read
    /// synchronously, and so are the presentation part and its relationships; the token does not interrupt those steps.
    /// </param>
    /// <returns>The open presentation. Dispose it to close the file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="PptSightException">The file is not a readable PowerPoint presentation. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<PptxDocument> OpenAsync(string path, CancellationToken cancellationToken = default) =>
        OpenAsync(path, limits: null, cancellationToken);

    /// <summary>Opens the presentation in a stream, asynchronously.</summary>
    /// <param name="stream">
    /// The .pptx bytes. A stream that cannot seek is copied into memory first, up to 64 MiB. The presentation leaves the stream open.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that cancels the copy of a stream that cannot seek and the asynchronous read of the end record of the zip directory. The
    /// entries of the directory are then read synchronously, and so are the presentation part and its relationships; the token does not
    /// interrupt those steps.
    /// </param>
    /// <returns>The open presentation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="PptSightException">
    /// The stream is not a readable PowerPoint presentation. A stream that cannot seek and is larger than 64 MiB fails with
    /// <see cref="PptSightErrorKind.LimitExceeded"/>.
    /// </exception>
    /// <exception cref="IOException"><paramref name="stream"/> cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static Task<PptxDocument> OpenAsync(Stream stream, CancellationToken cancellationToken = default) =>
        OpenAsync(stream, limits: null, cancellationToken);

    internal static PptxDocument Open(string path, PptxLimits? limits) => new(PptxPackage.Open(path, limits));

    internal static PptxDocument Open(Stream stream, PptxLimits? limits) => new(PptxPackage.Open(stream, limits));

    internal static async Task<PptxDocument> OpenAsync(string path, PptxLimits? limits, CancellationToken cancellationToken) =>
        new(await PptxPackage.OpenAsync(path, limits, cancellationToken).ConfigureAwait(false));

    internal static async Task<PptxDocument> OpenAsync(Stream stream, PptxLimits? limits, CancellationToken cancellationToken) =>
        new(await PptxPackage.OpenAsync(stream, limits, cancellationToken).ConfigureAwait(false));

    /// <summary>Converts the presentation and writes the Markdown to a buffer writer.</summary>
    /// <param name="output">The writer that receives the UTF-8 Markdown.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The slide and byte counts, and whether <see cref="PptxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <remarks>If the conversion fails, the output that PptSight completed before the error stays in <paramref name="output"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="PptSightException">The presentation cannot be read. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed presentation changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The presentation is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    public PptxMarkdownResult ConvertToMarkdown(IBufferWriter<byte> output, PptxMarkdownOptions? options = null) =>
        ConvertCore(output, options, CancellationToken.None);

    /// <summary>Converts the presentation and writes the Markdown to a stream.</summary>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The slide and byte counts, and whether <see cref="PptxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <remarks>If the conversion fails, the output that PptSight completed before the error stays in <paramref name="output"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="PptSightException">The presentation cannot be read. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException">
    /// The package cannot be read, <paramref name="output"/> cannot be written, or the file of a file-backed presentation changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The presentation is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    public PptxMarkdownResult ConvertToMarkdown(Stream output, PptxMarkdownOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        options ??= PptxMarkdownOptions.Default;
        using ArchiveLease lease = Rent();
        using PptxConversion conversion = OpenConversion(lease.Package, options);
        using var buffer = new PooledByteBufferWriter();
        ConversionStatus status;
        do
        {
            try
            {
                status = Pump(conversion, buffer, CancellationToken.None);
            }
            catch
            {
                WritePartial(output, buffer.WrittenSpan);
                throw;
            }

            output.Write(buffer.WrittenSpan);
            buffer.Clear();
        }
        while (status == ConversionStatus.MoreOutput);

        return conversion.Result;
    }

    /// <summary>Converts the presentation and writes the Markdown to a stream, asynchronously.</summary>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the conversion. PptSight checks it before the conversion, before each slide, and before each chunk of output,
    /// and passes it to the writes to <paramref name="output"/>. It does not interrupt the synchronous read of one slide part.
    /// </param>
    /// <returns>The slide and byte counts, and whether <see cref="PptxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <remarks>
    /// Reading the slide parts is synchronous. The method is asynchronous when it writes the output, and when it reads the end record of
    /// the zip directory of a new archive for a conversion that runs beside another operation. If the conversion fails, the output that
    /// PptSight completed before the error stays in <paramref name="output"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="PptSightException">The presentation cannot be read. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException">
    /// The package cannot be read, <paramref name="output"/> cannot be written, or the file of a file-backed presentation changed after it was opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">The presentation is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public async ValueTask<PptxMarkdownResult> ConvertToMarkdownAsync(
        Stream output,
        PptxMarkdownOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        options ??= PptxMarkdownOptions.Default;
        cancellationToken.ThrowIfCancellationRequested();
        using ArchiveLease lease = await RentAsync(cancellationToken).ConfigureAwait(false);
        using PptxConversion conversion = OpenConversion(lease.Package, options);
        using var buffer = new PooledByteBufferWriter();
        ConversionStatus status;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                status = Pump(conversion, buffer, cancellationToken);
            }
            catch
            {
                await WritePartialAsync(output, buffer.WrittenMemory).ConfigureAwait(false);
                throw;
            }

            await output.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
            buffer.Clear();
        }
        while (status == ConversionStatus.MoreOutput);

        return conversion.Result;
    }

    /// <summary>Converts the presentation and returns the Markdown as a string.</summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>
    /// The Markdown. The method holds the whole output, so it uses memory in proportion to it. Use
    /// <see cref="ConvertToMarkdown(Stream, PptxMarkdownOptions?)"/> when you also need the <see cref="PptxMarkdownResult"/>, such as
    /// whether the output was truncated.
    /// </returns>
    /// <exception cref="PptSightException">The presentation cannot be read. See <see cref="PptSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The package cannot be read, or the file of a file-backed presentation changed after it was opened.</exception>
    /// <exception cref="InvalidOperationException">The presentation is stream-backed and another operation on it is running.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed, or was disposed while the operation ran.</exception>
    public string ConvertToString(PptxMarkdownOptions? options = null)
    {
        using var buffer = new PooledByteBufferWriter();
        ConvertToMarkdown(buffer, options);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Closes the presentation. It disposes the stream that it opened for a path, and leaves a caller's stream open.</summary>
    /// <remarks>
    /// A second call does nothing. The method does not wait for operations that run on other threads. They then fail with
    /// <see cref="ObjectDisposedException"/>, or complete when they read a caller's stream that is still open.
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _archives.Dispose();
        _package.Dispose();
    }

    /// <summary>Closes the presentation asynchronously. It disposes the stream that it opened for a path, and leaves a caller's stream open.</summary>
    /// <returns>A task that completes when the presentation is closed.</returns>
    /// <remarks>
    /// A second call does nothing. The method does not wait for operations that run on other threads. They then fail with
    /// <see cref="ObjectDisposedException"/>, or complete when they read a caller's stream that is still open.
    /// </remarks>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _archives.Dispose();
        await _package.DisposeAsync().ConfigureAwait(false);
    }

    private PptxMarkdownResult ConvertCore(IBufferWriter<byte> output, PptxMarkdownOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        options ??= PptxMarkdownOptions.Default;
        using ArchiveLease lease = Rent();
        using PptxConversion conversion = OpenConversion(lease.Package, options);
        while (Pump(conversion, output, cancellationToken) == ConversionStatus.MoreOutput)
        {
        }

        return conversion.Result;
    }

    // A read of the package that fails after Dispose failed because of it: the archive or the stream it read was disposed under it. Such a
    // failure is reported as ObjectDisposedException, whatever form it took. On a file-backed presentation whose file changed length after it
    // opened, a PptSightException comes from the changed bytes, so it is reported as the IOException of a changed file. Cancellation passes
    // through. Only reads of the package are translated, never a write to the caller's output, so its exceptions keep their type.
    private bool IsTranslated(Exception exception) =>
        exception is not OperationCanceledException
        && (IsDisposed ? exception is not ObjectDisposedException : exception is PptSightException && _archives.FileChanged());

    private PptxConversion OpenConversion(PptxPackage package, PptxMarkdownOptions options)
    {
        try
        {
            return PptxConversion.Open(package, options);
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, "converted the presentation");
        }
    }

    // The exception that the caller's writer threw passes through Pump unchanged, and is not translated here.
    private ConversionStatus Pump(PptxConversion conversion, IBufferWriter<byte> output, CancellationToken cancellationToken)
    {
        try
        {
            return conversion.Pump(output, cancellationToken);
        }
        catch (Exception ex) when (!ReferenceEquals(ex, conversion.SinkFailure) && IsTranslated(ex))
        {
            throw Translate(ex);
        }
    }

    private Exception Translate(Exception exception) =>
        IsDisposed
            ? new ObjectDisposedException(DisposedDuringOperation, exception)
            : ArchivePool.Changed(exception);

    // The units that the conversion completed before an error are valid Markdown, so the caller keeps them. A failed write must not hide the
    // error of the conversion, so it is ignored.
    private static void WritePartial(Stream output, ReadOnlySpan<byte> completed)
    {
        try
        {
            output.Write(completed);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Best effort: the caller gets the original error.
        }
    }

    private static async ValueTask WritePartialAsync(Stream output, ReadOnlyMemory<byte> completed)
    {
        try
        {
            // The token may be the one that canceled the conversion, so the completed output is written without it.
            await output.WriteAsync(completed, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Best effort: the caller gets the original error.
        }
    }

    // Lends the archive for one operation. A stream-backed presentation that runs another operation throws InvalidOperationException, which
    // passes through as misuse.
    private ArchiveLease Rent()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        try
        {
            return _archives.Rent();
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (ex is not InvalidOperationException && Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, "opened the package");
        }
    }

    private async ValueTask<ArchiveLease> RentAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        try
        {
            return await _archives.RentAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsTranslated(ex))
        {
            throw Translate(ex);
        }
        catch (Exception ex) when (ex is not InvalidOperationException && Defects.IsDefect(ex, null))
        {
            throw Defects.Wrap(ex, "opened the package");
        }
    }
}

using System.Buffers;
using System.Text;
using DocSight.Internal.Conversion;
using DocSight.Internal.Markdown;
using DocSight.Internal.Package;

namespace DocSight;

/// <summary>Converts Word (.docx) documents to Markdown in one streaming pass.</summary>
/// <remarks>
/// <para>
/// The Markdown follows the
/// <see href="https://github.com/MagnusS0/XLSight/blob/master/docs/docsight-markdown.md">DocSight Markdown output contract</see>.
/// The converter reads the main document part once and writes the output as it goes. Fixed buffers bound
/// its memory use, so it does not grow with the size of the document. The overloads that return a string
/// also hold the whole output.
/// </para>
/// <para>
/// Input must be seekable for the synchronous overloads, because a zip archive is read from its end. The
/// asynchronous overloads copy a stream that is not seekable into memory first. Reading the document parts
/// is synchronous in every overload. The asynchronous overloads are asynchronous for that copy, for reading
/// the zip directory, and for writing the output.
/// </para>
/// <para>
/// Every overload throws <see cref="DocSightException"/> for a document it cannot read. A defect in the
/// converter is also reported as a <see cref="DocSightException"/>, with the kind
/// <see cref="DocSightErrorKind.InternalError"/> and the original exception as the inner exception. Argument
/// errors, I/O errors on the caller's streams, exceptions of the caller's writer and cancellation keep their
/// own types. Output that the converter completed before the error is valid Markdown that ends at a block
/// boundary. The overloads that write to a stream or a buffer writer keep it: they write it before they
/// rethrow. The overloads that return a string throw and return no partial output.
/// The methods are thread safe: they share no state.
/// </para>
/// <para>
/// The asynchronous overloads copy an input stream that cannot seek into memory, up to 64 MiB. A larger
/// stream fails with <see cref="DocSightErrorKind.LimitExceeded"/>. A package with more than 4096 zip
/// entries fails the same way, before DocSight reads any part.
/// </para>
/// </remarks>
public static class DocxMarkdown
{
    /// <summary>Converts the document in a file and writes the Markdown to a buffer writer.</summary>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <param name="output">The writer that receives the UTF-8 Markdown.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static DocxMarkdownResult Convert(string path, IBufferWriter<byte> output, DocxMarkdownOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(output);
        options ??= DocxMarkdownOptions.Default;
        return Run(DocxPackage.Open(path, options.Limits), output, options);
    }

    /// <summary>Converts a document in a stream and writes the Markdown to a buffer writer.</summary>
    /// <param name="input">A seekable stream with the .docx bytes. The method leaves it open.</param>
    /// <param name="output">The writer that receives the UTF-8 Markdown.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="input"/> is not seekable. Use <see cref="ConvertAsync(Stream, Stream, DocxMarkdownOptions?, CancellationToken)"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException"><paramref name="input"/> cannot be read.</exception>
    public static DocxMarkdownResult Convert(Stream input, IBufferWriter<byte> output, DocxMarkdownOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        options ??= DocxMarkdownOptions.Default;
        return Run(DocxPackage.Open(input, options.Limits), output, options);
    }

    /// <summary>Converts the document in a file and writes the Markdown to a stream.</summary>
    /// <remarks>If the conversion fails, the output that DocSight completed before the error stays in <paramref name="output"/>.</remarks>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read or the stream cannot be written.</exception>
    public static DocxMarkdownResult Convert(string path, Stream output, DocxMarkdownOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(output);
        options ??= DocxMarkdownOptions.Default;
        return Run(DocxPackage.Open(path, options.Limits), output, options);
    }

    /// <summary>Converts a document in a stream and writes the Markdown to another stream.</summary>
    /// <remarks>If the conversion fails, the output that DocSight completed before the error stays in <paramref name="output"/>.</remarks>
    /// <param name="input">A seekable stream with the .docx bytes. The method leaves it open.</param>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="input"/> is not seekable. Use <see cref="ConvertAsync(Stream, Stream, DocxMarkdownOptions?, CancellationToken)"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">A stream cannot be read or written.</exception>
    public static DocxMarkdownResult Convert(Stream input, Stream output, DocxMarkdownOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        options ??= DocxMarkdownOptions.Default;
        return Run(DocxPackage.Open(input, options.Limits), output, options);
    }

    /// <summary>Converts the document in a file and returns the Markdown as a string.</summary>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The Markdown. The method holds the whole output, so it uses memory in proportion to it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static string ConvertToString(string path, DocxMarkdownOptions? options = null)
    {
        using var buffer = new PooledByteBufferWriter();
        Convert(path, buffer, options);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Converts a document in a stream and returns the Markdown as a string.</summary>
    /// <param name="input">A seekable stream with the .docx bytes. The method leaves it open.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The Markdown. The method holds the whole output, so it uses memory in proportion to it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="input"/> is not seekable.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException"><paramref name="input"/> cannot be read.</exception>
    public static string ConvertToString(Stream input, DocxMarkdownOptions? options = null)
    {
        using var buffer = new PooledByteBufferWriter();
        Convert(input, buffer, options);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Converts a document in a stream and writes the Markdown to another stream, asynchronously.</summary>
    /// <remarks>
    /// Reading the document parts is synchronous. The method is asynchronous only when it copies an input that cannot seek, when it
    /// reads the zip directory, and when it writes the output.
    /// If the conversion fails, the output that DocSight completed before the error stays in <paramref name="output"/>.
    /// </remarks>
    /// <param name="input">The .docx bytes. A stream that is not seekable is copied into memory. The method leaves it open.</param>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the conversion. It stops the copy of an input that cannot seek, the read of the zip directory, and the writes
    /// to <paramref name="output"/>. During the conversion, DocSight checks it before each chunk of output. It does not interrupt the
    /// synchronous read of a part between two checks, and it is not checked while DocSight reads the styles, numbering and notes parts
    /// before the body.
    /// </param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>. A stream that cannot seek and is larger than 64 MiB fails with <see cref="DocSightErrorKind.LimitExceeded"/>.</exception>
    /// <exception cref="IOException">A stream cannot be read or written.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static async Task<DocxMarkdownResult> ConvertAsync(
        Stream input,
        Stream output,
        DocxMarkdownOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        options ??= DocxMarkdownOptions.Default;
        DocxPackage package = await DocxPackage.OpenAsync(input, options.Limits, cancellationToken).ConfigureAwait(false);
        return await RunAsync(package, output, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Converts the document in a file and writes the Markdown to a stream, asynchronously.</summary>
    /// <remarks>
    /// Reading the document parts is synchronous. The method is asynchronous only when it reads the zip directory and when it writes
    /// the output. If the conversion fails, the output that DocSight completed before the error stays in <paramref name="output"/>.
    /// </remarks>
    /// <param name="path">The path of a .docx, .docm or .dotx file.</param>
    /// <param name="output">The stream that receives the UTF-8 Markdown. The method leaves it open and does not flush it.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the conversion. It stops the read of the zip directory and the writes to <paramref name="output"/>. During
    /// the conversion, DocSight checks it before each chunk of output. It does not interrupt the synchronous read of a part between two
    /// checks, and it is not checked while DocSight reads the styles, numbering and notes parts before the body.
    /// </param>
    /// <returns>The bytes written, the block count, and whether <see cref="DocxMarkdownOptions.MaxOutputBytes"/> truncated the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="DocSightException">The document cannot be read. See <see cref="DocSightException.Kind"/>.</exception>
    /// <exception cref="IOException">The file cannot be read or the stream cannot be written.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static async Task<DocxMarkdownResult> ConvertAsync(
        string path,
        Stream output,
        DocxMarkdownOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(output);
        options ??= DocxMarkdownOptions.Default;
        DocxPackage package = await DocxPackage.OpenAsync(path, options.Limits, cancellationToken).ConfigureAwait(false);
        return await RunAsync(package, output, options, cancellationToken).ConfigureAwait(false);
    }

    private static DocxMarkdownResult Run(DocxPackage package, Stream output, DocxMarkdownOptions options)
    {
        using DocxConversion conversion = DocxConversion.Open(package, options);
        using var buffer = new PooledByteBufferWriter();
        ConversionStatus status;
        do
        {
            try
            {
                status = conversion.Pump(buffer);
            }
            catch
            {
                // The units that the conversion completed before the error are valid Markdown, so the caller keeps them.
                output.Write(buffer.WrittenSpan);
                throw;
            }

            output.Write(buffer.WrittenSpan);
            buffer.Clear();
        }
        while (status == ConversionStatus.MoreOutput);

        return conversion.Result;
    }

    private static DocxMarkdownResult Run(DocxPackage package, IBufferWriter<byte> output, DocxMarkdownOptions options)
    {
        using DocxConversion conversion = DocxConversion.Open(package, options);
        while (conversion.Pump(output) == ConversionStatus.MoreOutput)
        {
        }

        return conversion.Result;
    }

    private static async Task<DocxMarkdownResult> RunAsync(
        DocxPackage package,
        Stream output,
        DocxMarkdownOptions options,
        CancellationToken cancellationToken)
    {
        using DocxConversion conversion = DocxConversion.Open(package, options);
        using var buffer = new PooledByteBufferWriter();
        ConversionStatus status;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                status = conversion.Pump(buffer);
            }
            catch
            {
                // The units that the conversion completed before the error are valid Markdown, so the caller keeps them.
                await output.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
                throw;
            }

            await output.WriteAsync(buffer.WrittenMemory, cancellationToken).ConfigureAwait(false);
            buffer.Clear();
        }
        while (status == ConversionStatus.MoreOutput);

        return conversion.Result;
    }
}

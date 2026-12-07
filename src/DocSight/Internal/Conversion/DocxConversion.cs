using System.Buffers;
using DocSight.Internal.Markdown;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;

namespace DocSight.Internal.Conversion;

/// <summary>
/// One conversion of a Word document to Markdown. The object owns the package, the part reader and
/// every pooled array of the conversion, and writes output in steps so that a caller can write or
/// flush between them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Pump"/> reads the document until it has committed at least
/// <see cref="DocxLimits.OutputFlushBytes"/> bytes since the call began, or the document ends. It
/// returns only between flush units, because each unit reaches the output whole (MD-DOC-06).
/// A synchronous caller loops until the status is not <see cref="ConversionStatus.MoreOutput"/>. An
/// asynchronous caller awaits a flush between the calls. Reading the input stays synchronous.
/// </para>
/// <para>The conversion is not thread safe. The conversion disposes the package it was given.</para>
/// </remarks>
internal sealed class DocxConversion : IDisposable
{
    private readonly DocxPackage _package;
    private readonly DocxLimits _limits;
    private readonly XmlPart _part;
    private readonly OutputGate _gate;
    private readonly InlineBuffer _buffer;
    private readonly TextCleaner _cleaner = new();
    private readonly MarkdownBlockWriter _writer;
    private readonly BodyReader _body;

    // One OOXML reader for every part of the conversion. Its buffers are about 14 KiB, so a part is read with Rebind, not with a new reader.
    private readonly OoxmlReader _xml;
    private ConversionStatus _status = ConversionStatus.MoreOutput;

    private DocxConversion(DocxPackage package, XmlPart part, StyleTable styles, NumberingTable numbering, RelationshipTable relationships, DocxMarkdownOptions options)
    {
        _package = package;
        _part = part;
        _limits = package.Limits;
        _gate = new OutputGate(options.MaxOutputBytes, options.BlockObserver);
        _buffer = new InlineBuffer(_limits.ParagraphBufferBytes, _limits.ParagraphBufferItems);
        _writer = new MarkdownBlockWriter(_gate, options.Deviations);
        _body = new BodyReader(styles, new ListNumbering(numbering, styles, trackAnydoc: options.Deviations is not null), _writer, _buffer, _cleaner, _limits, options.Deviations);
        _xml = new OoxmlReader(part);
        _body.Bind(_xml, relationships);
    }

    /// <summary>Gets the totals so far: bytes written, blocks written and whether the output was cut.</summary>
    public DocxMarkdownResult Result => new(_gate.Committed, _gate.CommittedBlocks, _gate.Truncated);

    /// <summary>Starts a conversion.</summary>
    /// <param name="package">The open package. The conversion owns it and disposes it, also when this method throws.</param>
    /// <param name="options">The options.</param>
    /// <exception cref="DocSightException">The package has a damaged part, or a part exceeds a limit.</exception>
    public static DocxConversion Open(DocxPackage package, DocxMarkdownOptions options)
    {
        try
        {
            RelationshipTable relationships = package.ReadMainRelationships();
            StyleTable styles = package.ReadStyles(relationships);
            NumberingTable numbering = package.ReadNumbering(relationships, styles);
            XmlPart part = package.OpenMainPart();
            try
            {
                return new DocxConversion(package, part, styles, numbering, relationships, options);
            }
            catch
            {
                part.Dispose();
                throw;
            }
        }
        catch (Exception ex) when (IsDefect(ex, null))
        {
            package.Dispose();
            throw WrapDefect(ex);
        }
        catch
        {
            package.Dispose();
            throw;
        }
    }

    /// <summary>Converts until at least <see cref="DocxLimits.OutputFlushBytes"/> bytes are committed or the document ends.</summary>
    /// <param name="output">The writer that receives the Markdown.</param>
    /// <returns>The state of the conversion.</returns>
    /// <exception cref="DocSightException">
    /// The document is damaged or exceeds a limit, or a defect in DocSight raised another exception, which the method wraps with
    /// <see cref="DocSightErrorKind.InternalError"/>. Units written before the error stay valid Markdown. Exceptions of the caller's
    /// writer, I/O errors and cancellation pass through unchanged.
    /// </exception>
    public ConversionStatus Pump(IBufferWriter<byte> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_status != ConversionStatus.MoreOutput)
        {
            return _status;
        }

        _gate.Attach(output);
        try
        {
            while (true)
            {
                _body.Step();
                if (_body.Stopped)
                {
                    return _status = ConversionStatus.Truncated;
                }

                if (_body.Ended)
                {
                    _writer.ReportListShape();
                    _gate.Finish();
                    return _status = _gate.Truncated ? ConversionStatus.Truncated : ConversionStatus.Completed;
                }

                if (_gate.CommittedSinceAttach >= _limits.OutputFlushBytes)
                {
                    return ConversionStatus.MoreOutput;
                }
            }
        }
        catch (DocSightException)
        {
            EndAfterError();
            throw;
        }
        catch (Exception ex) when (IsDefect(ex, _gate.SinkFailure))
        {
            EndAfterError();
            throw WrapDefect(ex);
        }
    }

    // The unit that the gate holds back is complete, so the output before the error ends at a flush unit.
    private void EndAfterError()
    {
        try
        {
            _gate.Finish(closeOpenConstructs: true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A second failure while the gate closes the output hides nothing: the error that ended the conversion is the one to report.
        }

        // A conversion that failed takes no more output.
        _status = ConversionStatus.Truncated;
    }

    /// <summary>
    /// Tests whether an exception is a defect in DocSight. The caller's own failures are not: a canceled token,
    /// an I/O error on the input stream, a writer that threw, and an out-of-memory condition keep their type.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="sinkFailure">The exception that the caller's writer threw, if any.</param>
    internal static bool IsDefect(Exception exception, Exception? sinkFailure) =>
        exception is not (DocSightException or OperationCanceledException or IOException or OutOfMemoryException)
        && !ReferenceEquals(exception, sinkFailure);

    /// <summary>Wraps a defect in a typed exception that keeps the original as its inner exception.</summary>
    /// <param name="exception">The exception that <see cref="IsDefect"/> accepted.</param>
    internal static DocSightException WrapDefect(Exception exception) =>
        new(
            DocSightErrorKind.InternalError,
            $"DocSight failed unexpectedly ({exception.GetType().Name}) while it converted the document. This is a defect in DocSight, not in the document.",
            exception);

    /// <summary>Releases the part, the pooled arrays and the package.</summary>
    public void Dispose()
    {
        _part.Dispose();
        _body.Dispose();
        _writer.Dispose();
        _gate.Dispose();
        _buffer.Dispose();
        _cleaner.Dispose();
        _package.Dispose();
    }
}

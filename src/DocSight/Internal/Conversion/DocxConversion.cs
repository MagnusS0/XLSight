using System.Buffers;
using DocSight.Internal.Diagnostics;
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
/// <para>
/// The document is read in phases: the body, the footnotes part, the endnotes part. The conversion ends at the end of the last phase. A notes part
/// is read twice. The probe in <see cref="Open"/> finds the notes that show something. The phase of the part, after the body, writes them as
/// definitions in file order (MD-NOTE-03). The number of a note comes from its first reference in the body (MD-NOTE-01).
/// A limit error in the probe does not fail <see cref="Open"/>: the phase meets the same limit after the body is written.
/// </para>
/// <para>The conversion is not thread safe. The conversion disposes the package it was given.</para>
/// </remarks>
internal sealed class DocxConversion : IDisposable
{
    private readonly DocxPackage _package;
    private readonly DocxLimits _limits;
    private readonly RelationshipTable _relationships;
    private readonly NoteTable _notes;

    // Whether a limit error stopped the probe of the footnotes part (index 0) or of the endnotes part (index 1).
    private readonly bool[] _probeStopped = new bool[2];

    // Whether the probe found the footnotes part (index 0) or the endnotes part (index 1) damaged, so that it counts as absent.
    private readonly bool[] _probeDamaged = new bool[2];

    // A recorder is attached. A notes part that has no note that shows something is still read then, to report the text that DocSight drops.
    private readonly bool _reports;
    private readonly DeviationRecorder? _deviations;

    // The part that the conversion reads now: the main part, or a notes part. It is null between phases.
    private XmlPart? _part;
    private ConversionPhase _phase;
    private readonly OutputGate _gate;
    private readonly InlineBuffer _buffer;
    private readonly TextCleaner _cleaner = new();
    private readonly MarkdownBlockWriter _writer;
    private readonly BodyReader _body;
    private readonly DrawingPartSource _drawingParts;

    // One OOXML reader for every part of the conversion: the styles, the numbering, the notes and the main part. Its buffers are about 14 KiB,
    // so a part is read with Rebind, not with a new reader.
    private readonly OoxmlReader _xml;
    private ConversionStatus _status = ConversionStatus.MoreOutput;

    private DocxConversion(DocxPackage package, OoxmlReader xml, StyleTable styles, NumberingTable numbering, RelationshipTable relationships, DocxMarkdownOptions options)
    {
        _package = package;
        _xml = xml;
        _relationships = relationships;
        _limits = package.Limits;
        _notes = new NoteTable(_limits.MaxNotes);
        _reports = options.Deviations is not null;
        _deviations = options.Deviations;
        _gate = new OutputGate(options.MaxOutputBytes, options.BlockObserver) { Tally = options.Deviations?.Tally };
        _buffer = new InlineBuffer(_limits.ParagraphBufferBytes, _limits.ParagraphBufferItems);
        _writer = new MarkdownBlockWriter(_gate, options.Deviations, _limits.ParagraphBufferBytes);
        _drawingParts = new DrawingPartSource(package);
        _body = new BodyReader(styles, new ListNumbering(numbering, styles, trackAnydoc: options.Deviations is not null), _writer, _buffer, _cleaner, _limits, options.Deviations, _notes, _drawingParts);
        DroppedRelationships = relationships.DroppedCount;
        DroppedStyles = styles.DroppedCount;
        if (options.Deviations is { } recorder)
        {
            // A table that reached its cap lost its later entries. A link through a dropped relationship is its text, an image is its alt text, and
            // a paragraph with a dropped style has no style (MD-LIM-01). The entry only tells the parity report that the document is out of the ordinary.
            if (DroppedRelationships > 0)
            {
                recorder.Structure("MD-LIM-01", "relationships", DroppedRelationships);
            }

            if (DroppedStyles > 0)
            {
                recorder.Structure("MD-LIM-01", "styles", DroppedStyles);
            }
        }
    }

    /// <summary>Gets the number of relationships that the cap on the relationship table dropped (MD-LIM-01). The conversion counts it; it is not a public signal.</summary>
    internal int DroppedRelationships { get; }

    /// <summary>Gets the number of styles that the cap on the style table dropped (MD-LIM-01). The conversion counts it; it is not a public signal.</summary>
    internal int DroppedStyles { get; }

    /// <summary>Gets the number of drawings that the budget for drawing parts, or a cap of the reader, cut short (MD-LIM-08). It is not a public signal.</summary>
    internal int DroppedDrawings => _drawingParts.DroppedDrawings;

    /// <summary>Gets the number of bookmark names that the full link target table refused so far (MD-LIM-01). It is not a public signal.</summary>
    internal int DroppedLinkTargets => _body.DroppedLinkTargets;

    // A bookmark name that the table refused gets no anchor, and a link to it stays a link. The entry only tells the parity report that the document is out of the ordinary.
    private void ReportDroppedLinkTargets()
    {
        if (_deviations is not null && DroppedLinkTargets > 0)
        {
            _deviations.Structure("MD-LIM-01", "link_targets", DroppedLinkTargets);
        }
    }

    // A drawing that the budget cut short writes less than anydoc. The entry only tells the parity report that the document is out of the ordinary.
    private void ReportDroppedDrawings()
    {
        if (_deviations is not null && DroppedDrawings > 0)
        {
            _deviations.Structure("MD-LIM-08", "drawing_parts", DroppedDrawings);
        }
    }

    /// <summary>Gets the notes that have visible content. The table is complete after <see cref="Open"/>.</summary>
    internal NoteTable Notes => _notes;

    /// <summary>Gets the phase that the conversion reads now.</summary>
    internal ConversionPhase Phase => _phase;

    /// <summary>
    /// Gets or sets a callback that receives each phase after the body when it starts, and <see cref="ConversionPhase.Done"/> at the end. A notes phase
    /// starts only when its part has a note that shows something. Tests use it to check the order of the phases.
    /// </summary>
    internal Action<ConversionPhase>? PhaseStarted { get; set; }

    /// <summary>Tests whether a limit error stopped the probe of a notes part, so that the phase of the part meets the error again.</summary>
    /// <param name="endnotes"><see langword="true"/> for the endnotes part.</param>
    internal bool ProbeStopped(bool endnotes) => _probeStopped[endnotes ? 1 : 0];

    /// <summary>
    /// Gets the number of definitions that had no output and got the bare line <c>[^n]:</c> (MD-NOTE-03). A conversion of the corpus must report 0: a
    /// non-zero value means that the probe found content where the writer found none.
    /// </summary>
    internal int NotesWithoutOutput => _gate.NotesWithoutOutput;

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
            var xml = new OoxmlReader();
            StyleTable styles = package.ReadStyles(relationships, xml);
            NumberingTable numbering = package.ReadNumbering(relationships, styles, xml);
            var conversion = new DocxConversion(package, xml, styles, numbering, relationships, options);
            try
            {
                conversion.ProbeNotes();
                conversion.StartBody();
                return conversion;
            }
            catch
            {
                conversion.Dispose();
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

    // The probe: one pass over each notes part, before the body, to find the notes that show something.
    private void ProbeNotes()
    {
        ProbeNotesPart(endnotes: false);
        ProbeNotesPart(endnotes: true);
    }

    private void ProbeNotesPart(bool endnotes)
    {
        XmlPart? part = null;
        try
        {
            part = _package.OpenNotesPart(_relationships, endnotes ? RelationshipKind.Endnotes : RelationshipKind.Footnotes);
            if (part is null)
            {
                return;
            }

            RelationshipTable relationships = _package.ReadRelationships(part.PartPath);
            _xml.Rebind(part);
            _body.Bind(_xml, relationships, endnotes ? StoryRoot.Endnotes : StoryRoot.Footnotes, probe: true);
            while (!_body.Ended)
            {
                _body.Step();
            }
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.LimitExceeded)
        {
            // The body can still be fine. The phase of this part meets the same limit after the body is written.
            _body.AbandonProbe();
            _probeStopped[endnotes ? 1 : 0] = true;
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A notes part that cannot be read counts as absent, so every reference to it is dropped (MD-LIM-06).
            _body.AbandonProbe();
            _notes.RemoveKind(endnotes);
            _probeDamaged[endnotes ? 1 : 0] = true;
        }
        finally
        {
            part?.Dispose();
        }
    }

    private void StartBody()
    {
        _part = _package.OpenMainPart();
        _xml.Rebind(_part);
        _body.Bind(_xml, _relationships);
        _phase = ConversionPhase.Body;
    }

    // Moves to the next phase that has something to do. Returns true when the phase has a part to read, and false when every phase is read.
    private bool NextPhase()
    {
        _part?.Dispose();
        _part = null;
        while (_phase < ConversionPhase.Endnotes)
        {
            _phase++;
            bool endnotes = _phase == ConversionPhase.Endnotes;
            bool needed = _notes.HasKind(endnotes) || ProbeStopped(endnotes);
            if (!needed && (!_reports || _probeDamaged[endnotes ? 1 : 0]))
            {
                continue;
            }

            if (needed)
            {
                PhaseStarted?.Invoke(_phase);
            }

            // A part without a note that shows something is read only for the sidecar. It writes nothing, so the output is the same with and without a recorder.
            if (OpenNotesPhase(endnotes))
            {
                return true;
            }
        }

        _phase = ConversionPhase.Done;
        PhaseStarted?.Invoke(_phase);
        return false;
    }

    // Opens the notes part of a phase. A part that the probe read has to open again.
    private bool OpenNotesPhase(bool endnotes)
    {
        XmlPart? part = _package.OpenNotesPart(_relationships, endnotes ? RelationshipKind.Endnotes : RelationshipKind.Footnotes);
        if (part is null)
        {
            return false;
        }

        _part = part;
        RelationshipTable relationships = _package.ReadRelationships(part.PartPath);
        _xml.Rebind(part);
        _body.Bind(_xml, relationships, endnotes ? StoryRoot.Endnotes : StoryRoot.Footnotes, probe: false);
        return true;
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

                if (_body.Ended && NextPhase())
                {
                    continue;
                }

                if (_body.Ended)
                {
                    _writer.EndStyledRun();
                    _writer.ReportListShape();
                    ReportDroppedLinkTargets();
                    ReportDroppedDrawings();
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
            if (_writer.NoteOpen)
            {
                // A reference names this definition, so it gets at least the bare line (MD-NOTE-03).
                _writer.EndNote();
            }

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
        _part?.Dispose();
        _notes.Dispose();
        _body.Dispose();
        _writer.Dispose();
        _gate.Dispose();
        _buffer.Dispose();
        _cleaner.Dispose();
        _drawingParts.Dispose();
        _package.Dispose();
    }
}

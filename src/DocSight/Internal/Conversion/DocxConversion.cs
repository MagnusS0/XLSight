using System.Buffers;
using DocSight.Internal.Numbering;
using DocSight.Internal.Package;
using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Sight.Common.Markdown;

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
/// The document is read in phases: the header parts, the body, the footer parts, the footnotes part, the endnotes part and the comments part.
/// The conversion ends at the end of the last phase. The header, footer and comments phases run only when the options ask for them.
/// A notes part is read twice. The probe in <see cref="Open"/> finds the notes that show something. The phase of the part, after the body, writes them as
/// definitions in file order (MD-NOTE-03). The number of a note comes from its first reference in the text (MD-NOTE-01).
/// A limit error in the probe does not fail <see cref="Open"/>: the phase meets the same limit after the body is written.
/// The comments part works the same way (MD-NOTE-05). A header or footer part is probed in its phase, just before it is written, so that a part
/// that shows the same text as an earlier part is left out (MD-DOC-10).
/// </para>
/// <para>The conversion is not thread safe. It borrows the package it was given: the caller disposes the package after the conversion.</para>
/// </remarks>
internal sealed class DocxConversion : IDisposable
{
    private readonly DocxPackage _package;
    private readonly DocxLimits _limits;
    private readonly RelationshipTable _relationships;
    private readonly NoteTable _notes;
    private readonly CommentTable? _comments;

    // Whether a limit error stopped the probe of the footnotes part (index 0) or of the endnotes part (index 1).
    private readonly bool[] _probeStopped = new bool[2];

    // Whether a limit error stopped the probe of the comments part, so that the comments phase meets the error again.
    private bool _commentsProbeStopped;

    // The header, footer and comments parts that the options ask for. The header and footer phases read the parts one by one: _storyIndex is the
    // next part of the phase. The text of each written part is kept as a hash, so a part with the same text is left out (MD-DOC-10).
    private readonly StoryPartPaths? _stories;
    private int _storyIndex;
    private readonly HashSet<UInt128> _headerPrints = [];
    private readonly HashSet<UInt128> _footerPrints = [];
    private RelationshipTable? _storyRelationships;

    // The bytes that the header and footer parts may still inflate (MD-LIM-09).
    private long _storyBudget;
    private readonly ListNumbering _numbering;

    // A header or footer is open, so its closing line follows when its part ends.
    private bool _storyOpen;

    // The gate refused a line that the conversion wrote itself, so the output is truncated.
    private bool _stopped;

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

    private DocxConversion(
        DocxPackage package,
        OoxmlReader xml,
        StyleTable styles,
        NumberingTable numbering,
        RelationshipTable relationships,
        StoryPartPaths? stories,
        DocxMarkdownOptions options)
    {
        _package = package;
        _xml = xml;
        _relationships = relationships;
        _limits = package.Limits;
        _notes = new NoteTable(_limits.MaxNotes);
        _stories = stories;
        _storyBudget = _limits.MaxStoryPartBytes;
        if (stories?.Comments is not null)
        {
            _comments = new CommentTable(_limits.MaxNotes);
        }

        long maxOutputBytes = options.MaxOutputBytes ?? long.MaxValue;
        _gate = new OutputGate(maxOutputBytes, DocSightNotice.For(maxOutputBytes));
        _buffer = new InlineBuffer(_limits.ParagraphBufferBytes, _limits.ParagraphBufferItems);
        _writer = new MarkdownBlockWriter(_gate, _limits.ParagraphBufferBytes);
        _drawingParts = new DrawingPartSource(package);
        _numbering = new ListNumbering(numbering, styles);
        _body = new BodyReader(styles, _numbering, _writer, _buffer, _cleaner, _limits, _notes, _drawingParts, _comments)
        {
            ImageBaseUrl = options.ImageBaseUrl is { Length: > 0 } baseUrl ? System.Text.Encoding.UTF8.GetBytes(baseUrl) : null,
        };
    }

    /// <summary>Tests whether a limit error stopped the probe of a notes part, so that the phase of the part meets the error again.</summary>
    /// <param name="endnotes"><see langword="true"/> for the endnotes part.</param>
    internal bool ProbeStopped(bool endnotes) => _probeStopped[endnotes ? 1 : 0];

    /// <summary>Gets the exception that the caller's writer threw, if it threw one. It passes through <see cref="Pump"/> unchanged.</summary>
    public Exception? SinkFailure => _gate.SinkFailure;

    /// <summary>Gets the totals so far: bytes written, blocks written and whether the output was cut.</summary>
    public DocxMarkdownResult Result => new() { BytesWritten = _gate.Committed, BlockCount = _gate.CommittedBlocks, IsTruncated = _gate.Truncated };

    /// <summary>Starts a conversion.</summary>
    /// <param name="package">The open package. The conversion borrows it, and the caller disposes it after the conversion.</param>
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
            StoryPartPaths? stories = ReadStoryParts(package, options);
            var conversion = new DocxConversion(package, xml, styles, numbering, relationships, stories, options);
            try
            {
                conversion.ProbeNotes();
                conversion.ProbeComments();
                if (conversion._stories is not { Headers.Count: > 0 })
                {
                    conversion.StartBody();
                }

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
            throw WrapDefect(ex);
        }
    }

    // The header, footer and comments parts that the options ask for, or null when they ask for none.
    private static StoryPartPaths? ReadStoryParts(DocxPackage package, DocxMarkdownOptions options)
    {
        if (!options.IncludeHeadersAndFooters && !options.IncludeComments)
        {
            return null;
        }

        StoryPartPaths stories = package.ReadStoryParts();
        return new StoryPartPaths(
            options.IncludeHeadersAndFooters ? stories.Headers : [],
            options.IncludeHeadersAndFooters ? stories.Footers : [],
            options.IncludeComments ? stories.Comments : null,
            options.IncludeComments ? stories.CommentsExtended : null);
    }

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
        }
        finally
        {
            part?.Dispose();
        }
    }

    private void ProbeComments()
    {
        if (_comments is null)
        {
            return;
        }

        XmlPart? part = null;
        try
        {
            part = _package.OpenCommentsPart(_stories!.Comments!);
            if (part is null)
            {
                return;
            }

            RelationshipTable relationships = _package.ReadRelationships(part.PartPath);
            _xml.Rebind(part);
            _body.Bind(_xml, relationships, StoryRoot.Comments, probe: true);
            while (!_body.Ended)
            {
                _body.Step();
            }
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.LimitExceeded)
        {
            // As for a notes part: the comments phase meets the same limit after the body and the notes are written.
            _body.AbandonProbe();
            _commentsProbeStopped = true;
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A comments part that cannot be read counts as absent, so no comment has a marker.
            _body.AbandonProbe();
            _comments.Clear();
        }
        finally
        {
            part?.Dispose();
        }

        ReadCommentThreads();
    }

    // The threads only place the items of the list. A threads part that cannot be read, or that is over a limit, gives a flat list.
    private void ReadCommentThreads()
    {
        if (_stories!.CommentsExtended is not { } path || !_comments!.Records.HasKind(endnote: false))
        {
            return;
        }

        try
        {
            using XmlPart? part = _package.OpenPart(path);
            if (part is not null)
            {
                _comments.ReadThreads(part);
            }
        }
        catch (DocSightException ex) when (ex.Kind is DocSightErrorKind.InvalidPackage or DocSightErrorKind.LimitExceeded)
        {
            _comments.ClearThreads();
        }
    }

    private void StartBody()
    {
        _part = _package.OpenMainPart();
        _xml.Rebind(_part);
        _body.Bind(_xml, _relationships);
        _phase = ConversionPhase.Body;
    }

    // Moves to the next phase that has something to do. Returns true when the phase has a part to read, and false when every phase is read or the
    // gate refused a line (_stopped).
    private bool NextPhase()
    {
        _part?.Dispose();
        _part = null;
        if (!CloseStory())
        {
            return false;
        }

        if (_phase is ConversionPhase.Headers or ConversionPhase.Footers && OpenNextStory())
        {
            return true;
        }

        while (!_stopped && _phase < ConversionPhase.Done)
        {
            _phase++;
            _storyIndex = 0;
            if (OpenPhase())
            {
                return true;
            }
        }

        return false;
    }

    // Opens the first part of the current phase. Returns false when the phase has nothing to read.
    private bool OpenPhase()
    {
        switch (_phase)
        {
            case ConversionPhase.Body:
                StartBody();
                return true;
            case ConversionPhase.Footers:
                return OpenNextStory();
            case ConversionPhase.Footnotes or ConversionPhase.Endnotes:
                bool endnotes = _phase == ConversionPhase.Endnotes;
                return (_notes.HasKind(endnotes) || ProbeStopped(endnotes)) && OpenNotesPhase(endnotes);
            case ConversionPhase.Comments:
                return _comments is not null && (_comments.Records.HasKind(endnote: false) || _commentsProbeStopped) && OpenCommentsPhase();
            default:
                return false;
        }
    }

    // Writes the closing line of the header or footer whose part ended, and of the comment list. Returns false when the gate refused it.
    private bool CloseStory()
    {
        ReadOnlySpan<byte> line = default;
        if (_storyOpen)
        {
            line = _phase == ConversionPhase.Headers ? "<!-- /header -->"u8 : "<!-- /footer -->"u8;
            _storyOpen = false;
            _numbering.Restore();
        }
        else if (_phase == ConversionPhase.Comments && _body.CommentListOpen)
        {
            line = "<!-- /comments -->"u8;
        }

        if (!line.IsEmpty && !_writer.WriteMarkerLine(line))
        {
            _stopped = true;
            return false;
        }

        return true;
    }

    // Opens the next header or footer part of the phase that shows something that no earlier part of the phase showed, and writes its opening
    // line. Each part is probed first. When the budget is spent, the phase leaves out this part and the parts after it (MD-LIM-09).
    private bool OpenNextStory()
    {
        if (_stories is null)
        {
            return false;
        }

        bool headers = _phase == ConversionPhase.Headers;
        IReadOnlyList<string> paths = headers ? _stories.Headers : _stories.Footers;
        HashSet<UInt128> written = headers ? _headerPrints : _footerPrints;
        StoryRoot root = headers ? StoryRoot.Header : StoryRoot.Footer;
        while (_storyIndex < paths.Count && _storyBudget > 0)
        {
            string path = paths[_storyIndex++];
            if (!ProbeStory(path, root, out UInt128 fingerprint) || !written.Add(fingerprint))
            {
                continue;
            }

            XmlPart? part = _package.OpenStoryPart(path, long.MaxValue);
            if (part is null)
            {
                continue;
            }

            _part = part;
            if (!_writer.WriteMarkerLine(headers ? "<!-- header -->"u8 : "<!-- footer -->"u8))
            {
                _stopped = true;
                return false;
            }

            _storyOpen = true;
            _numbering.Save();
            _xml.Rebind(part);
            _body.Bind(_xml, _storyRelationships!, root, probe: false);
            return true;
        }

        return false;
    }

    // Probes a header or footer part. Returns true when it shows something. The probe and the second pass read the same bytes, so the budget is
    // charged twice the bytes of the probe. A probe that the budget stops spends the rest of the budget. A part that cannot be read is left out.
    private bool ProbeStory(string path, StoryRoot root, out UInt128 fingerprint)
    {
        fingerprint = default;
        _storyRelationships = _package.ReadStoryRelationships(path, _storyBudget, out long relationshipBytes, out bool relationshipsCut);
        _storyBudget -= relationshipBytes;
        if (relationshipsCut)
        {
            _storyBudget = 0;
            return false;
        }

        XmlPart? part = null;
        try
        {
            part = _package.OpenStoryPart(path, _storyBudget / 2);
            if (part is null)
            {
                return false;
            }

            _xml.Rebind(part);
            _body.Bind(_xml, _storyRelationships, root, probe: true);
            while (!_body.Ended)
            {
                _body.Step();
            }

            fingerprint = _body.ProbeFingerprint;
            return ChargeStory(part) && _body.ProbeHasContent;
        }
        catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.InvalidPackage)
        {
            // A part that the budget cut can end in the middle of an element.
            _body.AbandonProbe();
            ChargeStory(part);
            return false;
        }
        finally
        {
            part?.Dispose();
        }
    }

    // Returns false when the budget ended the part.
    private bool ChargeStory(XmlPart? part)
    {
        if (part?.Source is not { } source)
        {
            return true;
        }

        if (source.BudgetEnded)
        {
            _storyBudget = 0;
            return false;
        }

        _storyBudget -= 2 * source.BytesRead;
        return true;
    }

    private bool OpenCommentsPhase()
    {
        XmlPart? part = _package.OpenCommentsPart(_stories!.Comments!);
        if (part is null)
        {
            return false;
        }

        _part = part;
        RelationshipTable relationships = _package.ReadRelationships(part.PartPath);
        _xml.Rebind(part);
        _body.Bind(_xml, relationships, StoryRoot.Comments, probe: false);
        return true;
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
    /// writer, I/O errors and cancellation pass through unchanged. After an I/O error of the input, the completed units go to the writer first.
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
            return Convert();
        }
        catch (DocSightException ex) when (!ReferenceEquals(ex, _gate.SinkFailure))
        {
            // An exception of the caller's writer, even of this type, is not recovered here: the writer is not called again.
            EndAfterError();
            throw;
        }
        catch (IOException ex) when (!ReferenceEquals(ex, _gate.SinkFailure))
        {
            // The input failed. The writer still works, so the units that are complete go to it before the exception passes on unchanged.
            EndAfterError();
            throw;
        }
        catch (Exception ex) when (IsDefect(ex, _gate.SinkFailure))
        {
            EndAfterError();
            throw WrapDefect(ex);
        }
    }

    // Reads and writes until the flush size is reached, the output is cut, or the document ends.
    private ConversionStatus Convert()
    {
        // The first header part opens on the first call, when the gate has a writer for its opening line.
        bool first = _phase == ConversionPhase.Headers && _part is null;
        while (true)
        {
            if (!first)
            {
                _body.Step();
            }

            if (_body.Stopped)
            {
                return _status = ConversionStatus.Truncated;
            }

            if ((first || _body.Ended) && NextPhase())
            {
                first = false;
                continue;
            }

            if (_stopped)
            {
                return _status = ConversionStatus.Truncated;
            }

            if (_body.Ended)
            {
                _writer.EndStyledRun();
                _gate.Finish();
                return _status = _gate.Truncated ? ConversionStatus.Truncated : ConversionStatus.Completed;
            }

            if (_gate.CommittedSinceAttach >= _limits.OutputFlushBytes)
            {
                return ConversionStatus.MoreOutput;
            }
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

        _status = ConversionStatus.Truncated;
    }

    /// <summary>
    /// Tests whether an exception is a defect in DocSight. The caller's own failures are not: a canceled token,
    /// an I/O error on the input stream, a writer that threw, and an out-of-memory condition keep their type.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="sinkFailure">The exception that the caller's writer threw, if any.</param>
    internal static bool IsDefect(Exception exception, Exception? sinkFailure) => Defects.IsDefect(exception, sinkFailure);

    /// <param name="exception">The exception that <see cref="IsDefect"/> accepted.</param>
    internal static DocSightException WrapDefect(Exception exception) => Defects.Wrap(exception, "converted the document");

    public void Dispose()
    {
        _part?.Dispose();
        _notes.Dispose();
        _comments?.Dispose();
        _body.Dispose();
        _writer.Dispose();
        _gate.Dispose();
        _buffer.Dispose();
        _cleaner.Dispose();
        _drawingParts.Dispose();
    }
}

using System.Buffers;
using PptSight.Internal.Package;
using System.Text;
using Sight.Common.Markdown;
using Sight.Common.Tables;

namespace PptSight.Internal.Slides;

/// <summary>
/// One conversion of a presentation to Markdown. The object owns the heading scanner and the output gate, and writes output in
/// steps so that a caller can write or flush between them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Pump"/> reads slides until it has committed at least <see cref="PptxLimits.OutputFlushBytes"/> bytes since the call began,
/// or the slides end. It returns only between flush units, because each unit reaches the output whole. A synchronous caller loops until
/// the status is not <see cref="ConversionStatus.MoreOutput"/>. An asynchronous caller awaits a flush between the calls. Reading the
/// input stays synchronous.
/// </para>
/// <para>
/// A slide writes its heading unit (heading and flags comment), then its shapes in z-order: the paragraphs of the text shapes, tables, pictures and media lines, each as a unit. The conversion checks
/// the cancellation token before each slide and each shape. It is not thread safe, and it borrows the package it was given.
/// </para>
/// </remarks>
internal sealed class PptxConversion : IDisposable
{
    private readonly PptxPackage _package;
    private readonly PptxLimits _limits;
    private readonly PptxMarkdownOptions _options;
    private readonly OutputGate _gate;
    private readonly HeadingScanner _scanner;
    private readonly SlideRenderer<MarkdownSink> _renderer;
    private readonly MarkdownBlockWriter _blockWriter;
    private readonly TableWriter _tables;
    private readonly SlideTextWriter _text;
    private readonly UnitBuffer _unit = new();

    // The deck numbers of the slides whose heading was offered to the gate, in order. The gate tags each unit with the number of its slide.
    private readonly List<int> _offered = [];

    // The slide that is being read, or 0 between slides. An error leaves the slide that was in progress incomplete.
    private int _inProgress;
    private readonly int _firstSlide;
    private readonly int _lastSlide;
    private int _next;
    private ConversionStatus _status = ConversionStatus.MoreOutput;

    private PptxConversion(PptxPackage package, PptxMarkdownOptions options)
    {
        _package = package;
        _limits = package.Limits;
        _options = options;
        long maxOutputBytes = options.MaxOutputBytes ?? long.MaxValue;
        _gate = new OutputGate(maxOutputBytes, new SlideNotice(package.Presentation.Slides.Length, maxOutputBytes));
        var budget = new InflateBudget(_limits.MaxInflateBytes);
        var layouts = new LayoutCache(package, budget);
        _scanner = new HeadingScanner(package, budget, layouts);
        _renderer = new SlideRenderer<MarkdownSink>(
            package,
            budget,
            layouts,
            options.ImageBaseUrl is { Length: > 0 } baseUrl ? Encoding.UTF8.GetBytes(baseUrl) : null);
        _blockWriter = new MarkdownBlockWriter(_gate, _limits.ParagraphBufferBytes);
        _tables = new TableWriter(
            _blockWriter,
            new TableLimits(_limits.TableBufferRows, _limits.TableBufferBytes, _limits.ParagraphBufferBytes),
            unwrapLayoutTables: false);
        _text = new SlideTextWriter(_blockWriter, _tables, _limits.ParagraphBufferBytes, _limits.ParagraphBufferItems);

        int count = package.Presentation.Slides.Length;
        SlideRange? range = options.Slides;
        _firstSlide = range?.Start ?? 1;
        _lastSlide = Math.Min(range?.End ?? count, count);
        _next = _firstSlide;
    }

    /// <summary>Gets the exception that the caller's writer threw, if it threw one. It passes through <see cref="Pump"/> unchanged.</summary>
    public Exception? SinkFailure => _gate.SinkFailure;

    /// <summary>Gets the totals so far. Read it after <see cref="Pump"/> returned a status other than <see cref="ConversionStatus.MoreOutput"/>.</summary>
    public PptxMarkdownResult Result
    {
        get
        {
            // The units commit in order and carry their slide number, so a slide has its heading written when a unit of that slide or a later one was committed.
            int written = 0;
            while (written < _offered.Count && _offered[written] <= _gate.LastCommittedTag)
            {
                written++;
            }

            // A cut drops the first unit that it names, so the slides before it are complete. An error leaves the slide in progress incomplete.
            int incomplete = _gate.Truncated ? _gate.CutTag : _inProgress > 0 ? _inProgress : int.MaxValue;
            int complete = 0;
            for (int i = 0; i < written && _offered[i] < incomplete; i++)
            {
                complete = _offered[i];
            }

            return new PptxMarkdownResult
            {
                SlideCount = _package.Presentation.Slides.Length,
                SlidesWritten = written,
                LastCompleteSlide = complete,
                DamagedSlideCount = 0,
                BytesWritten = _gate.Committed,
                BlockCount = _gate.CommittedBlocks,
                IsTruncated = _gate.Truncated,
            };
        }
    }

    /// <summary>Starts a conversion.</summary>
    /// <param name="package">The open package. The conversion borrows it, and the caller disposes the package after the conversion.</param>
    /// <param name="options">The options.</param>
    /// <returns>The conversion.</returns>
    public static PptxConversion Open(PptxPackage package, PptxMarkdownOptions options) => new(package, options);

    /// <summary>Writes slides until the flush size is reached, the output is cut, or the slides end.</summary>
    /// <param name="output">The writer that receives the bytes.</param>
    /// <param name="cancellationToken">A token that cancels the conversion before the next slide.</param>
    /// <returns>The status after the call.</returns>
    /// <exception cref="PptSightException">A slide cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public ConversionStatus Pump(IBufferWriter<byte> output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_status != ConversionStatus.MoreOutput)
        {
            return _status;
        }

        _gate.Attach(output);
        try
        {
            return Convert(cancellationToken);
        }
        catch (Exception ex) when (ex is PptSightException or OperationCanceledException || (ex is IOException && !ReferenceEquals(ex, _gate.SinkFailure)))
        {
            // The input failed or the token was canceled. The writer still works, so the units that are complete go to it before the exception passes on unchanged.
            EndAfterError();
            throw;
        }
        catch (Exception ex) when (Defects.IsDefect(ex, _gate.SinkFailure))
        {
            EndAfterError();
            throw Defects.Wrap(ex, "converted the presentation");
        }
    }

    public void Dispose()
    {
        _renderer.Dispose();
        _text.Dispose();
        _tables.Dispose();
        _blockWriter.Dispose();
        _scanner.Dispose();
        _unit.Dispose();
        _gate.Dispose();
    }

    private ConversionStatus Convert(CancellationToken cancellationToken)
    {
        PresentationIndex presentation = _package.Presentation;
        while (_next <= _lastSlide)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int number = _next++;
            SlideEntry slide = presentation.Slides[number - 1];
            HeadingScan scan = _scanner.Scan(slide, stopIfHidden: !_options.IncludeHiddenSlides);
            if (scan.IsHidden && !_options.IncludeHiddenSlides)
            {
                continue;
            }

            ReadOnlySpan<byte> section = slide.Section >= 0 ? presentation.SectionNames[slide.Section] : default;
            SlideHeadingWriter.Build(_unit, _gate.Position > 0, number, scan.HasTitle ? _scanner.Title : default, scan.IsHidden, section);
            _offered.Add(number);
            _inProgress = number;
            _gate.SetUnitTag(number);
            if (!_gate.Submit(_unit.Written, endsLine: true, startsBlock: true))
            {
                return _status = ConversionStatus.Truncated;
            }

            _text.BeginSlide();
            var sink = new MarkdownSink(_text, scan.HasTitle ? scan.TitleOrdinal : -1);
            _renderer.Render(slide, number, ref sink, cancellationToken);
            if (sink.Stopped)
            {
                return _status = ConversionStatus.Truncated;
            }

            _inProgress = 0;

            if (_gate.CommittedSinceAttach >= _limits.OutputFlushBytes)
            {
                return ConversionStatus.MoreOutput;
            }
        }

        _gate.Finish();
        return _status = _gate.Truncated ? ConversionStatus.Truncated : ConversionStatus.Completed;
    }

    // The units that the gate holds back are complete, so the output before the error ends at a unit.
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

        _status = ConversionStatus.Truncated;
    }
}

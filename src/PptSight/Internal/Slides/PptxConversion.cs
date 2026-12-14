using System.Buffers;
using PptSight.Internal.Package;
using Sight.Common.Markdown;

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
/// A slide is one unit in this version: its heading and its flags comment. The slide bodies follow in a later version, as further units.
/// The conversion checks the cancellation token before each slide. It is not thread safe, and it borrows the package it was given.
/// </para>
/// </remarks>
internal sealed class PptxConversion : IDisposable
{
    private readonly PptxPackage _package;
    private readonly PptxLimits _limits;
    private readonly PptxMarkdownOptions _options;
    private readonly OutputGate _gate;
    private readonly HeadingScanner _scanner;
    private readonly UnitBuffer _unit = new();

    // The deck numbers of the slides that were offered to the gate, in order. A slide is one block, so the first N of them are the
    // slides that the gate committed when it reports N blocks.
    private readonly List<int> _offered = [];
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
        _scanner = new HeadingScanner(package, new InflateBudget(_limits.MaxInflateBytes));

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
            int written = _gate.CommittedBlocks;
            return new PptxMarkdownResult
            {
                SlideCount = _package.Presentation.Slides.Length,
                SlidesWritten = written,

                // A slide that is only a heading is complete.
                LastCompleteSlide = written == 0 ? 0 : _offered[written - 1],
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
            _gate.SetUnitTag(number);
            if (!_gate.Submit(_unit.Written, endsLine: true, startsBlock: true))
            {
                return _status = ConversionStatus.Truncated;
            }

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

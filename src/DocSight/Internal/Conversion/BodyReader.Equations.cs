using DocSight.Internal.Diagnostics;
using DocSight.Internal.Equations;
using DocSight.Internal.Markdown;
using DocSight.Internal.Xml;
using Sight.Common.Xml;

namespace DocSight.Internal.Conversion;

// Inline equations (MD-MTH-01, MD-MTH-03, MD-MTH-06). An m:oMath in a paragraph is converted element by element, and the finished LaTeX becomes one item of the paragraph.
// An equation has no run, so it is shown where text without run properties is shown. Display equations are not read yet.
internal sealed partial class BodyReader
{
    // The longest val attribute that a property reads.
    private const int MaxMathValueBytes = 64;

    private OmmlLatexWriter? _math;

    // Decodes the entity references of a text chunk of an equation.
    private PooledByteBufferWriter? _mathText;

    // The depth of the open m:oMath, or -1.
    private int _mathDepth = -1;

    // The equation passed a limit, so its text goes to the paragraph as it is.
    private bool _mathFallback;

    // Decides the mode of an m:oMath, and starts the equation when it is shown.
    private Mode ClassifyMath(Mode parent, ReadOnlySpan<byte> local, int depth)
    {
        if (!Is(local, "oMath"u8) || parent is not (Mode.Paragraph or Mode.Inline or Mode.Hyperlink or Mode.SimpleField))
        {
            return Mode.Skip;
        }

        _run.Begin();
        if (!IsShown(default))
        {
            ReportMath(DroppedSink, "MD-MTH-01", "dropped");
            return Mode.Skip;
        }

        _math ??= new OmmlLatexWriter();
        _math.Begin();
        _mathDepth = depth;
        _mathFallback = false;
        return Mode.Math;
    }

    // An element inside an equation, whatever its namespace.
    private Mode ClassifyMathChild()
    {
        Span<byte> value = stackalloc byte[MaxMathValueBytes];
        int length = 0;
        if (_reader.TryGetAttribute(_reader.Namespace, "val"u8, out ReadOnlySpan<byte> raw) || _reader.TryGetAttribute(NsClass.Unbound, "val"u8, out raw))
        {
            length = Utf8XmlText.Decode(raw[..Math.Min(raw.Length, MaxMathValueBytes)], value);
        }

        _math!.StartElement(_reader.Namespace, _reader.LocalName, value[..length]);
        CheckMathOverflow(default);
        return _reader.Namespace == NsClass.M && Is(_reader.LocalName, "t"u8) ? Mode.MathText : Mode.Math;
    }

    private void EndMathElement(int depth)
    {
        if (depth != _mathDepth)
        {
            _math!.EndElement();
            CheckMathOverflow(default);
            return;
        }

        _mathDepth = -1;
        if (_mathFallback)
        {
            return;
        }

        ReadOnlySpan<byte> latex = _math!.Finish();
        if (_math.Overflowed)
        {
            CheckMathOverflow(default);
        }
        else if (!latex.IsEmpty)
        {
            AppendMath(latex);
        }
    }

    private void OnMathText()
    {
        ReadOnlySpan<byte> text = _reader.Text;
        if (!_reader.IsCData && Utf8XmlText.NeedsDecoding(text))
        {
            _mathText ??= new PooledByteBufferWriter();
            _mathText.Clear();
            Utf8XmlText.DecodeTo(text, _mathText);
            text = _mathText.WrittenSpan;
        }

        if (_mathFallback)
        {
            EmitMathText(text);
            return;
        }

        _math!.Text(text);
        CheckMathOverflow(text);
    }

    // After a limit: the text converted so far and the text of the call that passed it go to the paragraph, and so does every later m:t (MD-MTH-06).
    private void CheckMathOverflow(ReadOnlySpan<byte> own)
    {
        if (!_math!.Overflowed || _mathFallback)
        {
            return;
        }

        _mathFallback = true;
        ReportMath(_recorder, "MD-MTH-06", "limit");
        EmitMathText(_math.TakeFragments());
        EmitMathText(own);
    }

    private void EmitMathText(ReadOnlySpan<byte> decoded)
    {
        if (!decoded.IsEmpty)
        {
            _cleaner.Reset();
            EmitRunText(_cleaner.Clean(decoded, isCData: true));
        }
    }

    private void AppendMath(ReadOnlySpan<byte> latex)
    {
        if (_probe)
        {
            _probeContent = true;
            if (_noteRole == NoteRole.Report)
            {
                ReportMath(_outputRecorder, "MD-MTH-01", "dropped");
            }

            return;
        }

        if (HeadingLabel is not null)
        {
            AppendHeadingLabel();
        }

        // A piece that was written leaves room: 8 KiB of LaTeX fits an empty auxiliary area.
        while (!_buffer.AppendMath(latex))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }

        if (_recorder is not null)
        {
            _para.Visible = true;
            _recorder.VisibleText();

            // In a code block the LaTeX is text, in anydoc too, so it is no equation for the diff.
            if (BlockStyleOf(in _para) != BlockStyle.Code)
            {
                ReportMath(_recorder, "MD-MTH-01", _math!.HasHiddenRun ? "hidden-run" : null, latex);
            }
        }
    }

    // The math line for the equation diff. An equation that anydoc writes and DocSight does not write as math also changes the count of written equations.
    private static void ReportMath(DeviationRecorder? recorder, string rule, string? caseName, ReadOnlySpan<byte> latex = default)
    {
        if (recorder is null)
        {
            return;
        }

        recorder.Math(rule, latex, caseName);
        if (caseName is "dropped" or "limit")
        {
            recorder.Structure(rule, "math_inline", -1);
        }
    }
}

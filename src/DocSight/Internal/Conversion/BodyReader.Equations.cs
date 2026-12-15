using DocSight.Internal.Styles;
using DocSight.Internal.Xml;
using Sight.Common.Equations;
using Sight.Common.Markdown;
using Sight.Common.Xml;

namespace DocSight.Internal.Conversion;

// Equations (MD-MTH-01, MD-MTH-02, MD-MTH-03, MD-MTH-06). An m:oMath is converted element by element, and the finished LaTeX becomes one item of the paragraph (inline)
// or a math block (display). An equation has no run, so it is shown where text without run properties is shown.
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

    // The open equation is a display equation, and its root is a child of a container of blocks, not of a paragraph.
    private bool _mathDisplay;
    private bool _mathBlockLevel;

    // Decides the mode of an m:oMath or m:oMathPara, and starts the equation when it is shown. An equation in a paragraph is shown where the text of
    // the paragraph is. One in a container of blocks has no run, so the run state of the paragraph before it must not decide.
    private Mode ClassifyMath(Mode parent, ReadOnlySpan<byte> local, int depth)
    {
        Mode container = parent == Mode.MathPara ? _modes[depth - 2] : parent;
        bool blockLevel = container is Mode.Blocks or Mode.Note;
        bool root = parent != Mode.MathPara;
        if (!blockLevel && container is not (Mode.Paragraph or Mode.Inline or Mode.Hyperlink or Mode.SimpleField))
        {
            return Mode.Skip;
        }

        if (root && Is(local, "oMathPara"u8))
        {
            return blockLevel && CellContentSkipped() ? Mode.Skip : Mode.MathPara;
        }

        if (!Is(local, "oMath"u8) || (blockLevel && CellContentSkipped()))
        {
            return Mode.Skip;
        }

        bool display = !root || blockLevel;
        if (!blockLevel)
        {
            _run.Begin();
        }

        if (!IsShown(default, blockLevel ? Suppression.Container : Suppression.Text))
        {
            return Mode.Skip;
        }

        _math ??= new OmmlLatexWriter();
        _math.Begin();
        _mathDepth = depth;
        _mathFallback = false;
        _mathDisplay = display;
        _mathBlockLevel = blockLevel;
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

        _math!.StartElement(ToMathNamespace(_reader.Namespace), _reader.LocalName, value[..length]);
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
        if (_math!.AllRunsDropped)
        {
            // A dropped equation must not turn into the destination fallback of an empty link, as for hidden run text (MD-LNK-03).
            _buffer.MarkLinkTextSuppressed();
        }

        if (!_mathFallback)
        {
            ReadOnlySpan<byte> latex = _math!.Finish();
            if (!_math.Overflowed)
            {
                if (!latex.IsEmpty)
                {
                    FinishEquation(latex);
                }

                return;
            }

            CheckMathOverflow(default);
        }

        if (_mathBlockLevel && _mathDisplay)
        {
            // The text of an equation outside a paragraph went to a paragraph of its own.
            FinishParagraph();
        }
    }

    // A display equation in a code paragraph is its LaTeX as text. A probe reads the equation as content and writes nothing.
    private void FinishEquation(ReadOnlySpan<byte> latex)
    {
        if (_mathDisplay && !_mathBlockLevel && _styles.BlockClass(_para.Style) == StyleClass.Code)
        {
            // A numbered paragraph is a list item, not a code paragraph, so the style alone cannot decide until the numbering is resolved.
            EnsureParagraph();
        }

        if (_mathDisplay && !_probe && (_mathBlockLevel || BlockStyleOf(in _para) != BlockStyle.Code))
        {
            WriteDisplayMath(latex);
        }
        else
        {
            AppendMath(latex);
        }
    }

    // A display equation is a block of its own. Outside a paragraph the held paragraphs come first (a paragraph with a deleted mark waits for the next paragraph,
    // and an equation ends the wait), and no frame opens, because there is no paragraph to split. Inside a paragraph the text before the equation is written first and
    // the text after it starts a new block, as for a text box (MD-SPC-01).
    private void WriteDisplayMath(ReadOnlySpan<byte> latex)
    {
        int frame = -1;
        if (_mathBlockLevel)
        {
            FlushHeldParagraphs();
        }
        else
        {
            frame = BeginAttachedBlocks(shown: true);
        }

        EnsureAnchorsWritten();
        _buffer.AppendMath(latex);
        var info = new ParagraphInfo(0, Block: BlockStyle.Math);
        if (!(_tables.RoutesToCell ? _tables.WriteParagraphEnd(_buffer, info) : _writer.WriteParagraphEnd(_buffer, info)))
        {
            Stopped = true;
        }

        if (frame >= 0)
        {
            EndAttachedBlocks(frame);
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
            if (_math!.FallbackTextShown)
            {
                EmitMathText(text);
            }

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
        if (_mathBlockLevel && _mathDisplay)
        {
            FlushHeldParagraphs();
            BeginParagraph();
            _run.Begin();
        }

        EmitMathText(_math.TakeFragments());
        if (_math.FallbackTextShown)
        {
            EmitMathText(own);
        }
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
            ProbeMark(latex);
            return;
        }

        AppendPendingHeadingLabel();

        // A piece that was written leaves room: 8 KiB of LaTeX fits an empty auxiliary area.
        while (!_buffer.AppendMath(latex))
        {
            if (!Overflow(itemCapReached: true))
            {
                return;
            }
        }
    }

    private static MathNamespace ToMathNamespace(NsClass ns) => ns switch
    {
        NsClass.M => MathNamespace.Math,
        NsClass.W => MathNamespace.HostProperties,
        _ => MathNamespace.Other,
    };
}

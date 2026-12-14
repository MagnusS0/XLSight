using PptSight.Internal.Xml;
using Sight.Common.Equations;
using Sight.Common.Markdown;
using Sight.Common.Xml;

namespace PptSight.Internal.Slides;

/// <summary>
/// Reads one <c>a14:m</c> element (PS-MTH-01) with the shared <see cref="OmmlLatexWriter"/>. Each <c>m:oMath</c> inside it is one equation. The reader hands the equations
/// out one at a time, so nothing but the arena of the writer holds an equation. An equation that passes a limit of the writer becomes plain text, as in DocSight (MD-MTH-06).
/// </summary>
/// <remarks>The reader is not thread safe. It rents the arena of the writer at the first equation.</remarks>
internal sealed class EquationReader : IDisposable
{
    // The longest val attribute that a property reads.
    private const int MaxValueBytes = 64;

    // The marks around an equation in marked text. Cleaned text has no control characters, so a mark never occurs in text.
    public const byte StartMark = 1;
    public const byte EndMark = 2;

    // The most bytes of marked text that one a14:m gives (PS-SMA-02). A node holds at most 1,024 bytes, so more is never read.
    private const int MaxMarkedBytes = OmmlLatexWriter.MaxLatexBytes + 2;

    private readonly OmmlLatexWriter _math = new();
    private readonly byte[] _value = new byte[MaxValueBytes];
    private PooledByteBufferWriter? _decoded;
    private PooledByteBufferWriter? _queued;
    private PooledByteBufferWriter? _marked;
    private OoxmlReader _reader = null!;
    private int _startDepth;
    private int _mathDepth = -1;
    private bool _fallback;
    private bool _hasQueued;
    private bool _finished;

    /// <summary>Gets the marked text of the last <see cref="ReadMarked"/>. It is valid until the next call.</summary>
    public ReadOnlySpan<byte> Marked => _marked is null ? default : _marked.WrittenSpan;

    /// <summary>Gets or sets a value indicating whether <see cref="Marked"/> is the current text event of the diagram reader. The wrapper of that reader clears it before it reads on.</summary>
    public bool MarkedPending { get; set; }

    /// <summary>Starts the reading of the <c>a14:m</c> element that the reader is on. The reader leaves the end event of the element.</summary>
    /// <param name="reader">The reader, on the start event of the element.</param>
    public void Begin(OoxmlReader reader)
    {
        _reader = reader;
        _startDepth = reader.Depth;
        _mathDepth = -1;
        _fallback = false;
        _hasQueued = false;
        _finished = false;
    }

    /// <summary>Finds the next equation or the next plain text, reading on from the last call.</summary>
    /// <param name="bytes">The LaTeX or the text. It is valid until the next call.</param>
    /// <returns>What the bytes are. <see cref="EquationPiece.End"/> after the last piece of the element.</returns>
    public EquationPiece Next(out ReadOnlySpan<byte> bytes)
    {
        bytes = default;
        if (_hasQueued)
        {
            _hasQueued = false;
            bytes = _queued!.WrittenSpan;
            return EquationPiece.Text;
        }

        while (!_finished && _reader.Read())
        {
            switch (_reader.Kind)
            {
                case OoxmlEventKind.Start:
                    if (OnStart(out bytes))
                    {
                        return EquationPiece.Text;
                    }

                    break;
                case OoxmlEventKind.Text when _mathDepth >= 0:
                    EquationPiece piece = OnText(out bytes);
                    if (piece != EquationPiece.End)
                    {
                        return piece;
                    }

                    break;
                case OoxmlEventKind.End:
                    piece = OnEnd(out bytes);
                    if (piece != EquationPiece.End)
                    {
                        return piece;
                    }

                    break;
            }

            if (_finished)
            {
                break;
            }
        }

        _finished = true;
        return EquationPiece.End;
    }

    /// <summary>
    /// Reads the element to its end and gives its content as marked text: each equation is its LaTeX between the marks <c>\u0001</c> and <c>\u0002</c>, two equations are
    /// set off by a space, and the plain text of an equation that passed a limit stands as it is. Marked text is for a reader that has one stream of text (PS-SMA-02).
    /// </summary>
    /// <param name="reader">The reader, on the start event of the element.</param>
    /// <returns><see langword="true"/> when the element gave content, and <see cref="Marked"/> holds it.</returns>
    public bool ReadMarked(OoxmlReader reader)
    {
        _marked ??= new PooledByteBufferWriter();
        _marked.Clear();
        Begin(reader);
        bool previousWasMath = false;
        EquationPiece piece;
        while ((piece = Next(out ReadOnlySpan<byte> bytes)) != EquationPiece.End)
        {
            // The rest is read and dropped, so the reader ends at the end of the element.
            if (_marked.WrittenSpan.Length >= MaxMarkedBytes)
            {
                continue;
            }

            if (piece == EquationPiece.Text)
            {
                AppendPlain(bytes);
                previousWasMath = false;
                continue;
            }

            if (previousWasMath)
            {
                AppendPlain(" "u8, keepControl: true);
            }

            AppendPlain([StartMark], keepControl: true);
            AppendPlain(bytes);
            AppendPlain([EndMark], keepControl: true);
            previousWasMath = true;
        }

        return _marked.WrittenSpan.Length > 0;
    }

    public void Dispose()
    {
        _math.Dispose();
        _decoded?.Dispose();
        _queued?.Dispose();
        _marked?.Dispose();
    }

    // A control character in the bytes becomes a space, so only the marks themselves are marks.
    private void AppendPlain(ReadOnlySpan<byte> bytes, bool keepControl = false)
    {
        Span<byte> destination = _marked!.GetSpan(bytes.Length);
        for (int i = 0; i < bytes.Length; i++)
        {
            destination[i] = bytes[i] < 0x20 && !keepControl ? (byte)' ' : bytes[i];
        }

        _marked.Advance(bytes.Length);
    }

    private bool OnStart(out ReadOnlySpan<byte> bytes)
    {
        bytes = default;
        if (_mathDepth < 0)
        {
            if (_reader.Namespace == NsClass.Math && _reader.LocalName.SequenceEqual("oMath"u8))
            {
                _math.Begin();
                _mathDepth = _reader.Depth;
                _fallback = false;
            }

            return false;
        }

        int length = 0;
        if (_reader.TryGetAttribute(_reader.Namespace, "val"u8, out ReadOnlySpan<byte> raw) || _reader.TryGetAttribute(NsClass.Unbound, "val"u8, out raw))
        {
            length = Utf8XmlText.Decode(raw[..Math.Min(raw.Length, MaxValueBytes)], _value);
        }

        _math.StartElement(ToMathNamespace(_reader.Namespace), _reader.LocalName, _value.AsSpan(0, length));
        return TakeOverflow(default, out bytes);
    }

    private EquationPiece OnText(out ReadOnlySpan<byte> bytes)
    {
        bytes = default;
        ReadOnlySpan<byte> text = _reader.Text;
        if (!_reader.IsCData && Utf8XmlText.NeedsDecoding(text))
        {
            _decoded ??= new PooledByteBufferWriter();
            _decoded.Clear();
            Utf8XmlText.DecodeTo(text, _decoded);
            text = _decoded.WrittenSpan;
        }

        if (_fallback)
        {
            bytes = text;
            return _math.FallbackTextShown ? EquationPiece.Text : EquationPiece.End;
        }

        _math.Text(text);
        return TakeOverflow(text, out bytes) ? EquationPiece.Text : EquationPiece.End;
    }

    private EquationPiece OnEnd(out ReadOnlySpan<byte> bytes)
    {
        bytes = default;
        if (_mathDepth < 0)
        {
            _finished = _reader.Depth == _startDepth;
            return EquationPiece.End;
        }

        if (_reader.Depth != _mathDepth)
        {
            _math.EndElement();
            return TakeOverflow(default, out bytes) ? EquationPiece.Text : EquationPiece.End;
        }

        _mathDepth = -1;
        if (_fallback)
        {
            return EquationPiece.End;
        }

        ReadOnlySpan<byte> latex = _math.Finish();
        if (!_math.Overflowed)
        {
            bytes = latex;
            return latex.IsEmpty ? EquationPiece.End : EquationPiece.Equation;
        }

        return TakeOverflow(default, out bytes) ? EquationPiece.Text : EquationPiece.End;
    }

    // After a limit: the text converted so far and the text of the call that passed it are plain text, and so is every later m:t (MD-MTH-06).
    // The text of the call comes in a piece of its own, so the fragments go first.
    private bool TakeOverflow(ReadOnlySpan<byte> own, out ReadOnlySpan<byte> bytes)
    {
        bytes = default;
        if (!_math.Overflowed || _fallback)
        {
            return false;
        }

        _fallback = true;
        bytes = _math.TakeFragments();
        if (!own.IsEmpty && _math.FallbackTextShown)
        {
            _queued ??= new PooledByteBufferWriter();
            _queued.Clear();
            own.CopyTo(_queued.GetSpan(own.Length));
            _queued.Advance(own.Length);
            if (bytes.IsEmpty)
            {
                bytes = _queued.WrittenSpan;
            }
            else
            {
                _hasQueued = true;
            }
        }

        return !bytes.IsEmpty;
    }

    private static MathNamespace ToMathNamespace(NsClass ns) => ns switch
    {
        NsClass.Math => MathNamespace.Math,
        NsClass.A => MathNamespace.HostProperties,
        _ => MathNamespace.Other,
    };
}

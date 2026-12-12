using DocSight.Internal.Tables;

namespace DocSight.Internal.Markdown;

// Code blocks (MD-BLK-12). The paragraphs of a code run are the entries of one block. A block that fits the hold is written as one unit with a fence that
// is longer than every backtick run in it. A longer block is written as it comes, with a fence that no line of the content can close: every line start is
// checked before one byte of the line is written, and a line that could close the fence makes the writer close the block and open a new one with the other
// fence character.
internal sealed partial class MarkdownBlockWriter : ICodeSink
{
    /// <summary>The longest fence of a streamed block, in characters. It bounds the closing sequence that the gate reserves.</summary>
    public const int MaxFenceLength = 64;

    // Up to three spaces and a run of the fence character that is one short of closing the fence.
    private const int MaxLineStartBytes = 3 + MaxFenceLength;

    // The bytes before a unit that the unit may need for the blank line.
    private const int CodeHeadroom = 1;

    // A streamed unit that reaches this size is offered to the gate at once, so a long run of deferred line ends is not built as one unit.
    private const int CodeUnitFlushBytes = 32 * 1024;

    private readonly CodeContent _codeContent;
    private readonly int _codeHoldBytes;
    private UnitBuffer? _codeHold;
    private UnitBuffer? _codeUnit;
    private bool _codeOpen;
    private bool _codeEntryOpen;
    private bool _codeStreaming;
    private bool _codeOpened;
    private bool _codeRefused;
    private int _codeRun;
    private int _codeLongest;

    // The fence of the streamed block, and the sequence that closes it.
    private byte _fenceChar;
    private int _fenceLength;
    private byte[]? _closing;

    // The start of a line, until it is known that the line cannot close the fence.
    private readonly byte[] _lineStart = new byte[MaxLineStartBytes];
    private int _lineStartLength;
    private int _lineStartSpaces;
    private int _lineStartRun;
    private bool _atLineStart;

    /// <summary>Renders the code of a table cell as a code span (MD-TBL-05). Line ends are spaces. The span stays valid until the next call.</summary>
    /// <param name="code">The content of the block, trimmed.</param>
    /// <returns>The span.</returns>
    public ReadOnlySpan<byte> RenderCellCode(ReadOnlySpan<byte> code)
    {
        _cellUnit.Clear();
        CellCodeSpan.Write(code, _cellUnit);
        return _cellUnit.Written;
    }

    private bool WriteCodePiece(InlineBuffer buffer, int itemCount, in ParagraphInfo info, bool isLast)
    {
        if (!_codeOpen)
        {
            BeginCode();
        }

        if (!_codeEntryOpen)
        {
            _codeContent.BeginEntry();
            _codeEntryOpen = true;
        }

        _codeContent.AddItems(buffer, itemCount, tabs: true);
        bool written = !_codeStreaming || (!_codeRefused && SubmitCodeUnit(closesBlock: false));
        if (isLast)
        {
            _codeEntryOpen = false;
        }

        return written;
    }

    // The first paragraph of a run starts the block. A quote that is open ends here (MD-BLK-11).
    private void BeginCode()
    {
        EndQuote();
        _codeOpen = true;
        _codeOpened = false;
        _codeRefused = false;
        _codeStreaming = false;
        _codeRun = 0;
        _codeLongest = 0;
        _codeHold ??= new UnitBuffer();
        _codeHold.Clear();
    }

    // The content of the block, in order (ICodeSink). The hold takes it until the hold is full. Then the block streams.
    bool ICodeSink.Content(ReadOnlySpan<byte> content)
    {
        if (_codeRefused)
        {
            return false;
        }

        if (_codeStreaming)
        {
            return StreamAndFlush(content);
        }

        int room = _codeHoldBytes - _codeHold!.Length;
        if (content.Length <= room)
        {
            HoldCode(content);
            return true;
        }

        // The hold is filled to the byte, so the fence of the block does not depend on how the text came in.
        int take = room;
        while (take > 0 && (content[take] & 0xC0) == 0x80)
        {
            take--;
        }

        HoldCode(content[..take]);
        StartStreaming();
        return StreamAndFlush(content[take..]);
    }

    // Streams the content, and offers the unit to the gate when it is large. A refused unit stops the block.
    private bool StreamAndFlush(ReadOnlySpan<byte> content)
    {
        StreamCode(content);
        if (_codeUnit!.Length >= CodeUnitFlushBytes && !SubmitCodeUnit(closesBlock: false))
        {
            _codeRefused = true;
        }

        return !_codeRefused;
    }

    private void HoldCode(ReadOnlySpan<byte> content)
    {
        foreach (byte b in content)
        {
            _codeRun = b == (byte)'`' ? _codeRun + 1 : 0;
            if (_codeRun > _codeLongest)
            {
                _codeLongest = _codeRun;
            }
        }

        _codeHold!.Write(content);
    }

    // Opens the fence of a block that does not fit the hold, and writes what the hold has through the check of the line starts.
    private void StartStreaming()
    {
        _codeStreaming = true;
        _codeUnit ??= new UnitBuffer();
        _codeUnit.Clear();
        _codeUnit.Reserve(CodeHeadroom);
        _fenceChar = (byte)'`';
        _fenceLength = Math.Clamp(_codeLongest + 1, 3, MaxFenceLength);
        _closing = MakeClosing(_fenceChar, _fenceLength);
        _codeUnit.Write(_closing);
        _atLineStart = true;
        _lineStartLength = 0;
        _lineStartSpaces = 0;
        _lineStartRun = 0;
        StreamCode(_codeHold!.Written);
        _codeHold.Clear();
    }

    private static byte[] MakeClosing(byte fence, int length)
    {
        byte[] closing = new byte[length + 1];
        closing.AsSpan(0, length).Fill(fence);
        closing[length] = (byte)'\n';
        return closing;
    }

    // Writes content into the unit of the streamed block. The start of a line waits until the line is known not to close the fence: after up to three
    // spaces, a run of the fence character that reaches the length of the fence could close it (CommonMark, fenced code blocks), whatever follows the run.
    private void StreamCode(ReadOnlySpan<byte> bytes)
    {
        UnitBuffer unit = _codeUnit!;
        int i = 0;
        while (i < bytes.Length)
        {
            if (!_atLineStart)
            {
                int end = bytes[i..].IndexOf((byte)'\n');
                if (end < 0)
                {
                    unit.Write(bytes[i..]);
                    return;
                }

                unit.Write(bytes.Slice(i, end + 1));
                i += end + 1;
                _atLineStart = true;
                continue;
            }

            byte b = bytes[i++];
            if (b == (byte)'\n')
            {
                ReleaseLineStart();
                unit.WriteByte(b);
            }
            else if (b == (byte)' ' && _lineStartRun == 0 && _lineStartSpaces < 3)
            {
                _lineStart[_lineStartLength++] = b;
                _lineStartSpaces++;
            }
            else if (b == _fenceChar)
            {
                _lineStart[_lineStartLength++] = b;
                if (++_lineStartRun >= _fenceLength)
                {
                    SwitchFence();
                    ReleaseLineStart();
                    _atLineStart = false;
                }
            }
            else
            {
                ReleaseLineStart();
                unit.WriteByte(b);
                _atLineStart = false;
            }
        }
    }

    private void ReleaseLineStart()
    {
        if (_lineStartLength > 0)
        {
            _codeUnit!.Write(_lineStart.AsSpan(0, _lineStartLength));
        }

        _lineStartLength = 0;
        _lineStartSpaces = 0;
        _lineStartRun = 0;
    }

    // The line that waits starts with a run of the fence character that could close the fence. The block ends here and a new one opens with the other
    // character, which that line cannot close however long its run is. The new fence has three characters, so the closing sequence stays short.
    private void SwitchFence()
    {
        UnitBuffer unit = _codeUnit!;
        unit.Write(_closing);
        unit.WriteByte((byte)'\n');
        _fenceChar = _fenceChar == (byte)'`' ? (byte)'~' : (byte)'`';
        _fenceLength = 3;
        _closing = MakeClosing(_fenceChar, _fenceLength);
        unit.Write(_closing);
    }

    // Offers the unit of the streamed block to the gate. The unit with the opening fence starts the block.
    private bool SubmitCodeUnit(bool closesBlock)
    {
        UnitBuffer unit = _codeUnit!;
        if (unit.Length <= CodeHeadroom)
        {
            return true;
        }

        bool opens = !_codeOpened;
        int firstByte = CodeHeadroom;
        if (opens && Position > 0)
        {
            unit.Overwrite(0, "\n"u8);
            firstByte = 0;
        }

        if (closesBlock)
        {
            _closing = null;
        }

        ReadOnlySpan<byte> bytes = unit.Written[firstByte..];
        bool ok = SendUnit(bytes, bytes[^1] == (byte)'\n', startsBlock: opens, continuesQuote: false);
        unit.Clear();
        unit.Reserve(CodeHeadroom);
        if (opens)
        {
            _codeOpened = true;
            BreakList();
        }

        return ok;
    }

    /// <summary>Ends the code block that is open: the held block is written as one unit, and a streamed block gets its closing fence.</summary>
    /// <returns><see langword="false"/> when the gate refused the unit.</returns>
    public bool EndCode()
    {
        if (!_codeOpen)
        {
            return true;
        }

        _codeEntryOpen = false;
        bool anyText = _codeContent.HasText;
        _codeContent.Reset();
        bool ok = true;
        if (_codeStreaming && _codeRefused)
        {
            ok = false;
        }
        else if (_codeStreaming)
        {
            bool lineOpen = !_atLineStart || _lineStartLength > 0;
            ReleaseLineStart();
            if (lineOpen)
            {
                _codeUnit!.WriteByte((byte)'\n');
            }

            _codeUnit!.Write(_closing);
            ok = SubmitCodeUnit(closesBlock: true);
        }
        else if (anyText)
        {
            ok = WriteHeldCode();
        }

        _closing = null;
        _codeOpen = false;
        _codeStreaming = false;
        _codeHold?.Clear();
        return ok;
    }

    // A block that fits the hold is one unit: the fence, the lines, the fence. The fence is longer than the longest backtick run (anydoc: backtick_fence).
    private bool WriteHeldCode()
    {
        _codeUnit ??= new UnitBuffer();
        _codeUnit.Clear();
        _codeUnit.Reserve(CodeHeadroom);
        int length = Math.Max(3, _codeLongest + 1);
        byte[] fence = MakeClosing((byte)'`', length);
        _codeUnit.Write(fence);
        _codeUnit.Write(_codeHold!.Written);
        _codeUnit.WriteByte((byte)'\n');
        _codeUnit.Write(fence);
        _atLineStart = true;
        return SubmitCodeUnit(closesBlock: true);
    }

    private void ResetCode()
    {
        _codeOpen = false;
        _codeEntryOpen = false;
        _codeStreaming = false;
        _codeRefused = false;
        _closing = null;
        _lineStartLength = 0;
        _codeContent.Reset();
        _codeHold?.Clear();
    }
}

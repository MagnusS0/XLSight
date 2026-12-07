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

    private readonly CodeContent _codeContent;
    private readonly int _codeHoldBytes;
    private UnitBuffer? _codeHold;
    private UnitBuffer? _codeUnit;
    private bool _codeOpen;
    private bool _codeEntryOpen;
    private bool _codeStreaming;
    private bool _codeOpened;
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

    // Recorder only: the entries that anydoc reads as code. A paragraph that only the default style makes code is a plain paragraph there (MD-BLK-13).
    private bool _codeHasDefault;
    private bool _codeEntryIsAnydoc;
    private bool _codeLastIsAnydoc;
    private bool _codeRunHasText;
    private int _codeAnydocBlocks;
    private int _codeDefaultParagraphs;

    /// <summary>Gets a value indicating whether a code block is open.</summary>
    public bool CodeOpen => _codeOpen;

    /// <summary>Renders the code of a table cell as a code span (MD-TBL-05). Line ends are spaces. The span stays valid until the next call.</summary>
    /// <param name="code">The content of the block, trimmed.</param>
    /// <returns>The span.</returns>
    public ReadOnlySpan<byte> RenderCellCode(ReadOnlySpan<byte> code)
    {
        _cellUnit.Clear();
        _cellUnit.Tally?.SetCell(true);
        CellCodeSpan.Write(code, _cellUnit);
        _cellUnit.Tally?.SetCell(false);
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
            _codeEntryIsAnydoc = !info.NotAnydocBlock;
        }

        _codeContent.AddItems(buffer, itemCount, tabs: true);
        bool written = !_codeStreaming || SubmitCodeUnit(closesBlock: false);
        if (isLast)
        {
            _codeEntryOpen = false;
            if (_recorder is not null)
            {
                NoteCodeEntry();
            }
        }

        return written;
    }

    // The first paragraph of a run starts the block. A quote that is open ends here (MD-BLK-11).
    private void BeginCode()
    {
        EndQuote();
        _codeOpen = true;
        _codeOpened = false;
        _codeStreaming = false;
        _codeRun = 0;
        _codeLongest = 0;
        _codeHold ??= new UnitBuffer();
        _codeHold.Clear();
        _codeHasDefault = false;
        _codeLastIsAnydoc = false;
        _codeRunHasText = false;
        _codeAnydocBlocks = 0;
        _codeDefaultParagraphs = 0;
    }

    // The content of the block, in order (ICodeSink). The hold takes it until the hold is full. Then the block streams.
    void ICodeSink.Content(ReadOnlySpan<byte> content)
    {
        if (_codeStreaming)
        {
            StreamCode(content);
            return;
        }

        int room = _codeHoldBytes - _codeHold!.Length;
        if (content.Length <= room)
        {
            HoldCode(content);
            return;
        }

        // The hold is filled to the byte, so the fence of the block does not depend on how the text came in.
        int take = room;
        while (take > 0 && (content[take] & 0xC0) == 0x80)
        {
            take--;
        }

        HoldCode(content[..take]);
        StartStreaming();
        StreamCode(content[take..]);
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
        _recorder?.Structure("MD-BLK-12", "code_fenced", 1);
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
        long offset = Position;
        if (opens && Position > 0)
        {
            unit.Overwrite(0, "\n"u8);
            firstByte = 0;
            offset++;
        }

        if (closesBlock)
        {
            _closing = null;
        }

        var info = new ParagraphInfo(0, Block: BlockStyle.Code);
        ReadOnlySpan<byte> bytes = unit.Written[firstByte..];
        bool ok = SendUnit(bytes, info, bytes[^1] == (byte)'\n', opens ? new UnitStart(offset, ContinuesQuote: false, BlockStyle.Code) : null);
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
        if (_codeStreaming)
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
        ReportCodeRun(anyText);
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
        _closing = null;
        _lineStartLength = 0;
        _codeContent.Reset();
        _codeHold?.Clear();
    }

    // Recorder only: follows the runs of entries that anydoc reads as code.
    private void NoteCodeEntry()
    {
        bool hasText = _codeContent.EntryHasText;
        if (_codeEntryIsAnydoc)
        {
            if (!_codeLastIsAnydoc)
            {
                _codeRunHasText = false;
            }

            _codeRunHasText |= hasText;
            _codeLastIsAnydoc = true;
            return;
        }

        _codeHasDefault = true;
        CloseAnydocRun();
        if (hasText)
        {
            _codeDefaultParagraphs++;
        }
    }

    private void CloseAnydocRun()
    {
        if (_codeLastIsAnydoc && _codeRunHasText)
        {
            _codeAnydocBlocks++;
        }

        _codeLastIsAnydoc = false;
        _codeRunHasText = false;
    }

    // anydoc writes one code block for each run of paragraphs that it reads as code and that has text. This writer writes one for the whole run.
    private void ReportCodeRun(bool anyText)
    {
        if (_recorder is null || !_codeHasDefault || _capture is not null)
        {
            return;
        }

        CloseAnydocRun();
        int delta = (anyText ? 1 : 0) - _codeAnydocBlocks;
        if (delta != 0)
        {
            _recorder.Structure("MD-BLK-13", "code_fenced", delta);
        }

        if (_codeDefaultParagraphs != 0)
        {
            _recorder.Structure("MD-BLK-13", "paragraphs", -_codeDefaultParagraphs);
        }
    }
}

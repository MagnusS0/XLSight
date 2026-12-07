using System.Text;
using DocSight.Internal.Markdown;

namespace DocSight.Internal.Tables;

// Code in a table cell (MD-TBL-05). The paragraphs of a code run are the lines of one code span, written at the next block of another kind and at the end of
// the cell. A run that is longer than the part size is written as one span for each part, and the parts are further blocks of the cell.
internal sealed partial class TableWriter : ICodeSink
{
    private CodeContent? _cellContent;
    private byte[] _cellCode = [];
    private int _cellCodeLength;
    private int _cellCodePart;
    private bool _cellCodeOpen;
    private bool _cellCodeEntryOpen;
    private int _cellCodeFrame;

    // Adds a paragraph of a code run to the cell.
    private void AppendCellCode(int index, InlineBuffer buffer, int itemCount, bool isLast)
    {
        if (!_cellCodeOpen)
        {
            _cellContent ??= new CodeContent(this);
            _cellContent.Reset();
            _cellCodeLength = 0;
            _cellCodeOpen = true;
            _cellCodeFrame = index;
        }

        if (!_cellCodeEntryOpen)
        {
            _cellContent!.BeginEntry();
            _cellCodeEntryOpen = true;
        }

        _cellContent!.AddItems(buffer, itemCount, tabs: false);
        if (isLast)
        {
            _cellCodeEntryOpen = false;
        }
    }

    // The content of the run, in order (ICodeSink). A part that reaches the part size is written as a span.
    void ICodeSink.Content(ReadOnlySpan<byte> content)
    {
        while (!content.IsEmpty && !Stopped)
        {
            int room = _cellCodePart - _cellCodeLength;
            if (content.Length <= room)
            {
                AppendCellCodeBytes(content);
                return;
            }

            // The part is full. The span ends at the last line end in the part, or at the end of the part.
            AppendCellCodeBytes(content[..room]);
            content = content[room..];
            int cut = _cellCode.AsSpan(0, _cellCodeLength).LastIndexOf((byte)'\n');
            int keep = cut >= 0 ? _cellCodeLength - cut - 1 : 0;
            while (keep > 0 && keep < _cellCodeLength && (_cellCode[_cellCodeLength - keep] & 0xC0) == 0x80)
            {
                keep--;
            }

            WriteCellCodeSpan(_cellCodeFrame, _cellCode.AsSpan(0, _cellCodeLength - keep));
            _cellCode.AsSpan(_cellCodeLength - keep, keep).CopyTo(_cellCode);
            _cellCodeLength = keep;
        }
    }

    private void AppendCellCodeBytes(ReadOnlySpan<byte> bytes)
    {
        if (_cellCode.Length < _cellCodeLength + bytes.Length)
        {
            Array.Resize(ref _cellCode, Math.Min(_cellCodePart, Math.Max(_cellCode.Length * 2, _cellCodeLength + bytes.Length)));
        }

        bytes.CopyTo(_cellCode.AsSpan(_cellCodeLength));
        _cellCodeLength += bytes.Length;
    }

    // Ends the run of code in the cell: the rest of the content is the last span.
    private void FlushCellCode(int index)
    {
        if (!_cellCodeOpen)
        {
            return;
        }

        _cellCodeOpen = false;
        _cellCodeEntryOpen = false;
        _cellContent!.Reset();
        if (_cellCodeLength > 0 && !Stopped)
        {
            WriteCellCodeSpan(index, _cellCode.AsSpan(0, _cellCodeLength));
        }

        _cellCodeLength = 0;
    }

    private void WriteCellCodeSpan(int index, ReadOnlySpan<byte> code)
    {
        code = TrimWhiteSpace(code);
        if (code.IsEmpty)
        {
            return;
        }

        ReadOnlySpan<byte> span = _writer.RenderCellCode(code);
        if (!AppendCellText(index, span, startsBlock: true))
        {
            Stopped = true;
        }

        SettleCellTally(index);
    }

    private static ReadOnlySpan<byte> TrimWhiteSpace(ReadOnlySpan<byte> text)
    {
        while (!text.IsEmpty && System.Text.Rune.DecodeFromUtf8(text, out Rune first, out int consumed) == System.Buffers.OperationStatus.Done && Rune.IsWhiteSpace(first))
        {
            text = text[consumed..];
        }

        while (!text.IsEmpty && Rune.DecodeLastFromUtf8(text, out Rune last, out int consumed) == System.Buffers.OperationStatus.Done && Rune.IsWhiteSpace(last))
        {
            text = text[..^consumed];
        }

        return text;
    }
}

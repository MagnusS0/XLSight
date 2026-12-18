using System.Buffers;
using System.Runtime.InteropServices;
using Sight.Common.Text;

namespace Sight.Common.Markdown;

/// <summary>
/// The only code that writes to the caller's <see cref="IBufferWriter{T}"/>. It enforces
/// <c>MaxOutputBytes</c> (MD-DOC-06): it writes the truncation notice when the document does not fit, and it
/// never writes a unit in part.
/// </summary>
/// <remarks>
/// <para>
/// A unit that another unit follows must fit together with a blank line and the notice, because the
/// notice would follow it. The last unit of a document needs only to fit itself. The gate cannot tell
/// the two cases apart when a unit arrives, so it holds back the newest units until it can. It commits a
/// held unit as soon as the unit fits with the notice and another unit follows. A unit that does not fit
/// with the notice stays held, with the units after it, until the document ends or the held units no longer
/// fit together in the space that is left. The held units then either fit and are all committed, or they
/// are dropped and the notice follows the last committed unit. A document that fits the limit is therefore
/// never truncated.
/// </para>
/// <para>
/// The held units never exceed the space left under the limit, and a unit is held only when it does not fit with the notice,
/// so the held bytes stay below the size of one unit plus the notice. Held units are not part of
/// <see cref="Committed"/>, and <see cref="Position"/> counts them.
/// </para>
/// <para>
/// While a line prefix is active (<see cref="BeginLinePrefix"/>), the gate inserts it into each unit as the gate copies the unit: the first
/// text of the first non-empty line, and indent spaces before each later non-empty line. This is how a footnote definition gets its
/// <c>[^n]: </c> and its continuation indent without a change to the code that builds the units. Every length that the gate compares with the
/// limit is the length after the insertion, so a cut never falls between a prefix and its text (MD-DOC-06).
/// </para>
/// <para>
/// The text of the notice comes from a <see cref="NoticeFormatter"/>. The gate reserves its maximum length wherever it tests whether a unit fits,
/// and asks it to write the real notice at the cut. Each unit carries the tag that was set with <see cref="SetUnitTag"/> when it arrived.
/// The notice receives the tag of the first unit that the cut dropped, so a consumer can name the place where the output ends.
/// </para>
/// <para>
/// A unit of a table row that leaves a cell open reserves the two closing bytes <c> |</c> next to the notice, and a cut writes
/// them before the notice.
/// </para>
/// <para>
/// A streamed code block leaves a fence open (MD-BLK-12). The writer gives the gate the closing sequence of the fence with
/// <see cref="SetClosing"/>: the fence and a line end, at most <see cref="MaxClosingBytes"/> bytes after the line prefix. Each unit that is held keeps the
/// sequence that was set when it arrived. The sequence starts a line, so the gate writes it as a unit is written: after a line end when the unit did not
/// end its line, and through the line prefix of the open note definition. The length that the gate compares with the limit is that expanded length, so
/// a cut after any unit leaves the fence closed, inside the definition, and the notice follows outside it (MD-DOC-06).
/// </para>
/// </remarks>
internal sealed class OutputGate : IDisposable
{
    /// <summary>
    /// The most bytes of the text that <see cref="BeginLinePrefix"/> takes. A note prefix such as <c>[^16384]: </c> is 10 bytes. A comment prefix
    /// holds an author of at most 256 escaped bytes and stays below 300 bytes.
    /// </summary>
    public const int MaxPrefixBytes = 320;

    /// <summary>The most bytes of a closing sequence that <see cref="SetClosing"/> takes, before the gate adds a line end and the line prefix.</summary>
    public const int MaxClosingBytes = 96;

    private static ReadOnlySpan<byte> CellClosing => " |"u8;

    private readonly long _maxBytes;
    private readonly NoticeFormatter _formatter;
    private readonly int _noticeMaxLength;
    private int _unitTag;
    private bool _holdNext;
    private IBufferWriter<byte>? _sink;
    private bool _midLine;
    private bool _cellOpen;

    // The closing sequence that the units from now on carry, and the sequence of the unit that was committed last.
    private byte[]? _closing;
    private byte[]? _committedClosing;

    private byte[] _heldBytes = [];
    private int _heldLength;
    private int _heldStart;
    private HeldUnit[] _held = new HeldUnit[4];
    private int _heldCount;
    private int _heldFirst;

    // The line prefix of the definition that is written (MD-NOTE-03). The first line gets _prefixFirst, later lines get _prefixIndent spaces.
    private readonly byte[] _prefixFirst = new byte[MaxPrefixBytes];
    private int _prefixFirstLength;
    private int _prefixIndent;
    private bool _prefixActive;
    private bool _prefixPending;
    private bool _prefixCountsAsBlock;
    private bool _prefixAtLineStart;

    /// <summary>Creates a gate with a byte limit.</summary>
    /// <param name="maxBytes">The most bytes of output, including the notice.</param>
    /// <param name="notice">Writes the truncation notice. The gate reserves <see cref="NoticeFormatter.MaxLength"/> bytes for it.</param>
    public OutputGate(long maxBytes, NoticeFormatter notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        _maxBytes = maxBytes;
        _formatter = notice;
        _noticeMaxLength = notice.MaxLength;
    }

    /// <summary>Gets the number of bytes written to the sink so far, notice included.</summary>
    public long Committed { get; private set; }

    /// <summary>Gets the number of bytes accepted so far: the committed bytes and the units held back.</summary>
    public long Position => Committed + _heldLength;

    public int CommittedBlocks { get; private set; }

    /// <summary>Gets the number of bytes committed since the last <see cref="Attach"/>.</summary>
    public long CommittedSinceAttach { get; private set; }

    /// <summary>Gets the exception that the caller's writer threw, or <see langword="null"/>. It tells a failure of the caller from a failure of the converter.</summary>
    public Exception? SinkFailure { get; private set; }

    public bool Truncated { get; private set; }

    /// <summary>
    /// Gets the tag (<see cref="SetUnitTag"/>) of the first unit that the cut dropped, or -1 when the output was not cut. A cut that
    /// drops no unit, because the notice has to take the space of a committed unit, still reports the tag of the unit that the gate refused.
    /// </summary>
    public int CutTag { get; private set; } = -1;

    /// <summary>Gets the tag of the unit that was committed last, or -1 when no unit was committed.</summary>
    public int LastCommittedTag { get; private set; } = -1;

    /// <summary>Sets the tag that the units from now on carry. The notice names the tag of the first unit that a cut drops. The default is 0.</summary>
    /// <param name="tag">The tag, such as the number of the page or section that the units belong to.</param>
    public void SetUnitTag(int tag) => _unitTag = tag;

    /// <summary>
    /// Marks the next unit as a heading that the gate keeps with the unit after it, when that unit has the same tag. The gate commits the
    /// two together or drops the two together, so a cut never leaves the heading as the last unit of its section.
    /// </summary>
    public void HoldNextUnitWithFollowing() => _holdNext = true;

    public void Attach(IBufferWriter<byte> sink)
    {
        _sink = sink;
        CommittedSinceAttach = 0;
    }

    /// <summary>
    /// Sets the sequence that closes the construct that the units from now on leave open: the closing fence of a code block and a line end. It starts a line. An
    /// output cut after one of these units writes it before the notice, through the line prefix. A <see langword="null"/> value says that no construct is open.
    /// </summary>
    /// <param name="closing">The sequence, at most <see cref="MaxClosingBytes"/> bytes, ending with a line end. The gate keeps the array, so the caller does not change it.</param>
    public void SetClosing(byte[]? closing)
    {
        if (closing is not null && closing.Length > MaxClosingBytes)
        {
            throw new ArgumentException("The closing sequence is too long.", nameof(closing));
        }

        _closing = closing;
    }

    /// <summary>Starts a line prefix: the units that follow get <paramref name="first"/> before the first byte of their first non-empty line, and <paramref name="indent"/> spaces before each later non-empty line.</summary>
    /// <param name="first">The text of the first line, at most <see cref="MaxPrefixBytes"/> bytes.</param>
    /// <param name="indent">The number of spaces before a later line.</param>
    /// <param name="countsAsBlock">Whether the first text of the prefix is a block of its own, such as a heading: the unit that takes it then counts one more block.</param>
    public void BeginLinePrefix(ReadOnlySpan<byte> first, int indent, bool countsAsBlock = false)
    {
        if (first.Length > MaxPrefixBytes)
        {
            throw new ArgumentException("The prefix is too long.", nameof(first));
        }

        first.CopyTo(_prefixFirst);
        _prefixFirstLength = first.Length;
        _prefixIndent = indent;
        _prefixCountsAsBlock = countsAsBlock;
        _prefixActive = true;
        _prefixPending = true;
        _prefixAtLineStart = true;
    }

    /// <summary>Ends the line prefix.</summary>
    /// <returns><see langword="true"/> when no unit had a non-empty line, so the first text of the prefix was never written.</returns>
    public bool EndLinePrefix()
    {
        bool pending = _prefixActive && _prefixPending;
        _prefixActive = false;
        _prefixPending = false;
        return pending;
    }

    /// <summary>Offers a flush unit.</summary>
    /// <param name="unit">The bytes of the unit.</param>
    /// <param name="endsLine">Whether the unit ends with a line end. A unit that does not is a piece in the middle of a paragraph.</param>
    /// <param name="startsBlock">Whether a block starts in this unit.</param>
    /// <param name="opensCell">
    /// Whether a table cell and its row are still open after the unit. A cut after such a unit first writes the closing
    /// bytes <c> |</c> (MD-DOC-06).
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the gate accepted the unit. <see langword="false"/> when the held units
    /// cannot all fit: the gate then wrote the notice (if it fits) and takes no further units.
    /// </returns>
    public bool Submit(ReadOnlySpan<byte> unit, bool endsLine, bool startsBlock, bool opensCell = false)
    {
        if (Truncated)
        {
            return false;
        }

        Hold(unit, endsLine, startsBlock, opensCell);
        while (_heldCount >= 2 && FirstFits())
        {
            CommitFirst();
        }

        if (Committed + _heldLength > _maxBytes)
        {
            Cut();
            return false;
        }

        return true;
    }

    /// <summary>Ends the document: commits the held units if they fit, or cuts the output.</summary>
    /// <param name="closeOpenConstructs">
    /// Whether reading stopped on an error. The gate then also closes an open table cell and row (MD-LIM-05) and, to make room for the
    /// closing bytes, drops the newest held units that leave a cell open when they do not fit with them.
    /// </param>
    public void Finish(bool closeOpenConstructs = false)
    {
        if (Truncated)
        {
            return;
        }

        if (_heldCount > 0)
        {
            if (Committed + _heldLength > _maxBytes)
            {
                Cut();
                return;
            }

            if (closeOpenConstructs)
            {
                DropHeldUnitsThatLeaveNoRoomToClose();
            }

            while (_heldCount > 0)
            {
                CommitFirst();
            }
        }

        if (closeOpenConstructs && _cellOpen)
        {
            Write(CellClosing);
            Write("\n"u8);
            _cellOpen = false;
            _midLine = false;
        }

        if (closeOpenConstructs && _committedClosing is not null)
        {
            WriteClosing();
            _midLine = false;
        }
    }

    // The closing bytes of a cell are a space, a pipe and a line end.
    private void DropHeldUnitsThatLeaveNoRoomToClose()
    {
        while (_heldCount > 0)
        {
            HeldUnit last = _held[_heldFirst + _heldCount - 1];
            bool leavesRoom = Committed + _heldLength + last.ClosingLength <= _maxBytes;
            if ((!last.OpenCell || Committed + _heldLength + CellClosing.Length + 1 <= _maxBytes) && leavesRoom)
            {
                return;
            }

            _heldCount--;
            _heldLength -= last.Length;
        }
    }

    public void Dispose()
    {
        PooledArray.Release(ref _heldBytes);
        _heldLength = 0;
        _heldCount = 0;
    }

    // True when the first held unit can be committed. A heading that has to stay with the unit after it needs room for the whole chain of
    // units that hold the next one (a section heading, a sub-heading, the first paragraph under it). While the end of the chain has
    // not arrived, the first unit waits.
    private bool FirstFits()
    {
        int end = _heldFirst;
        int lengthBefore = 0;
        while (_held[end].HoldsNext)
        {
            if (end + 1 == _heldFirst + _heldCount)
            {
                return false;
            }

            if (_held[end + 1].Tag != _held[end].Tag)
            {
                break;
            }

            lengthBefore += _held[end].Length;
            end++;
        }

        return FitsWithNotice(_held[end], lengthBefore);
    }

    // True when the unit, a blank line and the notice fit after the committed bytes.
    // A unit that leaves a fence open needs the closing sequence, which ends its own line, so only the blank line is added.
    private bool FitsWithNotice(in HeldUnit unit, int lengthBefore) =>
        _maxBytes - Committed - lengthBefore - unit.Length >= _noticeMaxLength + (unit.ClosingLength > 0 ? 1 + unit.ClosingLength : unit.EndsLine ? 1 : 2) + (unit.OpenCell ? CellClosing.Length : 0);

    private void Hold(ReadOnlySpan<byte> unit, bool endsLine, bool startsBlock, bool opensCell)
    {
        if (_heldFirst + _heldCount == _held.Length)
        {
            // Move the live entries to the front before growing, so the array stays small.
            Array.Copy(_held, _heldFirst, _held, 0, _heldCount);
            _heldFirst = 0;
            if (_heldCount == _held.Length)
            {
                Array.Resize(ref _held, _held.Length * 2);
            }
        }

        int length = _prefixActive ? ExpandPrefix(unit, default) : unit.Length;
        bool prefixPending = _prefixActive && _prefixPending;
        int needed = _heldLength + length;
        if (_heldStart + needed > _heldBytes.Length)
        {
            // Move the unwritten bytes to the front of an array that is large enough.
            byte[] target = _heldBytes.Length >= needed ? _heldBytes : ArrayPool<byte>.Shared.Rent(Math.Max(needed, 4096));
            _heldBytes.AsSpan(_heldStart, _heldLength).CopyTo(target);
            if (!ReferenceEquals(target, _heldBytes) && _heldBytes.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(_heldBytes);
            }

            _heldBytes = target;
            _heldStart = 0;
        }

        if (_prefixActive)
        {
            ExpandPrefix(unit, _heldBytes.AsSpan(_heldStart + _heldLength));
        }
        else
        {
            unit.CopyTo(_heldBytes.AsSpan(_heldStart + _heldLength));
        }

        int blocks = (startsBlock ? 1 : 0) + (prefixPending && !_prefixPending && _prefixCountsAsBlock ? 1 : 0);
        int closingLength = _closing is null ? 0 : (endsLine ? 0 : 1) + ClosingIndent() + _closing.Length;
        _held[_heldFirst + _heldCount++] = new HeldUnit(length, endsLine, blocks, opensCell, _closing, closingLength, _unitTag, _holdNext);
        _holdNext = false;
        _heldLength = needed;
    }

    // Returns the length of the unit with the line prefix. A destination that is not empty also receives the bytes and the state moves on. Without a
    // destination the method only counts and changes nothing.
    private int ExpandPrefix(ReadOnlySpan<byte> unit, Span<byte> destination)
    {
        bool write = !destination.IsEmpty;
        bool atLineStart = _prefixAtLineStart;
        bool pending = _prefixPending;
        int length = 0;
        int position = 0;
        while (position < unit.Length)
        {
            int lineEnd = unit[position..].IndexOf((byte)'\n');
            int segment = lineEnd < 0 ? unit.Length - position : lineEnd + 1;
            bool blank = lineEnd == 0;
            if (atLineStart && !blank)
            {
                if (pending)
                {
                    if (write)
                    {
                        _prefixFirst.AsSpan(0, _prefixFirstLength).CopyTo(destination[length..]);
                    }

                    length += _prefixFirstLength;
                    pending = false;
                }
                else
                {
                    if (write)
                    {
                        destination.Slice(length, _prefixIndent).Fill((byte)' ');
                    }

                    length += _prefixIndent;
                }
            }

            if (write)
            {
                unit.Slice(position, segment).CopyTo(destination[length..]);
            }

            length += segment;
            position += segment;
            atLineStart = lineEnd >= 0;
        }

        if (write)
        {
            _prefixAtLineStart = atLineStart;
            _prefixPending = pending;
        }

        return length;
    }

    // The spaces that start the line of a closing sequence: the indent of the definition that is open. The unit before the closing has written the first
    // text of the definition, so the closing line never gets it.
    private int ClosingIndent() => _prefixActive ? _prefixIndent : 0;

    // Writes the closing sequence of the unit that was committed last: a line end when its line is open, the indent of the definition, the sequence.
    private void WriteClosing()
    {
        byte[] closing = _committedClosing!;
        if (_midLine)
        {
            Write("\n"u8);
        }

        Span<byte> line = stackalloc byte[MaxClosingBytes + MaxPrefixBytes + 1];
        int indent = ClosingIndent();
        line[..indent].Fill((byte)' ');
        closing.CopyTo(line[indent..]);
        Write(line[..(indent + closing.Length)]);
        _committedClosing = null;
    }

    private void CommitFirst()
    {
        HeldUnit unit = _held[_heldFirst++];
        _heldCount--;
        _committedClosing = unit.Closing;
        LastCommittedTag = unit.Tag;
        CommittedBlocks += unit.Blocks;

        Write(_heldBytes.AsSpan(_heldStart, unit.Length));
        _midLine = !unit.EndsLine;
        _cellOpen = unit.OpenCell;
        _heldLength -= unit.Length;
        _heldStart += unit.Length;
        if (_heldCount == 0)
        {
            _heldFirst = 0;
            _heldStart = 0;
        }
    }

    // Drops the held units and writes the notice after the committed bytes, if it fits.
    private void Cut()
    {
        Truncated = true;
        CutTag = _heldCount > 0 ? _held[_heldFirst].Tag : _unitTag;
        _heldCount = 0;
        _heldFirst = 0;
        _heldLength = 0;
        _heldStart = 0;
        int closing = _cellOpen ? CellClosing.Length : 0;
        int fence = _committedClosing is null ? 0 : (_midLine ? 1 : 0) + ClosingIndent() + _committedClosing.Length;
        int separator = (_midLine && _committedClosing is null ? 1 : 0) + (Committed > 0 ? 1 : 0);
        if (_maxBytes - Committed < closing + fence + separator + _noticeMaxLength)
        {
            return;
        }

        if (_cellOpen)
        {
            Write(CellClosing);
            _cellOpen = false;
        }

        if (_committedClosing is not null)
        {
            WriteClosing();
            _midLine = false;
        }

        for (int i = 0; i < separator; i++)
        {
            Write("\n"u8);
        }

        byte[] notice = ArrayPool<byte>.Shared.Rent(_noticeMaxLength);
        try
        {
            Write(notice.AsSpan(0, _formatter.Write(notice, _maxBytes, CutTag)));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(notice);
        }
    }

    private void Write(ReadOnlySpan<byte> bytes)
    {
        if (_sink is null)
        {
            throw new InvalidOperationException("The gate has no writer attached.");
        }

        try
        {
            bytes.CopyTo(_sink.GetSpan(bytes.Length));
            _sink.Advance(bytes.Length);
        }
        catch (Exception ex)
        {
            SinkFailure = ex;
            throw;
        }

        Committed += bytes.Length;
        CommittedSinceAttach += bytes.Length;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct HeldUnit(int Length, bool EndsLine, int Blocks, bool OpenCell, byte[]? Closing, int ClosingLength, int Tag, bool HoldsNext);
}

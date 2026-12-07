using System.Buffers.Text;
using System.Runtime.InteropServices;

namespace DocSight.Internal.Markdown;

/// <summary>
/// Walks the anchors and markers of a paragraph buffer in order and writes each one when the renderer reaches its position: a bookmark
/// as <c>&lt;a id="name"&gt;&lt;/a&gt;</c> (MD-LNK-04), a page marker as <c>&lt;!-- page N --&gt;</c> (MD-DOC-10), and a placeholder
/// marker as <c>&lt;!-- placeholder --&gt;</c> or <c>&lt;!-- /placeholder --&gt;</c> (MD-SPC-02).
/// </summary>
/// <remarks>
/// The renderer writes an anchor before the item it sits in front of. An anchor between two items
/// that the renderer merged into one run of text goes into that run by text offset, which is
/// why the escaper takes the cursor: the escaper decides each character as if the anchor were absent,
/// and writes the anchor between two characters.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal ref struct AnchorCursor
{
    private readonly ReadOnlySpan<AnchorMark> _marks;
    private readonly ReadOnlySpan<byte> _aux;
    private int _next;
    private int _insideLimit;
    private int _hold;
    private bool _ownLine;
    private bool _pieceAtLineStart;
    private int _pieceStart;
    private int _lineIndent;
    private bool _lineQuote;

    /// <summary>Creates a cursor over the anchors of a buffer.</summary>
    /// <param name="marks">The anchors, in order.</param>
    /// <param name="aux">The auxiliary area that holds the names.</param>
    public AnchorCursor(ReadOnlySpan<AnchorMark> marks, ReadOnlySpan<byte> aux)
    {
        _marks = marks;
        _aux = aux;
        _next = 0;
        _insideLimit = 0;
    }

    /// <summary>Gets the number of anchors that the cursor has written or passed.</summary>
    public readonly int Passed => _next;

    /// <summary>
    /// Sets the text offset from which the anchors that sit inside the current run of text are held back, or clears the hold with <c>-1</c>.
    /// A held anchor is not part of the text that the renderer writes next: it goes outside the emphasis markers that close there (MD-INL-10).
    /// </summary>
    public int HoldFrom
    {
        readonly get => _hold - 1;
        set => _hold = value + 1;
    }

    /// <summary>
    /// Turns on the own-line form of the placeholder start marker (MD-SPC-02). In CommonMark a line whose content starts with <c>&lt;!--</c> is an HTML block
    /// that ends on that line, so a start marker that would begin a line is written on a line of its own, and the text goes on the next line.
    /// </summary>
    /// <param name="pieceStart">The length of the unit when the piece starts.</param>
    /// <param name="pieceAtLineStart">Whether the piece starts an output line, after the marker of a list item or a quote.</param>
    /// <param name="indent">The number of spaces that start a later line of the paragraph.</param>
    /// <param name="quote">Whether a later line of the paragraph starts with <c>&gt; </c> after the spaces.</param>
    public void UseOwnLineMarkers(int pieceStart, bool pieceAtLineStart, int indent, bool quote)
    {
        _ownLine = true;
        _pieceStart = pieceStart;
        _pieceAtLineStart = pieceAtLineStart;
        _lineIndent = indent;
        _lineQuote = quote;
    }

    /// <summary>Gets or sets a value indicating whether the output is a table cell, where <c>|</c> in a name is written as an entity.</summary>
    public bool InTableCell { get; set; }

    /// <summary>Writes the anchors and markers that sit before the item with the given index.</summary>
    /// <returns>
    /// <see langword="true"/> when the method wrote a bookmark anchor. A page or placeholder marker is a comment that the escaping rules read as
    /// absent, so it does not count: the text after it starts the line as if it were not there (MD-ESC-04).
    /// </returns>
    public bool WriteBeforeItem(int itemIndex, UnitBuffer unit)
    {
        bool wrote = false;
        while (_next < _marks.Length && _marks[_next].ItemIndex <= itemIndex)
        {
            wrote |= _marks[_next].Kind == AnchorKind.Bookmark;
            WriteMark(_marks[_next++], unit);
        }

        return wrote;
    }

    /// <summary>Sets the end of the run of text that the escaper is about to write. Anchors from this item on are not inside the run.</summary>
    public void SetRunEnd(int endItemIndex) => _insideLimit = endItemIndex;

    /// <summary>Writes the anchors inside the current run of text whose text offset is at or before <paramref name="offset"/>.</summary>
    /// <returns><see langword="true"/> when the method wrote an anchor.</returns>
    public bool WriteInsideUpTo(int offset, UnitBuffer unit)
    {
        bool wrote = false;
        while (_next < _marks.Length && _marks[_next].ItemIndex < _insideLimit && _marks[_next].Offset <= offset && !Held(_marks[_next].Offset))
        {
            WriteMark(_marks[_next++], unit);
            wrote = true;
        }

        return wrote;
    }

    /// <summary>Gets a value indicating whether an anchor is still to be written inside the current run of text.</summary>
    public readonly bool HasInside => _next < _marks.Length && _marks[_next].ItemIndex < _insideLimit && !Held(_marks[_next].Offset);

    /// <summary>
    /// Returns whether the next anchor inside the current run of text sits at or before <paramref name="offset"/>. An anchor that the renderer
    /// writes there is a non-space character between the two characters of the text (MD-LNK-04).
    /// </summary>
    public readonly bool InsideAtOrBefore(int offset) =>
        _next < _marks.Length && _marks[_next].ItemIndex < _insideLimit && _marks[_next].Offset <= offset && !Held(_marks[_next].Offset);

    /// <summary>
    /// Copies the text offsets of the anchors that are still to be written inside the current run, relative to the start of the span of text
    /// from <paramref name="baseOffset"/> to <paramref name="baseOffset"/> + <paramref name="length"/>.
    /// </summary>
    /// <param name="baseOffset">The offset of the span in the paragraph text.</param>
    /// <param name="length">The length of the span.</param>
    /// <param name="destination">Room for the offsets. An anchor that does not fit is not listed.</param>
    /// <returns>The number of offsets written.</returns>
    public readonly int CopyInsideOffsets(int baseOffset, int length, Span<int> destination)
    {
        int count = 0;
        for (int i = _next; i < _marks.Length && _marks[i].ItemIndex < _insideLimit && !Held(_marks[i].Offset) && count < destination.Length; i++)
        {
            int offset = _marks[i].Offset - baseOffset;
            if (offset <= length)
            {
                destination[count++] = Math.Max(offset, 0);
            }
        }

        return count;
    }

    /// <summary>
    /// Returns whether the renderer writes an anchor right after the run of text that ends before item <paramref name="endItem"/>, and before the
    /// run that starts at item <paramref name="nextFirstItem"/>.
    /// </summary>
    /// <param name="endItem">The index after the last item of the run.</param>
    /// <param name="nextFirstItem">The index of the first item of the next run, or <see cref="int.MaxValue"/> when the run is the last of the paragraph.</param>
    public readonly bool FollowsRun(int endItem, int nextFirstItem)
    {
        for (int i = _next; i < _marks.Length; i++)
        {
            if (_marks[i].ItemIndex >= endItem)
            {
                return _marks[i].ItemIndex <= nextFirstItem;
            }
        }

        return false;
    }

    /// <summary>Writes the anchors that are left inside the current run of text.</summary>
    public void WriteInsideRest(UnitBuffer unit)
    {
        while (_next < _marks.Length && _marks[_next].ItemIndex < _insideLimit && !Held(_marks[_next].Offset))
        {
            WriteMark(_marks[_next++], unit);
        }
    }

    /// <summary>Writes all anchors that are left.</summary>
    public void WriteAll(UnitBuffer unit)
    {
        while (_next < _marks.Length)
        {
            WriteMark(_marks[_next++], unit);
        }
    }

    private readonly bool Held(int offset) => _hold != 0 && offset >= _hold - 1;

    // Writes the start marker of a placeholder. A marker that would start a line goes on a line of its own (MD-SPC-02). The line after a hard break cannot
    // start with the comment, because an HTML block interrupts the paragraph and the backslash of the break is then literal text. A marker there goes before
    // the break instead.
    private readonly void WritePlaceholderStart(UnitBuffer unit)
    {
        ReadOnlySpan<byte> marker = "<!-- placeholder -->"u8;
        if (!_ownLine)
        {
            unit.Write(marker);
            return;
        }

        int lineEnd = unit.Length > _pieceStart ? unit.Written[_pieceStart..].LastIndexOf((byte)'\n') : -1;
        if (lineEnd < 0)
        {
            bool startsLine = unit.Length == _pieceStart && _pieceAtLineStart;
            unit.Write(marker);
            if (startsLine)
            {
                WriteLinePrefix(unit);
            }

            return;
        }

        // Text has no raw line end, so the last one in the piece belongs to a hard break. The line is empty when only the prefix of the break follows it.
        int breakStart = _pieceStart + lineEnd - 1;
        if (breakStart >= _pieceStart && unit.Written[breakStart] == (byte)'\\' && unit.Length - (breakStart + 2) == LinePrefixLength && PrefixFollows(unit, breakStart + 2))
        {
            unit.Shrink(unit.Length - breakStart);
            unit.Write(marker);
            unit.WriteByte((byte)'\\');
            WriteLinePrefix(unit);
            return;
        }

        unit.Write(marker);
    }

    private readonly int LinePrefixLength => _lineIndent + (_lineQuote ? 2 : 0);

    // Whether the bytes from position to the end of the unit are the prefix of a line: the spaces of the indent and the quote prefix.
    private readonly bool PrefixFollows(UnitBuffer unit, int position)
    {
        ReadOnlySpan<byte> line = unit.Written[position..];
        if (_lineQuote)
        {
            return line.EndsWith("> "u8) && !line[..^2].ContainsAnyExcept((byte)' ');
        }

        return !line.ContainsAnyExcept((byte)' ');
    }

    private readonly void WriteLinePrefix(UnitBuffer unit)
    {
        unit.WriteByte((byte)'\n');
        unit.WriteSpaces(_lineIndent);
        if (_lineQuote)
        {
            unit.Write("> "u8);
        }
    }

    private readonly void WriteMark(AnchorMark mark, UnitBuffer unit)
    {
        switch (mark.Kind)
        {
            case AnchorKind.Page:
                unit.Write("<!-- page "u8);
                Span<byte> digits = stackalloc byte[11];
                Utf8Formatter.TryFormat(mark.Value, digits, out int count);
                unit.Write(digits[..count]);
                unit.Write(" -->"u8);
                return;
            case AnchorKind.PlaceholderStart:
                WritePlaceholderStart(unit);
                return;
            case AnchorKind.PlaceholderEnd:
                unit.Write("<!-- /placeholder -->"u8);
                return;
        }

        unit.Write("<a id=\""u8);
        ReadOnlySpan<byte> name = _aux.Slice(mark.AuxStart, mark.AuxLength);
        foreach (byte b in name)
        {
            switch (b)
            {
                case (byte)'&':
                    unit.Write("&amp;"u8);
                    break;
                case (byte)'<':
                    unit.Write("&lt;"u8);
                    break;
                case (byte)'>':
                    unit.Write("&gt;"u8);
                    break;
                case (byte)'"':
                    unit.Write("&quot;"u8);
                    break;
                case (byte)'|' when InTableCell:
                    unit.Write("&#124;"u8);
                    break;
                default:
                    unit.WriteByte(b);
                    break;
            }
        }

        unit.Write("\"></a>"u8);
    }
}

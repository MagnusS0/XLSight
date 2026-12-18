using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Sight.Common.Text;
using static Sight.Common.Text.Utf8WhiteSpace;

namespace Sight.Common.Markdown;

/// <summary>
/// The paragraph buffer: the cleaned, unescaped UTF-8 text of one paragraph and the items that
/// describe it. The driver fills it, and the block writer renders and empties it.
/// </summary>
/// <remarks>
/// <para>
/// Text that comes in with the same style as the last item extends that item, so the item
/// structure depends only on the runs of the document and never on how the input was chunked.
/// The text capacity and the item count are capped. When an append does not fit, the append
/// methods store what fits and the caller writes the buffer out in pieces (MD-LIM-02).
/// </para>
/// <para>
/// Link destinations and anchor names live in a separate auxiliary area, so adjacent text items stay
/// contiguous. The area is capped too. A piece that ends inside link text leaves the link open: the buffer
/// remembers the destination (<see cref="HasContinuedLink"/>), and the renderer opens the link again
/// at the start of the next piece (MD-LIM-02).
/// </para>
/// <para>A buffer is not thread safe. It rents its arrays from the shared array pool and returns them when disposed.</para>
/// </remarks>
internal sealed class InlineBuffer : IDisposable
{
    /// <summary>The most items that a buffer holds by default.</summary>
    public const int MaxItems = 4096;

    /// <summary>The fewest items that a buffer can be limited to. It leaves room for a link start, a text item and a link end.</summary>
    public const int MinItemCapacity = 8;

    /// <summary>The most bytes of a link destination. A longer destination gives no link.</summary>
    public const int MaxDestinationBytes = 4096;

    /// <summary>The most bytes of a bookmark name. A longer name gives no anchor.</summary>
    public const int MaxAnchorNameBytes = 1024;

    /// <summary>The most anchors that one paragraph buffer holds. Anchors beyond the cap are dropped.</summary>
    public const int MaxAnchors = 64;

    /// <summary>
    /// The most placeholder markers that one paragraph buffer holds, besides the anchors. A marker beyond the cap is dropped.
    /// One place stays free for the end marker of a placeholder, so that a start marker always gets its end marker.
    /// </summary>
    public const int MaxMarkers = 32;

    /// <summary>The most tab marks that one paragraph buffer holds. A tab beyond the cap stays a space in code.</summary>
    public const int MaxTabMarks = 256;

    private const int InitialTextBytes = 16 * 1024;
    private const int InitialItems = 256;
    private const int InitialAuxBytes = 2 * 1024;
    private const int AuxCapacity = 16 * 1024;

    private readonly int _textCapacity;
    private readonly int _maxItems;
    private byte[] _text;
    private InlineItem[] _items;
    private int _itemCount;

    private byte[] _aux;
    // Pooled and empty until the first anchor. InsertMark grows it up to the anchor and marker caps, and writes a whole mark before it counts it.
    private AnchorMark[] _anchors = [];
    private int _anchorCount;

    // The offsets in the text of the spaces that a w:tab left. A code block writes a TAB there, and prose ignores the marks (MD-BLK-12).
    private int[]? _tabMarks;
    private int _tabCount;

    private bool _linkOpen;
    private int _openLinkItem = -1;
    private byte[]? _continued;
    private int _continuedLength;
    private InlineFlags _continuedFlags;
    private bool _hasContinuedLink;

    // After an anchor, the next text starts a new item, so that the anchor sits between two items.
    private bool _startNewItem;

    // The text before the anchors that wait at the end of the items ends with a letter or digit, so a letter or digit that comes next puts them inside a word (MD-LNK-04).
    private bool _wordBeforeAnchors;

    // The open link has shown text that is not white space, an image or a check box since its start (MD-LNK-04).
    private bool _linkHasContent;

    // The text before the end of the items ends with a letter or digit, with no other item after it. Alt text puts a space between two such
    // words (MD-LNK-05). The state follows the end of the items, so it survives a piece that removes the items before it.
    private bool _endsWord;

    // The last item is alt text that ends with a letter or digit, so a word that comes next is separated from it.
    private bool _afterAltWord;

    private int _totalItemAppends;
    private int _totalAuxBytes;

    /// <summary>Creates a buffer that holds at most <paramref name="textCapacity"/> bytes of text.</summary>
    /// <param name="textCapacity">The capacity in bytes. At least 16, so that any code point fits.</param>
    /// <param name="maxItems">The most items. At least <see cref="MinItemCapacity"/>. Tests use a small value to reach the cap without large input.</param>
    public InlineBuffer(int textCapacity, int maxItems = MaxItems)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(textCapacity, 16);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxItems, MinItemCapacity);
        _textCapacity = textCapacity;
        _maxItems = maxItems;
        _text = ArrayPool<byte>.Shared.Rent(Math.Min(textCapacity, InitialTextBytes));
        _items = ArrayPool<InlineItem>.Shared.Rent(InitialItems);
        _aux = ArrayPool<byte>.Shared.Rent(InitialAuxBytes);
    }

    public int TextLength { get; private set; }

    public int ItemCount => _itemCount;

    /// <summary>
    /// Gets the bytes of text that were appended since the last <see cref="Clear"/>. A piece that removes a prefix does not
    /// reduce the count, so it depends on the document and never on the capacity of the buffer.
    /// </summary>
    public int TotalTextBytes { get; private set; }

    /// <summary>
    /// Gets the number of items that the append methods created since the last <see cref="Clear"/>. Text that extends an item
    /// and the item that a split creates are not counted. A piece does not reduce the count.
    /// </summary>
    public int TotalItemAppends => _totalItemAppends;

    /// <summary>Gets the bytes of link destinations and anchor names that were appended since the last <see cref="Clear"/>. A piece does not reduce the count.</summary>
    public int TotalAuxBytes => _totalAuxBytes;

    public ReadOnlySpan<byte> Text => _text.AsSpan(0, TextLength);

    public ReadOnlySpan<InlineItem> Items => _items.AsSpan(0, _itemCount);

    /// <summary>Gets the link destinations and anchor names that items and anchors refer to.</summary>
    public ReadOnlySpan<byte> Aux => _aux.AsSpan(0, AuxLength);

    /// <summary>Gets the anchors, in order of their item index.</summary>
    public ReadOnlySpan<AnchorMark> Anchors => _anchors.AsSpan(0, _anchorCount);

    /// <summary>Gets the offsets in <see cref="Text"/> of the spaces that stand for a tab, in order.</summary>
    public ReadOnlySpan<int> TabMarks => _tabMarks is null ? default : _tabMarks.AsSpan(0, _tabCount);

    /// <summary>Marks the space at <paramref name="offset"/> as a tab. The offset is in the text and follows the offset of the last mark.</summary>
    /// <returns><see langword="false"/> when the cap is reached and the tab stays a space.</returns>
    public bool MarkTab(int offset)
    {
        if (_tabCount == MaxTabMarks)
        {
            return false;
        }

        _tabMarks ??= new int[MaxTabMarks];
        _tabMarks[_tabCount++] = offset;
        return true;
    }

    public int AnchorCount => _anchorCount;

    /// <summary>Gets a value indicating whether a link is open at the end of the items.</summary>
    public bool LinkOpen => _linkOpen;

    /// <summary>Gets a value indicating whether the first item is inside a link whose start was written in an earlier piece.</summary>
    public bool HasContinuedLink => _hasContinuedLink;

    /// <summary>Gets the destination of the link that continues from an earlier piece.</summary>
    public ReadOnlySpan<byte> ContinuedDestination => _continued.AsSpan(0, _continuedLength);

    /// <summary>Gets the flags of the link that continues from an earlier piece.</summary>
    public InlineFlags ContinuedFlags => _continuedFlags;

    /// <summary>Gets a value indicating whether the last item is text that ends with a letter or digit, with nothing after it, not even an anchor.</summary>
    public bool EndsWithWordCharacter => _endsWord;

    /// <summary>Gets a value indicating whether the last item is alt text that ends with a letter or digit, with nothing after it (MD-LNK-05).</summary>
    public bool AfterAltWord => _afterAltWord;

    /// <summary>Marks the text that was appended last as alt text that ends with a letter or digit.</summary>
    public void MarkAltWordEnd() => _afterAltWord = _endsWord;

    private int AuxLength { get; set; }

    /// <summary>Removes all items, text, anchors and link state, and sets the cumulative counts to zero.</summary>
    public void Clear()
    {
        TextLength = 0;
        TotalTextBytes = 0;
        _totalItemAppends = 0;
        _totalAuxBytes = 0;
        _itemCount = 0;
        AuxLength = 0;
        _anchorCount = 0;
        _tabCount = 0;
        _linkOpen = false;
        _openLinkItem = -1;
        _hasContinuedLink = false;
        _startNewItem = false;
        _wordBeforeAnchors = false;
        _linkHasContent = false;
        _endsWord = false;
        _afterAltWord = false;
    }

    /// <summary>Appends text with a style. The text must be valid UTF-8.</summary>
    /// <param name="text">The cleaned text.</param>
    /// <param name="style">The emphasis of the text.</param>
    /// <param name="itemCapReached">
    /// Set when nothing was stored because the text starts a new item and the item cap is reached.
    /// When it is <see langword="false"/> and the return value is smaller than the text length, the text capacity is full.
    /// </param>
    /// <returns>
    /// The number of bytes stored. The count ends at a code point boundary, so a value below the
    /// text length means the buffer is full.
    /// </returns>
    public int AppendText(ReadOnlySpan<byte> text, EmphasisStyle style, out bool itemCapReached)
    {
        itemCapReached = false;
        if (text.IsEmpty)
        {
            return 0;
        }

        bool extends = !_startNewItem && _itemCount > 0 && _items[_itemCount - 1].Kind == InlineKind.Text && _items[_itemCount - 1].Style == style;
        if (!extends && _itemCount == _maxItems)
        {
            itemCapReached = true;
            return 0;
        }

        int count = Math.Min(_textCapacity - TextLength, text.Length);
        if (count < text.Length)
        {
            // Never end a piece inside a multi-byte sequence: back up over continuation bytes.
            while (count > 0 && (text[count] & 0xC0) == 0x80)
            {
                count--;
            }
        }

        if (count == 0)
        {
            return 0;
        }

        if (_wordBeforeAnchors)
        {
            MoveAnchorsToWordStart(text[..count]);
        }

        if (_linkOpen && !_linkHasContent && !IsAllWhiteSpace(text[..count]))
        {
            _linkHasContent = true;
        }

        EnsureTextCapacity(TextLength + count);
        text[..count].CopyTo(_text.AsSpan(TextLength));
        if (extends)
        {
            _items[_itemCount - 1].Length += count;
        }
        else
        {
            AddItem(new InlineItem { Start = TextLength, Length = count, Kind = InlineKind.Text, Style = style });
            _totalItemAppends++;
        }

        TextLength += count;
        TotalTextBytes += count;
        Rune.DecodeLastFromUtf8(_text.AsSpan(TextLength - count, count), out Rune last, out _);
        _endsWord = Rune.IsLetterOrDigit(last);
        _afterAltWord = false;
        return count;
    }

    /// <summary>Appends a hard break.</summary>
    /// <returns><see langword="false"/> when the item cap is reached.</returns>
    public bool AppendBreak() => TryAddMarker(InlineKind.HardBreak, InlineFlags.None);

    /// <summary>Appends a check box (MD-SPC-03).</summary>
    /// <param name="isChecked">Whether the box is checked.</param>
    /// <returns><see langword="false"/> when the item cap is reached.</returns>
    public bool AppendCheckbox(bool isChecked)
    {
        if (!TryAddMarker(InlineKind.Checkbox, isChecked ? InlineFlags.Checked : InlineFlags.None))
        {
            return false;
        }

        _linkHasContent |= _linkOpen;
        return true;
    }

    /// <summary>Sets the state of a check box that is still in the buffer (MD-SPC-03).</summary>
    /// <param name="index">The index of the item.</param>
    /// <param name="isChecked">Whether the box is checked.</param>
    /// <returns><see langword="false"/> when the item is not a check box.</returns>
    public bool SetCheckbox(int index, bool isChecked)
    {
        if ((uint)index >= (uint)_itemCount || _items[index].Kind != InlineKind.Checkbox)
        {
            return false;
        }

        _items[index].Flags = isChecked ? _items[index].Flags | InlineFlags.Checked : _items[index].Flags & ~InlineFlags.Checked;
        return true;
    }

    /// <summary>
    /// Appends a footnote or endnote reference (MD-NOTE-01), or the marker of a comment (MD-NOTE-04). Inside link text the renderer writes it after
    /// the link.
    /// </summary>
    /// <param name="number">The number of the note or of the comment in the output, at least 1.</param>
    /// <param name="comment">Whether the item marks a comment.</param>
    /// <returns><see langword="false"/> when the item cap is reached.</returns>
    public bool AppendNoteRef(int number, bool comment = false) =>
        TryAddItem(new InlineItem { Start = TextLength, Kind = InlineKind.NoteRef, AuxStart = number, Flags = comment ? InlineFlags.Comment : InlineFlags.None });

    /// <summary>Appends an image with an external source (MD-LNK-05). Inside link text it is part of the link text.</summary>
    /// <param name="altText">The alt text. At most <see cref="MaxDestinationBytes"/> bytes.</param>
    /// <param name="target">The target. At most <see cref="MaxDestinationBytes"/> bytes.</param>
    /// <returns><see langword="false"/> when the item cap or the auxiliary area is full. The caller writes a piece and tries again.</returns>
    public bool AppendImage(ReadOnlySpan<byte> altText, ReadOnlySpan<byte> target)
    {
        if (!TryAddItem(new InlineItem { Start = TextLength, Length = target.Length, Kind = InlineKind.Image, AuxStart = AuxLength, AuxLength = altText.Length }, altText, target))
        {
            return false;
        }

        _linkHasContent |= _linkOpen;
        return true;
    }

    /// <summary>Appends an inline HTML tag. The tags of a pair go before and after the text that they wrap, and the caller keeps them paired.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns><see langword="false"/> when the item cap is reached. The caller writes a piece and tries again.</returns>
    public bool AppendTag(HtmlTag tag)
    {
        if (!TryAddItem(new InlineItem { Start = TextLength, Kind = InlineKind.Tag, AuxStart = (int)tag }))
        {
            return false;
        }

        _linkHasContent |= _linkOpen;
        return true;
    }

    /// <summary>Appends an inline equation (MD-MTH-01). Inside link text it is part of the link text.</summary>
    /// <param name="latex">The LaTeX, at most 8 KiB.</param>
    /// <returns><see langword="false"/> when the item cap or the auxiliary area is full. The caller writes a piece and tries again.</returns>
    public bool AppendMath(ReadOnlySpan<byte> latex)
    {
        if (!TryAddItem(new InlineItem { Start = TextLength, Kind = InlineKind.Math, AuxStart = AuxLength, AuxLength = latex.Length }, latex))
        {
            return false;
        }

        _linkHasContent |= _linkOpen;
        return true;
    }

    /// <summary>Opens link text. The caller opens no link while one is open.</summary>
    /// <param name="destination">The destination. At most <see cref="MaxDestinationBytes"/> bytes.</param>
    /// <param name="flags">The link properties.</param>
    /// <returns><see langword="false"/> when the item cap or the auxiliary area is full. The caller writes a piece and tries again.</returns>
    public bool AppendLinkStart(ReadOnlySpan<byte> destination, InlineFlags flags)
    {
        if (!TryAddItem(new InlineItem { Start = TextLength, Kind = InlineKind.LinkStart, AuxStart = AuxLength, AuxLength = destination.Length, Flags = flags }, destination))
        {
            return false;
        }

        _linkOpen = true;
        _linkHasContent = false;
        _openLinkItem = _itemCount - 1;
        return true;
    }

    /// <summary>Gets a value indicating whether the open link has no content so far and writes its destination when it ends empty (MD-LNK-03).</summary>
    public bool OpenLinkWritesDestination =>
        _linkOpen && !_linkHasContent && _openLinkItem >= 0 && WritesDestinationWhenEmpty(_items[_openLinkItem].Flags);

    /// <summary>Ends link text. Does nothing when no link is open.</summary>
    /// <returns><see langword="false"/> when the item cap is reached.</returns>
    public bool AppendLinkEnd()
    {
        if (!_linkOpen)
        {
            return true;
        }

        if (!TryAddMarker(InlineKind.LinkEnd, InlineFlags.None))
        {
            return false;
        }

        // _hasContinuedLink stays as it is: the buffer can still hold the start of the text of a link that an earlier piece opened.
        _linkOpen = false;
        _openLinkItem = -1;
        return true;
    }

    /// <summary>
    /// Records that the open link held content that is not shown: hidden text (MD-DOC-05) or deleted text (MD-SPC-04). Does nothing when no
    /// link is open, or when the link started in an earlier piece.
    /// </summary>
    public void MarkLinkTextSuppressed()
    {
        if (_linkOpen && _openLinkItem >= 0)
        {
            _items[_openLinkItem].Flags |= InlineFlags.TextSuppressed;
        }
    }

    /// <summary>Adds a bookmark anchor at the current position (MD-LNK-04). Inside link text the anchor goes directly before the link.</summary>
    /// <param name="name">The bookmark name.</param>
    /// <returns><see langword="false"/> when the anchor was dropped because a cap is reached.</returns>
    public bool AppendAnchor(ReadOnlySpan<byte> name)
    {
        if (name.IsEmpty || name.Length > MaxAnchorNameBytes || _anchorCount - MarkerCount() == MaxAnchors || AuxLength + name.Length > AuxCapacity)
        {
            return false;
        }

        InsertMark(AnchorKind.Bookmark, AppendAux(name), name.Length);
        return true;
    }

    /// <summary>
    /// Adds a placeholder marker at the current position, with the placement rules of an anchor: inside link text it goes
    /// directly before the link.
    /// </summary>
    /// <param name="kind">The kind. Not <see cref="AnchorKind.Bookmark"/>.</param>
    /// <returns><see langword="false"/> when the marker was dropped because a cap is reached.</returns>
    public bool AppendMarker(AnchorKind kind)
    {
        Debug.Assert(kind != AnchorKind.Bookmark, "A bookmark has a name: use AppendAnchor.");
        int limit = kind switch
        {
            AnchorKind.PlaceholderStart => MaxMarkers - 1,
            _ => MaxMarkers,
        };

        if (MarkerCount() >= limit)
        {
            return false;
        }

        InsertMark(kind, 0, 0);
        return true;
    }

    private int MarkerCount()
    {
        int count = 0;
        for (int i = 0; i < _anchorCount; i++)
        {
            if (_anchors[i].Kind != AnchorKind.Bookmark)
            {
                count++;
            }
        }

        return count;
    }

    private void InsertMark(AnchorKind kind, int auxStart, int auxLength)
    {
        int itemIndex;
        int offset;
        if (_linkOpen)
        {
            itemIndex = Math.Max(_openLinkItem, 0);
            offset = _openLinkItem >= 0 ? _items[_openLinkItem].Start : 0;
        }
        else
        {
            itemIndex = _itemCount;
            offset = TextLength;
            _startNewItem = true;

            // Several anchors in a row sit before the same word, so only the first one reads the end of the text.
            bool follows = _anchorCount > 0 && _anchors[_anchorCount - 1].ItemIndex == itemIndex && _anchors[_anchorCount - 1].Offset == offset;
            if (!follows)
            {
                // Only a bookmark anchor moves to the start of a word. A placeholder marker stays where the source put it.
                _wordBeforeAnchors = kind == AnchorKind.Bookmark && _itemCount > 0 && _items[_itemCount - 1].Kind == InlineKind.Text;
            }
        }

        if (kind == AnchorKind.Bookmark)
        {
            // A placeholder marker is a comment, so the words around it stay one text for the alt text rule (MD-LNK-05).
            _endsWord = false;
            _afterAltWord = false;
        }

        PooledArray.EnsureCapacity(ref _anchors, _anchorCount + 1, _anchorCount, MaxAnchors + MaxMarkers);
        int position = _anchorCount;
        while (position > 0 && _anchors[position - 1].ItemIndex > itemIndex)
        {
            _anchors[position] = _anchors[position - 1];
            position--;
        }

        _anchors[position] = new AnchorMark(itemIndex, offset, auxStart, auxLength, kind);
        _anchorCount++;
    }

    /// <summary>
    /// Gets the name of the open link when it is an internal link that has shown text since its start (MD-LNK-04). A link that continues from an
    /// earlier piece counts with the destination that the buffer kept.
    /// </summary>
    /// <param name="name">The bookmark name. It is valid until the next change of the buffer.</param>
    /// <returns><see langword="false"/> when no link is open, the link is not internal, or it has shown nothing.</returns>
    public bool TryGetOpenInternalLinkName(out ReadOnlySpan<byte> name)
    {
        name = default;
        if (!_linkOpen || !_linkHasContent)
        {
            return false;
        }

        if (_openLinkItem >= 0)
        {
            InlineItem start = _items[_openLinkItem];
            if ((start.Flags & InlineFlags.InternalLink) == InlineFlags.None)
            {
                return false;
            }

            name = _aux.AsSpan(start.AuxStart, start.AuxLength);
            return true;
        }

        if (_hasContinuedLink && (_continuedFlags & InlineFlags.InternalLink) != InlineFlags.None)
        {
            name = _continued.AsSpan(0, _continuedLength);
            return true;
        }

        return false;
    }

    // The anchors at the end of the items are about to be followed by text that starts with a letter or digit, and the text before them ends with
    // one: they sit inside a word. They move to its start, when the word starts in the same run of text (items of one style that touch). A word
    // that the style of the text cuts is left as it is.
    private void MoveAnchorsToWordStart(ReadOnlySpan<byte> next)
    {
        _wordBeforeAnchors = false;
        Rune.DecodeFromUtf8(next, out Rune first, out _);
        int trailing = 0;
        while (trailing < _anchorCount
            && _anchors[_anchorCount - 1 - trailing].Kind == AnchorKind.Bookmark
            && _anchors[_anchorCount - 1 - trailing].ItemIndex == _itemCount
            && _anchors[_anchorCount - 1 - trailing].Offset == TextLength)
        {
            trailing++;
        }

        if (!Rune.IsLetterOrDigit(first) || trailing == 0 || _itemCount + 2 > _maxItems || _items[_itemCount - 1].Kind != InlineKind.Text)
        {
            return;
        }

        if (!TryFindWordStart(out int index, out int position))
        {
            return;
        }
        int itemIndex = index;
        if (position > 0)
        {
            if (!SplitItem(index, position))
            {
                return;
            }

            itemIndex = index + 1;
        }

        int offset = _items[itemIndex].Start;
        for (int i = _anchorCount - trailing; i < _anchorCount; i++)
        {
            _anchors[i] = _anchors[i] with { ItemIndex = itemIndex, Offset = offset };
        }

        // The anchors that stay behind keep the order by item index: the moved ones go before any anchor that sits after the word start.
        for (int i = _anchorCount - trailing; i < _anchorCount; i++)
        {
            AnchorMark mark = _anchors[i];
            int slot = i;
            while (slot > 0 && _anchors[slot - 1].ItemIndex > mark.ItemIndex)
            {
                _anchors[slot] = _anchors[slot - 1];
                slot--;
            }

            _anchors[slot] = mark;
        }
    }

    // The start of the word that ends the last item: the item and the offset in its text. The word goes back over touching text items of one style. There
    // is no start to move to when the text does not end with a word character, or when the word goes on in an item of another style.
    private bool TryFindWordStart(out int index, out int position)
    {
        index = _itemCount - 1;
        position = _items[index].Length;
        if (position == 0)
        {
            return false;
        }

        Rune.DecodeLastFromUtf8(_text.AsSpan(_items[index].Start, position), out Rune last, out _);
        if (!IsWordRune(last))
        {
            return false;
        }

        while (true)
        {
            ReadOnlySpan<byte> text = _text.AsSpan(_items[index].Start, position);
            while (position > 0)
            {
                Rune.DecodeLastFromUtf8(text[..position], out Rune rune, out int width);
                if (!IsWordRune(rune))
                {
                    break;
                }

                position -= width;
            }

            if (position > 0 || index == 0 || !TouchesTextBefore(index, out bool sameStyle, out bool endsWithWord) || !endsWithWord)
            {
                return true;
            }

            if (!sameStyle)
            {
                return false;
            }

            index--;
            position = _items[index].Length;
        }
    }

    // Whether the text item before the item at index ends where it starts, and if so, whether it has the same style and ends with a word character.
    private bool TouchesTextBefore(int index, out bool sameStyle, out bool endsWithWord)
    {
        InlineItem before = _items[index - 1];
        sameStyle = before.Style == _items[index].Style;
        endsWithWord = false;
        if (before.Kind != InlineKind.Text || before.Start + before.Length != _items[index].Start)
        {
            return false;
        }

        if (before.Length > 0)
        {
            Rune.DecodeLastFromUtf8(_text.AsSpan(before.Start, before.Length), out Rune rune, out _);
            endsWithWord = IsWordRune(rune);
        }

        return true;
    }

    private static bool IsWordRune(Rune rune) =>
        Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    /// <summary>Gets the offset in the text where item <paramref name="index"/> starts, or the text length when the index is the item count.</summary>
    public int StartOf(int index) => index < _itemCount ? _items[index].Start : TextLength;

    /// <summary>Splits a text item into two items at <paramref name="offset"/> bytes into its text.</summary>
    /// <param name="index">The index of a text item.</param>
    /// <param name="offset">The split point, strictly inside the item and on a code point boundary.</param>
    /// <returns><see langword="false"/> when the item cap is reached and the item stays whole.</returns>
    public bool SplitItem(int index, int offset)
    {
        if (_itemCount == _maxItems)
        {
            return false;
        }

        InlineItem item = _items[index];
        AddItem(default);
        Array.Copy(_items, index + 1, _items, index + 2, _itemCount - index - 2);
        _items[index].Length = offset;
        _items[index + 1] = new InlineItem { Start = item.Start + offset, Length = item.Length - offset, Kind = InlineKind.Text, Style = item.Style };
        for (int i = 0; i < _anchorCount; i++)
        {
            if (_anchors[i].ItemIndex > index)
            {
                _anchors[i] = _anchors[i] with { ItemIndex = _anchors[i].ItemIndex + 1 };
            }
        }

        if (_openLinkItem > index)
        {
            _openLinkItem++;
        }

        return true;
    }

    /// <summary>
    /// Removes the first <paramref name="itemCount"/> items, the text before the next item, and the anchors
    /// that sit before the next item. When a link is open at the cut, the buffer keeps its destination.
    /// </summary>
    public void RemovePrefix(int itemCount)
    {
        int bytes = StartOf(itemCount);
        bool open = _hasContinuedLink;
        int openedAt = -1;
        for (int i = 0; i < itemCount; i++)
        {
            if (_items[i].Kind == InlineKind.LinkStart)
            {
                open = true;
                openedAt = i;
            }
            else if (_items[i].Kind == InlineKind.LinkEnd)
            {
                open = false;
            }
        }

        if (open && openedAt >= 0)
        {
            InlineItem start = _items[openedAt];
            _continued ??= ArrayPool<byte>.Shared.Rent(MaxDestinationBytes);
            _aux.AsSpan(start.AuxStart, start.AuxLength).CopyTo(_continued);
            _continuedLength = start.AuxLength;
            _continuedFlags = start.Flags;
        }

        _hasContinuedLink = open;
        _wordBeforeAnchors = false;
        _openLinkItem = _openLinkItem >= itemCount ? _openLinkItem - itemCount : -1;

        _text.AsSpan(bytes, TextLength - bytes).CopyTo(_text);
        TextLength -= bytes;
        _itemCount -= itemCount;
        for (int i = 0; i < _itemCount; i++)
        {
            _items[i] = _items[i + itemCount];
            _items[i].Start -= bytes;
        }

        int keptAnchors = 0;
        for (int i = 0; i < _anchorCount; i++)
        {
            if (_anchors[i].ItemIndex >= itemCount)
            {
                _anchors[keptAnchors++] = _anchors[i] with { ItemIndex = _anchors[i].ItemIndex - itemCount, Offset = _anchors[i].Offset - bytes };
            }
        }

        _anchorCount = keptAnchors;
        int keptTabs = 0;
        for (int i = 0; i < _tabCount; i++)
        {
            if (_tabMarks![i] >= bytes)
            {
                _tabMarks[keptTabs++] = _tabMarks[i] - bytes;
            }
        }

        _tabCount = keptTabs;
        CompactAux();
    }

    /// <summary>
    /// Finds where to split the text of one item so that the first part ends after the last white
    /// space of the item. The first part is never empty.
    /// </summary>
    /// <param name="index">The index of a text item.</param>
    /// <returns>The offset into the item's text, or 0 when the item has no white space after its first code point.</returns>
    public int LastWhiteSpaceBoundary(int index)
    {
        ReadOnlySpan<byte> text = _text.AsSpan(_items[index].Start, _items[index].Length);
        int boundary = 0;
        int position = 0;
        while (position < text.Length)
        {
            Rune.DecodeFromUtf8(text[position..], out Rune rune, out int consumed);
            position += consumed;
            if (Rune.IsWhiteSpace(rune) && position < text.Length)
            {
                boundary = position;
            }
        }

        return boundary;
    }

    /// <summary>Finds the last item boundary at or before <paramref name="limit"/> that no link text spans.</summary>
    /// <param name="limit">The number of leading items to consider.</param>
    /// <returns>The boundary as a count of items, or 0 when there is none after the first item.</returns>
    public int LastBoundaryOutsideLink(int limit)
    {
        bool open = _hasContinuedLink;
        int best = 0;
        for (int i = 0; i < limit; i++)
        {
            if (_items[i].Kind == InlineKind.LinkStart)
            {
                open = true;
            }
            else if (_items[i].Kind == InlineKind.LinkEnd)
            {
                open = false;
            }

            if (!open)
            {
                best = i + 1;
            }
        }

        return best;
    }

    /// <summary>
    /// Tests whether a link with these properties writes its destination as its text when the link text is empty (MD-LNK-03). The renderer
    /// and <see cref="HasVisibleContent"/> both apply this rule, so a paragraph that writes a destination is never judged empty.
    /// </summary>
    /// <param name="flags">The flags of the link start.</param>
    public static bool WritesDestinationWhenEmpty(InlineFlags flags) =>
        (flags & (InlineFlags.InternalLink | InlineFlags.FromField | InlineFlags.TextSuppressed)) == InlineFlags.None;

    /// <summary>
    /// Tests whether the renderer writes something for the items that is not white space or an anchor: text, a check box, a note reference,
    /// an image, an equation, or the destination of an empty link (MD-LNK-03).
    /// </summary>
    /// <param name="firstItem">The first item to test. The items before it do not count.</param>
    public bool HasVisibleContent(int firstItem = 0)
    {
        int linkStart = -1;
        for (int i = firstItem; i < _itemCount; i++)
        {
            InlineItem item = _items[i];
            switch (item.Kind)
            {
                case InlineKind.Checkbox or InlineKind.NoteRef or InlineKind.Image or InlineKind.Math:
                    return true;
                case InlineKind.Text when !IsAllWhiteSpace(_text.AsSpan(item.Start, item.Length)):
                    return true;
                case InlineKind.LinkStart:
                    linkStart = i;
                    break;
                case InlineKind.LinkEnd when linkStart >= 0:
                    // Nothing between the start and the end was content, so the link is empty.
                    if (WritesDestinationWhenEmpty(_items[linkStart].Flags))
                    {
                        return true;
                    }

                    linkStart = -1;
                    break;
            }
        }

        return false;
    }

    /// <summary>
    /// Moves everything that the buffer holds to <paramref name="destination"/> and empties this buffer: text, items, anchors,
    /// link state (also a link that continues from an earlier piece) and the cumulative counts. A buffer that is moved out and
    /// moved back renders the same bytes as one that never moved. The content of <paramref name="destination"/> is lost.
    /// </summary>
    /// <param name="destination">A buffer whose capacity is at least the content of this buffer.</param>
    /// <exception cref="InvalidOperationException">The text or the items do not fit the capacity of <paramref name="destination"/>.</exception>
    public void MoveTo(InlineBuffer destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (ReferenceEquals(this, destination))
        {
            return;
        }

        if (TextLength > destination._textCapacity || _itemCount > destination._maxItems)
        {
            throw new InvalidOperationException("The paragraph buffer content does not fit the destination buffer.");
        }

        destination.Clear();
        destination.EnsureTextCapacity(TextLength);
        _text.AsSpan(0, TextLength).CopyTo(destination._text);
        destination.TextLength = TextLength;

        destination.EnsureItemCapacity(_itemCount);
        _items.AsSpan(0, _itemCount).CopyTo(destination._items);
        destination._itemCount = _itemCount;

        destination.EnsureAuxCapacity(AuxLength);
        _aux.AsSpan(0, AuxLength).CopyTo(destination._aux);
        destination.AuxLength = AuxLength;

        PooledArray.EnsureCapacity(ref destination._anchors, _anchorCount, 0, MaxAnchors + MaxMarkers);
        _anchors.AsSpan(0, _anchorCount).CopyTo(destination._anchors);
        destination._anchorCount = _anchorCount;
        if (_tabCount > 0)
        {
            destination._tabMarks ??= new int[MaxTabMarks];
            _tabMarks.AsSpan(0, _tabCount).CopyTo(destination._tabMarks);
        }

        destination._tabCount = _tabCount;

        destination._linkOpen = _linkOpen;
        destination._openLinkItem = _openLinkItem;
        destination._startNewItem = _startNewItem;
        destination._wordBeforeAnchors = _wordBeforeAnchors;
        destination._linkHasContent = _linkHasContent;
        destination._endsWord = _endsWord;
        destination._afterAltWord = _afterAltWord;
        destination._hasContinuedLink = _hasContinuedLink;
        if (_hasContinuedLink)
        {
            destination._continued ??= ArrayPool<byte>.Shared.Rent(MaxDestinationBytes);
            _continued.AsSpan(0, _continuedLength).CopyTo(destination._continued);
            destination._continuedLength = _continuedLength;
            destination._continuedFlags = _continuedFlags;
        }

        destination.TotalTextBytes = TotalTextBytes;
        destination._totalItemAppends = _totalItemAppends;
        destination._totalAuxBytes = _totalAuxBytes;
        Clear();
    }

    /// <summary>Copies the names of all bookmark anchors to <paramref name="names"/> and removes all anchors and markers. A page or placeholder marker has no name and is dropped.</summary>
    /// <param name="names">The store that takes the names.</param>
    public void MoveAnchorsTo(PendingAnchors names)
    {
        for (int i = 0; i < _anchorCount; i++)
        {
            if (_anchors[i].Kind == AnchorKind.Bookmark)
            {
                names.Add(_aux.AsSpan(_anchors[i].AuxStart, _anchors[i].AuxLength));
            }
        }

        _anchorCount = 0;
        CompactAux();
    }

    public void Dispose()
    {
        byte[]? continued = _continued;
        _continued = null;
        PooledArray.Release(ref _text);
        PooledArray.Release(ref _items);
        PooledArray.Release(ref _aux);
        PooledArray.Release(ref _anchors);
        TextLength = 0;
        _itemCount = 0;
        AuxLength = 0;
        _anchorCount = 0;
        if (continued is not null)
        {
            ArrayPool<byte>.Shared.Return(continued);
        }
    }

    private bool TryAddMarker(InlineKind kind, InlineFlags flags) => TryAddItem(new InlineItem { Start = TextLength, Kind = kind, Flags = flags });

    // Adds an item that is not text, with its auxiliary bytes. Returns false when the item cap or the auxiliary area is full.
    private bool TryAddItem(InlineItem item, ReadOnlySpan<byte> aux = default, ReadOnlySpan<byte> moreAux = default)
    {
        if (_itemCount == _maxItems || AuxLength + aux.Length + moreAux.Length > AuxCapacity)
        {
            return false;
        }

        AppendAux(aux);
        AppendAux(moreAux);
        AddItem(item);
        _totalItemAppends++;
        _endsWord = false;
        _afterAltWord = false;
        return true;
    }

    // The callers check the item cap. A call at the cap is a bug, so it fails here instead of writing past the array.
    private void AddItem(InlineItem item)
    {
        Debug.Assert(_itemCount < _maxItems, "AddItem needs a free item slot.");
        EnsureItemCapacity(_itemCount + 1);
        _items[_itemCount++] = item;
        _startNewItem = false;
        _wordBeforeAnchors = false;
    }

    private void EnsureItemCapacity(int needed) => PooledArray.EnsureCapacity(ref _items, needed, _itemCount, _maxItems);

    private void EnsureAuxCapacity(int needed) => PooledArray.EnsureCapacity(ref _aux, needed, AuxLength, AuxCapacity);

    private int AppendAux(ReadOnlySpan<byte> bytes)
    {
        int needed = AuxLength + bytes.Length;
        EnsureAuxCapacity(needed);

        int start = AuxLength;
        bytes.CopyTo(_aux.AsSpan(start));
        AuxLength = needed;
        _totalAuxBytes += bytes.Length;
        return start;
    }

    private void CompactAux()
    {
        int lowest = int.MaxValue;
        for (int i = 0; i < _itemCount; i++)
        {
            if (_items[i].Kind is InlineKind.LinkStart or InlineKind.Image or InlineKind.Math)
            {
                lowest = Math.Min(lowest, _items[i].AuxStart);
            }
        }

        for (int i = 0; i < _anchorCount; i++)
        {
            if (_anchors[i].Kind == AnchorKind.Bookmark)
            {
                lowest = Math.Min(lowest, _anchors[i].AuxStart);
            }
        }

        if (lowest == int.MaxValue)
        {
            AuxLength = 0;
            return;
        }

        if (lowest == 0)
        {
            return;
        }

        _aux.AsSpan(lowest, AuxLength - lowest).CopyTo(_aux);
        AuxLength -= lowest;
        for (int i = 0; i < _itemCount; i++)
        {
            if (_items[i].Kind is InlineKind.LinkStart or InlineKind.Image or InlineKind.Math)
            {
                _items[i].AuxStart -= lowest;
            }
        }

        for (int i = 0; i < _anchorCount; i++)
        {
            if (_anchors[i].Kind == AnchorKind.Bookmark)
            {
                _anchors[i] = _anchors[i] with { AuxStart = _anchors[i].AuxStart - lowest };
            }
        }
    }

    private void EnsureTextCapacity(int needed) => PooledArray.EnsureCapacity(ref _text, needed, TextLength, _textCapacity);
}

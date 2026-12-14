using Sight.Common.Text;

namespace PptSight.Internal.Slides;

/// <summary>
/// The text that the header routine reads for the shape of the last header: its alt text and, for a picture that plays media, the ids of the
/// relationships of the media. A header struct cannot hold bytes, so the walker's consumer reads them here, before it reads the next header.
/// </summary>
/// <remarks>
/// The alt text is the description of the shape (<c>descr</c>) with its title (<c>title</c>) after it when the title differs. Both are cleaned as text,
/// trimmed, and cut at a code point boundary.
/// </remarks>
internal sealed class ShapeDescription
{
    private const int MaxRelationshipIdBytes = 256;

    private readonly TextCleaner _cleaner;
    private readonly int _maxPartBytes;
    private readonly byte[] _alt;
    private readonly byte[] _ids = new byte[2 * MaxRelationshipIdBytes];
    private readonly byte[] _click = new byte[MaxRelationshipIdBytes];
    private int _clickLength;
    private int _altLength;
    private int _embedLength;
    private int _linkLength;

    public ShapeDescription(TextCleaner cleaner, int maxAltTextBytes)
    {
        _cleaner = cleaner;
        _maxPartBytes = maxAltTextBytes;
        _alt = new byte[(2 * maxAltTextBytes) + 1];
    }

    /// <summary>Gets the alt text of the shape. It is empty when the shape has none.</summary>
    public ReadOnlySpan<byte> Alt => _alt.AsSpan(0, _altLength);

    /// <summary>Gets the id of the relationship of <c>p14:media</c>, or an empty span.</summary>
    public ReadOnlySpan<byte> EmbedId => _ids.AsSpan(0, _embedLength);

    /// <summary>Gets the id of the relationship of <c>a:videoFile</c> or <c>a:audioFile</c>, or an empty span.</summary>
    public ReadOnlySpan<byte> LinkId => _ids.AsSpan(MaxRelationshipIdBytes, _linkLength);

    /// <summary>Gets the id of the relationship of the click link of the shape (<c>a:hlinkClick</c> of <c>p:cNvPr</c>), or an empty span.</summary>
    public ReadOnlySpan<byte> ClickId => _click.AsSpan(0, _clickLength);

    /// <summary>Gets a value indicating whether the click link of the shape jumps to a slide (<c>ppaction://hlinksldjump</c>), not to an address.</summary>
    public bool ClickIsSlideJump { get; private set; }

    /// <summary>Forgets the text of the shape before it.</summary>
    public void Clear()
    {
        _altLength = _embedLength = _linkLength = _clickLength = 0;
        ClickIsSlideJump = false;
    }

    /// <summary>
    /// Sets the click link of the shape. An action other than a slide jump is no link that PptSight writes, and neither is an id that is empty or too long.
    /// </summary>
    /// <param name="id">The relationship id.</param>
    /// <param name="action">The <c>action</c> attribute, or an empty span.</param>
    public void SetClick(ReadOnlySpan<byte> id, ReadOnlySpan<byte> action)
    {
        bool jump = action.SequenceEqual("ppaction://hlinksldjump"u8);
        if (id.IsEmpty || id.Length > _click.Length || !(action.IsEmpty || jump))
        {
            return;
        }

        id.CopyTo(_click);
        _clickLength = id.Length;
        ClickIsSlideJump = jump;
    }

    /// <summary>Sets the alt text from the raw attribute values of <c>cNvPr</c>.</summary>
    /// <param name="descr">The raw <c>descr</c>, or an empty span.</param>
    /// <param name="title">The raw <c>title</c>, or an empty span.</param>
    public void SetAlt(ReadOnlySpan<byte> descr, ReadOnlySpan<byte> title)
    {
        int length = CleanInto(descr, 0);
        if (!title.IsEmpty)
        {
            int start = length == 0 ? 0 : length + 1;
            int titleLength = CleanInto(title, start);
            ReadOnlySpan<byte> descrText = _alt.AsSpan(0, length);
            ReadOnlySpan<byte> titleText = _alt.AsSpan(start, titleLength);
            if (titleLength == 0 || (length > 0 && titleText.SequenceEqual(descrText)))
            {
                // The title adds nothing.
                _altLength = length;
                return;
            }

            if (length > 0)
            {
                _alt[length] = (byte)' ';
            }

            length = start + titleLength;
        }

        _altLength = length;
    }

    /// <summary>Sets the id of the relationship of <c>p14:media</c>. An id that is too long is ignored.</summary>
    public void SetEmbedId(ReadOnlySpan<byte> id)
    {
        if (id.Length <= MaxRelationshipIdBytes)
        {
            id.CopyTo(_ids);
            _embedLength = id.Length;
        }
    }

    /// <summary>Sets the id of the relationship of <c>a:videoFile</c> or <c>a:audioFile</c>. An id that is too long is ignored.</summary>
    public void SetLinkId(ReadOnlySpan<byte> id)
    {
        if (id.Length <= MaxRelationshipIdBytes)
        {
            id.CopyTo(_ids.AsSpan(MaxRelationshipIdBytes));
            _linkLength = id.Length;
        }
    }

    // Cleans a raw attribute value into the alt buffer at the start. Returns the length of the trimmed text, cut at a code point boundary.
    private int CleanInto(ReadOnlySpan<byte> raw, int start)
    {
        if (raw.IsEmpty)
        {
            return 0;
        }

        _cleaner.Reset();
        ReadOnlySpan<byte> text = Utf8WhiteSpace.TrimWhiteSpace(_cleaner.Clean(raw, isCData: false));
        if (text.Length > _maxPartBytes)
        {
            int cut = _maxPartBytes;
            while (cut > 0 && (text[cut] & 0xC0) == 0x80)
            {
                cut--;
            }

            text = Utf8WhiteSpace.TrimWhiteSpace(text[..cut]);
        }

        text.CopyTo(_alt.AsSpan(start));
        return text.Length;
    }
}

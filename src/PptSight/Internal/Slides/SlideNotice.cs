using System.Globalization;
using System.Text.Unicode;
using Sight.Common.Markdown;

namespace PptSight.Internal.Slides;

/// <summary>
/// The truncation notice of PptSight (PS-TRN-01): the limit, and the deck number of the slide where the output ends. The tag of a unit is the
/// number of its slide.
/// </summary>
internal sealed class SlideNotice : NoticeFormatter
{
    private readonly int _slideCount;

    public SlideNotice(int slideCount, long maxBytes)
    {
        _slideCount = slideCount;

        // The slide of the notice is never above the slide count, so the longest notice has the count for both numbers.
        Span<byte> probe = stackalloc byte[256];
        MaxLength = Write(probe, maxBytes, slideCount);
    }

    /// <inheritdoc/>
    public override int MaxLength { get; }

    /// <inheritdoc/>
    public override int Write(Span<byte> destination, long maxBytes, int unitTag)
    {
        // The interpolated handler formats the numbers as UTF-8 without a string.
        bool written = Utf8.TryWrite(
            destination,
            CultureInfo.InvariantCulture,
            $"> **[PptSight: output truncated at {maxBytes} bytes in slide {unitTag} of {_slideCount}; continue from slide {unitTag}]**\n",
            out int length);
        return written ? length : throw new InvalidOperationException("The notice does not fit its reservation.");
    }
}

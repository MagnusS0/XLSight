using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>
/// The filter policy of a walk: which shapes the walker drops. The walker reports every dropped shape as one
/// <see cref="WalkEvent.Skipped"/> event with the reason and the header, so a consumer can count or show what the policy removed.
/// </summary>
/// <param name="DropsFooterPlaceholders">Drop the date, slide-number and footer placeholders (PS-EXC-03, PS-EXC-04).</param>
/// <param name="DropsHiddenShapes">Drop the shapes that the author hid, with their children (PS-EXC-08).</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct ShapePolicy(bool DropsFooterPlaceholders, bool DropsHiddenShapes)
{
    /// <summary>Gets the policy of the Markdown output: it drops the exclusions that the contract lists.</summary>
    public static ShapePolicy Markdown { get; } = new(DropsFooterPlaceholders: true, DropsHiddenShapes: true);

    /// <summary>Gets the policy that keeps every shape, for a reader that wants to see them all.</summary>
    public static ShapePolicy KeepAll { get; } = new(DropsFooterPlaceholders: false, DropsHiddenShapes: false);

    /// <summary>Decides about a shape.</summary>
    /// <param name="header">The header of the shape.</param>
    /// <param name="reason">The reason, when the policy drops the shape.</param>
    /// <returns><see langword="true"/> when the policy drops the shape.</returns>
    public bool TryDrop(in ShapeHeader header, out SkipReason reason)
    {
        if (DropsHiddenShapes && header.IsHidden)
        {
            reason = SkipReason.HiddenShape;
            return true;
        }

        if (DropsFooterPlaceholders && header.IsPlaceholder)
        {
            switch (header.Type)
            {
                case PlaceholderType.Date or PlaceholderType.SlideNumber:
                    reason = SkipReason.DateOrSlideNumber;
                    return true;
                case PlaceholderType.Footer:
                    reason = SkipReason.Footer;
                    return true;
            }
        }

        reason = default;
        return false;
    }
}

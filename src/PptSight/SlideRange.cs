using System.Globalization;
using System.Runtime.InteropServices;

namespace PptSight;

/// <summary>
/// A range of slide numbers. Slide numbers start at 1 and both ends are included. The range has no
/// upper end when it comes from <see cref="From(int)"/>.
/// </summary>
/// <remarks>
/// A range selects slides by their position in the presentation, not by the number that PowerPoint shows.
/// A range that starts after the last slide selects no slides. The default value selects every slide.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
public readonly record struct SlideRange
{
    // Stored as offsets so that default(SlideRange) is the valid range "every slide".
    private readonly int _startOffset;
    private readonly int _end;

    /// <summary>Initializes a range from <paramref name="start"/> to <paramref name="end"/>, both included.</summary>
    /// <param name="start">The first slide number, at least 1.</param>
    /// <param name="end">The last slide number. It must not be less than <paramref name="start"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="start"/> is less than 1, or <paramref name="end"/> is less than <paramref name="start"/>.
    /// </exception>
    public SlideRange(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(start, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        _startOffset = start - 1;
        _end = end;
    }

    private SlideRange(int start)
    {
        _startOffset = start - 1;
        _end = 0;
    }

    /// <summary>Gets the first slide number, which is at least 1.</summary>
    public int Start => _startOffset + 1;

    /// <summary>Gets the last slide number, or <see langword="null"/> when the range has no upper end.</summary>
    public int? End => _end == 0 ? null : _end;

    /// <summary>Creates a range from <paramref name="start"/> to the last slide.</summary>
    /// <param name="start">The first slide number, at least 1.</param>
    /// <returns>A range without an upper end.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is less than 1.</exception>
    public static SlideRange From(int start)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(start, 1);
        return new SlideRange(start);
    }

    /// <summary>Returns the range as text, such as <c>3-5</c> or <c>12-</c>.</summary>
    /// <returns>The first slide number, a hyphen, and the last slide number if the range has one.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Start}-{End}");
}

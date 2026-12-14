using Sight.Common.Markdown;

namespace PptSight.Internal.Slides;

/// <summary>
/// The automatic numbers of one text body. A run of numbered paragraphs at one level has one scheme and one start value, and its next number follows the
/// last one. A paragraph at a shallower level ends the runs below it, and so does a paragraph without a number at the same level, or a numbered
/// paragraph that has another scheme or start value. A paragraph that writes nothing changes no run.
/// </summary>
internal sealed class ListCounters
{
    private readonly int[] _last = new int[ListItemMarker.MaxLevels];
    private readonly ListLevel[] _run = new ListLevel[ListItemMarker.MaxLevels];

    /// <summary>Starts a text body: no run is open.</summary>
    public void Reset() => Array.Clear(_run);

    /// <summary>Gets the number that a numbered paragraph gets. The call changes nothing.</summary>
    /// <param name="level">The level of the paragraph, 0 to 8.</param>
    /// <param name="style">The bullet of the paragraph, with <see cref="BulletKind.Number"/>.</param>
    public int Next(int level, in ListLevel style) =>
        _run[level] == style ? (_last[level] < int.MaxValue ? _last[level] + 1 : int.MaxValue) : style.StartAt;

    /// <summary>Records a paragraph that wrote text, with the number that <see cref="Next"/> gave it.</summary>
    /// <param name="level">The level of the paragraph.</param>
    /// <param name="style">The bullet of the paragraph.</param>
    /// <param name="number">The number of the paragraph, ignored when the paragraph has no number.</param>
    public void Commit(int level, in ListLevel style, int number)
    {
        if (style.Kind == BulletKind.Number)
        {
            _run[level] = style;
            _last[level] = number;
            Array.Clear(_run, level + 1, _run.Length - level - 1);
        }
        else
        {
            Array.Clear(_run, level, _run.Length - level);
        }
    }
}

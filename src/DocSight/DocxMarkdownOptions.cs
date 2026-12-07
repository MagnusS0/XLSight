using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;

namespace DocSight;

/// <summary>Options for <see cref="DocxMarkdown"/>.</summary>
public sealed class DocxMarkdownOptions
{
    private long _maxOutputBytes = long.MaxValue;

    /// <summary>
    /// Gets the most bytes of Markdown that DocSight writes, including the truncation notice. The default has no limit.
    /// </summary>
    /// <value>
    /// A value of at least 0. When the output reaches the limit, DocSight stops after the last complete
    /// block or other flush unit that fits, then writes a notice. The result reports the truncation
    /// through <see cref="DocxMarkdownResult.IsTruncated"/>. If even the notice does not fit, the output is empty.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long MaxOutputBytes
    {
        get => _maxOutputBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _maxOutputBytes = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether DocSight writes <c>&lt;!-- page N --&gt;</c> where a page starts. The default is <see langword="true"/>.
    /// </summary>
    /// <value>
    /// <see langword="true"/> to write a marker at each page start that Word recorded. The first page has no marker. A file that Word has not
    /// laid out, such as one that another program saved, has no markers. Set the value to <see langword="false"/> to get the text without them.
    /// </value>
    /// <remarks>
    /// The number is the physical page. A section that restarts the numbering (for example roman front matter) does not change it, so it can
    /// differ from the page number that Word shows and that a table of contents lists.
    /// </remarks>
    public bool PageMarkers { get; init; } = true;

    internal DocxLimits? Limits { get; init; }

    internal DeviationRecorder? Deviations { get; init; }

    internal IBlockObserver? BlockObserver { get; init; }
}

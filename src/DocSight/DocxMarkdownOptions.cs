using DocSight.Internal.Diagnostics;
using DocSight.Internal.Package;

namespace DocSight;

/// <summary>Options for <see cref="DocxMarkdown"/>.</summary>
public sealed class DocxMarkdownOptions
{
    private long? _maxOutputBytes;

    /// <summary>Gets the shared default options instance.</summary>
    public static DocxMarkdownOptions Default { get; } = new();

    /// <summary>
    /// Gets or initializes the most bytes of Markdown that DocSight writes, including the truncation notice. The default, <see langword="null"/>, has no limit.
    /// </summary>
    /// <value>
    /// <see langword="null"/> for no limit, or a value of at least 0. When the output reaches the limit, DocSight truncates it: it stops after the last complete
    /// unit that fits (a heading, a paragraph, a list item, a table, or a piece of a long one), then writes a notice. The result reports the truncation
    /// through <see cref="DocxMarkdownResult.IsTruncated"/>. If even the notice does not fit, the output is empty.
    /// </value>
    /// <remarks>Set a limit when you convert input that you do not trust: a small file can expand to a very large output.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long? MaxOutputBytes
    {
        get => _maxOutputBytes;
        init
        {
            if (value is { } limit)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(limit, nameof(value));
            }

            _maxOutputBytes = value;
        }
    }

    internal DocxLimits? Limits { get; init; }

    internal DeviationRecorder? Deviations { get; init; }

    internal IBlockObserver? BlockObserver { get; init; }
}

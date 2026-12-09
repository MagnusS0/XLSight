namespace DocSight;

/// <summary>The totals of one conversion.</summary>
public sealed class DocxMarkdownResult
{
    /// <summary>Gets the number of bytes written to the output, including a truncation notice.</summary>
    public required long BytesWritten { get; init; }

    /// <summary>Gets the number of blocks written.</summary>
    /// <value>
    /// The next free block ordinal: the blocks have the ordinals 0 to <c>BlockCount - 1</c>.
    /// </value>
    public required int BlockCount { get; init; }

    /// <summary>
    /// Gets a value that indicates whether the output reached <see cref="DocxMarkdownOptions.MaxOutputBytes"/>,
    /// so that the document continues past the last block written.
    /// </summary>
    public required bool IsTruncated { get; init; }
}

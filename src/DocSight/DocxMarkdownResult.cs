using System.Runtime.InteropServices;

namespace DocSight;

/// <summary>The totals of one conversion.</summary>
/// <param name="BytesWritten">The number of bytes written to the output, including a truncation notice.</param>
/// <param name="BlockCount">
/// The number of blocks written. This is the next free block ordinal: the blocks have the ordinals 0 to
/// <c>BlockCount - 1</c>.
/// </param>
/// <param name="IsTruncated">
/// Whether the output reached <see cref="DocxMarkdownOptions.MaxOutputBytes"/>, so that the document
/// continues past the last block written.
/// </param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct DocxMarkdownResult(long BytesWritten, int BlockCount, bool IsTruncated);

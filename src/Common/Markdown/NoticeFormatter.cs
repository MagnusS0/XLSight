namespace Sight.Common.Markdown;

/// <summary>
/// Writes the truncation notice that the <see cref="OutputGate"/> puts after the last unit that fits. A product gives the gate
/// the formatter that has its wording.
/// </summary>
internal abstract class NoticeFormatter
{
    /// <summary>
    /// Gets the most bytes that <see cref="Write"/> writes, with the line end. The gate reserves them when it tests whether a unit fits, so the
    /// number must be correct for the limit that the formatter was made for. A value that is too small lets the output pass the limit.
    /// </summary>
    public abstract int MaxLength { get; }

    /// <summary>Writes the notice, including its final line end.</summary>
    /// <param name="destination">A buffer of at least <see cref="MaxLength"/> bytes.</param>
    /// <param name="maxBytes">The output limit of the gate.</param>
    /// <param name="unitTag">The tag of the first unit that the cut dropped (<see cref="OutputGate.SetUnitTag"/>).</param>
    /// <returns>The number of bytes written, at most <see cref="MaxLength"/>.</returns>
    public abstract int Write(Span<byte> destination, long maxBytes, int unitTag);
}

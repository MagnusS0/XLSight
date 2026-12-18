namespace Sight.Common.Markdown;

/// <summary>A notice that is the same text whatever the limit and the dropped unit.</summary>
/// <param name="text">The text as UTF-8, with its final line end.</param>
internal sealed class FixedNotice(byte[] text) : NoticeFormatter
{
    /// <inheritdoc/>
    public override int MaxLength => text.Length;

    /// <inheritdoc/>
    public override int Write(Span<byte> destination, long maxBytes, int unitTag)
    {
        text.CopyTo(destination);
        return text.Length;
    }
}

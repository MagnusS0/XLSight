namespace DocSight.Internal.Markdown;

/// <summary>Receives the content of a code block, in order, as bytes without markup.</summary>
internal interface ICodeSink
{
    /// <summary>Takes the next bytes of the content. A call never ends inside a UTF-8 sequence.</summary>
    /// <param name="content">The bytes.</param>
    /// <returns><see langword="false"/> when the receiver wants no more content, for example because the output gate refused a unit.</returns>
    public bool Content(ReadOnlySpan<byte> content);
}

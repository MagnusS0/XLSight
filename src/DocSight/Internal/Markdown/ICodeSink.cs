namespace DocSight.Internal.Markdown;

/// <summary>Receives the content of a code block, in order, as bytes without markup.</summary>
internal interface ICodeSink
{
    /// <summary>Takes the next bytes of the content. A call never ends inside a UTF-8 sequence.</summary>
    /// <param name="content">The bytes.</param>
    public void Content(ReadOnlySpan<byte> content);
}

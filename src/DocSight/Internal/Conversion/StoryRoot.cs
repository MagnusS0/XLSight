namespace DocSight.Internal.Conversion;

/// <summary>The kind of part that a <see cref="BodyReader"/> reads, which decides the root element that it accepts.</summary>
internal enum StoryRoot : byte
{
    /// <summary>The main document part, with the root element <c>w:document</c>.</summary>
    Document,

    /// <summary>The footnotes part, with the root element <c>w:footnotes</c>.</summary>
    Footnotes,

    /// <summary>The endnotes part, with the root element <c>w:endnotes</c>.</summary>
    Endnotes,
}

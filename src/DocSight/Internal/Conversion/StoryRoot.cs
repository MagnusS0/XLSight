namespace DocSight.Internal.Conversion;

/// <summary>The kind of part that a <see cref="BodyReader"/> reads, which decides the root element that it accepts.</summary>
internal enum StoryRoot : byte
{
    Document,

    Footnotes,

    Endnotes,
}

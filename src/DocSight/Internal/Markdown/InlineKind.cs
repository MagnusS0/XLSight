namespace DocSight.Internal.Markdown;

/// <summary>The kind of an <see cref="InlineItem"/>.</summary>
internal enum InlineKind : byte
{
    /// <summary>A range of text in the buffer, with one emphasis style.</summary>
    Text,

    /// <summary>A hard line break.</summary>
    HardBreak,
}

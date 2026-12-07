namespace DocSight.Internal.Markdown;

/// <summary>The kind of an <see cref="InlineItem"/>.</summary>
internal enum InlineKind : byte
{
    /// <summary>A range of text in the buffer, with one emphasis style.</summary>
    Text,

    /// <summary>A hard line break.</summary>
    HardBreak,

    /// <summary>The start of link text. The item holds the destination.</summary>
    LinkStart,

    /// <summary>The end of link text.</summary>
    LinkEnd,

    /// <summary>A checked or unchecked check box (MD-SPC-03).</summary>
    Checkbox,
}

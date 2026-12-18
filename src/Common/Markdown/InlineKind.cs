namespace Sight.Common.Markdown;

/// <summary>The kind of an <see cref="InlineItem"/>.</summary>
internal enum InlineKind : byte
{
    /// <summary>A range of text in the buffer, with one emphasis style.</summary>
    Text,

    HardBreak,

    /// <summary>The start of link text. The item holds the destination.</summary>
    LinkStart,

    LinkEnd,

    /// <summary>A checked or unchecked check box (MD-SPC-03).</summary>
    Checkbox,

    /// <summary>A footnote or endnote reference. The number of the note is in <see cref="InlineItem.AuxStart"/> (MD-NOTE-01).</summary>
    NoteRef,

    /// <summary>An image with an external source (MD-LNK-05). The alt text and the target are in the auxiliary area.</summary>
    Image,

    /// <summary>An inline equation (MD-MTH-01). Its LaTeX is in the auxiliary area.</summary>
    Math,

    /// <summary>An inline HTML tag (<see cref="HtmlTag"/>). The number of the tag is in <see cref="InlineItem.AuxStart"/>.</summary>
    Tag,
}

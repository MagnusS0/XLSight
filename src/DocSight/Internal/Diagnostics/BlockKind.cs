namespace DocSight.Internal.Diagnostics;

/// <summary>The kind of an output block that <see cref="IBlockObserver"/> reports.</summary>
internal enum BlockKind : byte
{
    /// <summary>A paragraph.</summary>
    Paragraph,

    /// <summary>A heading.</summary>
    Heading,

    /// <summary>A list item at any depth (MD-ORD-02). Its further blocks belong to it.</summary>
    ListItem,

    /// <summary>A table. The first unit that DocSight writes for a table carries the block. An unwrapped layout table (MD-TBL-08) is one block too.</summary>
    Table,

    /// <summary>A block quote, with all its paragraphs (MD-BLK-11).</summary>
    Quote,

    /// <summary>A code block (MD-BLK-12).</summary>
    Code,

    /// <summary>A footnote or endnote definition (MD-NOTE-03). The first unit of the definition carries the block, whatever blocks the definition holds.</summary>
    NoteDefinition,

    /// <summary>A display equation, written as a <c>$$</c> block (MD-MTH-02).</summary>
    Math,
}

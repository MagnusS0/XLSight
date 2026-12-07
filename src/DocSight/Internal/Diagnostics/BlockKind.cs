namespace DocSight.Internal.Diagnostics;

/// <summary>The kind of an output block that <see cref="IBlockObserver"/> reports.</summary>
internal enum BlockKind : byte
{
    /// <summary>A paragraph.</summary>
    Paragraph,

    /// <summary>A heading.</summary>
    Heading,

    /// <summary>A table. The first unit that DocSight writes for a table carries the block. An unwrapped layout table (MD-TBL-08) is one block too.</summary>
    Table,
}

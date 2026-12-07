namespace DocSight.Internal.Diagnostics;

/// <summary>The kind of an output block that <see cref="IBlockObserver"/> reports.</summary>
internal enum BlockKind : byte
{
    /// <summary>A paragraph.</summary>
    Paragraph,

    /// <summary>A heading.</summary>
    Heading,

    /// <summary>A table. Until tables have their own rendering, the first paragraph of a table stands for the table.</summary>
    Table,
}

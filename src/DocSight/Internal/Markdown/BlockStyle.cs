namespace DocSight.Internal.Markdown;

/// <summary>The block style that a paragraph has when it is neither a heading nor a list item (MD-BLK-11, MD-BLK-12).</summary>
internal enum BlockStyle : byte
{
    /// <summary>An ordinary paragraph.</summary>
    None,

    /// <summary>A paragraph of a block quote (MD-BLK-11).</summary>
    Quote,

    /// <summary>A paragraph of a code block (MD-BLK-12).</summary>
    Code,
}

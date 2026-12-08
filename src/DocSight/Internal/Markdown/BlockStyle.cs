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

    /// <summary>A display equation: the paragraph holds one math item and is written as a <c>$$</c> block (MD-MTH-02). A table cell writes it as an inline span.</summary>
    Math,
}

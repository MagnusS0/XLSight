namespace DocSight.Internal.Tables;

/// <summary>The type that a table cell's plain text has, for header detection (MD-TBL-02).</summary>
internal enum PlainKind : byte
{
    /// <summary>The cell has no text, or its content is not plain paragraphs.</summary>
    Blank,

    /// <summary>A number, such as <c>1,234.5</c> or <c>12%</c>.</summary>
    Number,

    /// <summary>One of <c>true</c>, <c>false</c>, <c>yes</c> and <c>no</c>, in any case.</summary>
    Boolean,

    /// <summary>A numeric date or time.</summary>
    Date,

    /// <summary>Any other text.</summary>
    Text,
}

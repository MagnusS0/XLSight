namespace DocSight.Internal.Markdown;

/// <summary>What a character next to an emphasis marker is, for the flanking rules of CommonMark.</summary>
internal enum Neighbour : byte
{
    /// <summary>A letter, a digit, or any other character that is neither white space nor punctuation.</summary>
    Word,

    /// <summary>Unicode white space, or the start or the end of the line.</summary>
    Space,

    /// <summary>Punctuation.</summary>
    Punctuation,
}

namespace DocSight.Internal.Markdown;

/// <summary>
/// A set of pairable delimiter characters (MD-ESC-03): the delimiters that a later part of the line can supply as a partner,
/// and, for a table cell, the openers that an earlier block of the cell left unescaped.
/// </summary>
[Flags]
internal enum Delims : byte
{
    None = 0,

    Star = 1,

    Underscore = 2,

    Tilde = 4,

    Backtick = 8,

    CloseBracket = 16,

    Dollar = 32,

    /// <summary>
    /// Only in the carry of a table cell: an unescaped <c>[</c> that an earlier block of the cell left. Every <c>]</c> of a later block is
    /// then escaped, so no link can form across the <c>&lt;br&gt;</c>.
    /// </summary>
    OpenBracket = 64,

    /// <summary>Everything that a later part can supply as a partner. A piece of a long paragraph assumes it for every run.</summary>
    Partners = Star | Underscore | Tilde | Backtick | CloseBracket | Dollar,
}

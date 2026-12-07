namespace DocSight.Internal.Markdown;

/// <summary>
/// A set of pairable delimiter characters (MD-ESC-03): the delimiters that a later part of the line can supply as a partner,
/// and, for a table cell, the openers that an earlier block of the cell left unescaped.
/// </summary>
[Flags]
internal enum Delims : byte
{
    /// <summary>No delimiter.</summary>
    None = 0,

    /// <summary><c>*</c>.</summary>
    Star = 1,

    /// <summary><c>_</c>.</summary>
    Underscore = 2,

    /// <summary><c>~</c>.</summary>
    Tilde = 4,

    /// <summary>A backtick.</summary>
    Backtick = 8,

    /// <summary><c>]</c>.</summary>
    CloseBracket = 16,

    /// <summary><c>$</c>.</summary>
    Dollar = 32,

    /// <summary>
    /// Only in the carry of a table cell: an unescaped <c>[</c> that an earlier block of the cell left. Every <c>]</c> of a later block is
    /// then escaped, so no link can form across the <c>&lt;br&gt;</c>.
    /// </summary>
    OpenBracket = 64,

    /// <summary>Everything that a later part can supply as a partner. A piece of a long paragraph assumes it for every run.</summary>
    Partners = Star | Underscore | Tilde | Backtick | CloseBracket | Dollar,
}

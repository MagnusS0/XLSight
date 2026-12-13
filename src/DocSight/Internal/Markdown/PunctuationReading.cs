namespace DocSight.Internal.Markdown;

/// <summary>A way that a renderer decides which characters are punctuation, for the flanking rules of CommonMark (MD-INL-10).</summary>
internal enum PunctuationReading : byte
{
    /// <summary>ASCII punctuation and the Unicode punctuation categories P, except <c>~</c>, which is an ordinary character (one reading of cmark-gfm).</summary>
    Narrow,

    /// <summary>ASCII punctuation and the Unicode punctuation categories P, with <c>~</c> as punctuation (the other reading of cmark-gfm).</summary>
    NarrowWithTilde,

    /// <summary>The categories of <see cref="NarrowWithTilde"/> and the Unicode symbol categories S (CommonMark 0.31, markdown-it).</summary>
    Wide,

    /// <summary>The categories of <see cref="Wide"/>, except <c>~</c>, which is an ordinary character: no renderer reads this way today, but one that moved to the wide definition and kept the tilde would.</summary>
    WideTildeIsOrdinary,
}

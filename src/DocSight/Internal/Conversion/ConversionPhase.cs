namespace DocSight.Internal.Conversion;

/// <summary>The part of the document that a <see cref="DocxConversion"/> reads. The phases run in the order of their values.</summary>
internal enum ConversionPhase : byte
{
    /// <summary>The header parts, when the options ask for them (MD-DOC-10).</summary>
    Headers,

    Body,

    /// <summary>The footer parts, when the options ask for them (MD-DOC-10).</summary>
    Footers,

    /// <summary>The footnotes part, when it has a note that shows something.</summary>
    Footnotes,

    /// <summary>The endnotes part, when it has a note that shows something.</summary>
    Endnotes,

    /// <summary>The comments part, when the options ask for it and it has a comment that shows something (MD-NOTE-05).</summary>
    Comments,

    Done,
}

namespace DocSight.Internal.Conversion;

/// <summary>The part of the document that a <see cref="DocxConversion"/> reads. The phases run in the order of their values.</summary>
internal enum ConversionPhase : byte
{
    Body,

    /// <summary>The footnotes part, when it has a note that shows something.</summary>
    Footnotes,

    /// <summary>The endnotes part, when it has a note that shows something.</summary>
    Endnotes,

    Done,
}

using DocSight.Internal.Numbering;
using DocSight.Internal.Styles;
using Sight.Common.Markdown;

namespace DocSight.Internal.Package;

/// <summary>
/// The limits that bound how much DocSight reads from a package. The defaults are the product
/// limits; tests create smaller values to reach a limit without large inputs.
/// </summary>
internal sealed record DocxLimits
{
    public static DocxLimits Default { get; } = new();

    /// <summary>
    /// Gets the most entries that the zip directory of a package may hold. A package with more fails with a limit error
    /// before the archive reads the directory. A Word document has fewer than 200 entries.
    /// </summary>
    public int MaxPackageEntries { get; init; } = 4096;

    /// <summary>
    /// Gets the most bytes that the zip central directory may span. A package with a larger directory fails with a limit error.
    /// A directory of 4096 entries with ordinary names is about 450 KiB.
    /// </summary>
    public long MaxCentralDirectoryBytes { get; init; } = 1024 * 1024;

    /// <summary>
    /// Gets the most bytes that the asynchronous methods copy into memory from an input stream that cannot seek. A larger input
    /// fails with a limit error. The limit does not apply to a seekable stream or a file, which are read in place.
    /// </summary>
    public long MaxBufferedInputBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Gets the most bytes DocSight reads from the main document part.</summary>
    public long MaxMainPartBytes { get; init; } = 128L * 1024 * 1024;

    /// <summary>Gets the most bytes DocSight reads from any other part, such as a relationships part.</summary>
    public long MaxAuxiliaryPartBytes { get; init; } = 32L * 1024 * 1024;

    /// <summary>
    /// Gets the most inflated bytes that one conversion reads from chart and diagram parts together (MD-LIM-08). A drawing is charged the
    /// bytes that were inflated for it, and at least 4 KiB.
    /// </summary>
    public long MaxDrawingPartBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>
    /// Gets the most inflated bytes that one conversion reads from header and footer parts and their relationships parts together. A header or
    /// footer part is read twice, once to compare its text and once to write it, so it is charged twice.
    /// </summary>
    public long MaxStoryPartBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>
    /// Gets the inflated size above which the ratio check starts. Small parts can have a high
    /// ratio without harm, for example a part with a long run of spaces.
    /// </summary>
    public long RatioCheckThresholdBytes { get; init; } = 8L * 1024 * 1024;

    /// <summary>Gets the most inflated bytes per compressed byte that a part may have after the threshold.</summary>
    public int MaxInflateRatio { get; init; } = 512;

    /// <summary>Gets the most relationships that a <see cref="RelationshipTable"/> keeps.</summary>
    public int MaxRelationships { get; init; } = 4096;

    /// <summary>Gets the most bytes that a <see cref="RelationshipTable"/> uses for relationship ids and targets.</summary>
    public int MaxRelationshipArenaBytes { get; init; } = 256 * 1024;

    /// <summary>Gets the most styles that a <see cref="StyleTable"/> keeps.</summary>
    public int MaxStyles { get; init; } = 4096;

    /// <summary>Gets the most bytes that a <see cref="StyleTable"/> uses for style ids and <c>basedOn</c> references.</summary>
    public int MaxStyleArenaBytes { get; init; } = 256 * 1024;

    /// <summary>Gets the most abstract numbering definitions that a numbering part may hold. A part with more fails with a limit error (MD-LIM-07).</summary>
    public int MaxAbstractNums { get; init; } = 1024;

    /// <summary>Gets the most numbering instances (<c>w:num</c>) that a numbering part may hold.</summary>
    public int MaxNums { get; init; } = 4096;

    /// <summary>Gets the most level overrides, and the most replacement levels, that a numbering part may hold.</summary>
    public int MaxLevelOverrides { get; init; } = 4096;

    /// <summary>Gets the most bytes that a <see cref="NumberingTable"/> uses for level texts and style ids.</summary>
    public int MaxNumberingArenaBytes { get; init; } = 256 * 1024;

    /// <summary>
    /// Gets the most footnotes and endnotes with visible content that a document may have. A blank note takes no slot. A note above the limit,
    /// and every reference to it, is left out of the output (MD-LIM-04). Each note takes 12 bytes, so the default is 192 KiB.
    /// </summary>
    public int MaxNotes { get; init; } = DefaultMaxNotes;

    /// <summary>
    /// The default of <see cref="MaxNotes"/>. The type is <see cref="ushort"/> on purpose: a note number is a <see cref="ushort"/> in
    /// <see cref="NoteRecord"/>, so a default above 65,535 does not compile until the field is widened.
    /// </summary>
    public const ushort DefaultMaxNotes = 16384;

    /// <summary>
    /// Gets the most bookmark names that the link target table holds (MD-LNK-04): 8,192 names in at most 16,384 slots (144 KiB). Past the limit a new name is
    /// not recorded, so a link to it gets no anchor and a bookmark with that name gets none. The conversion counts the refusals (MD-LIM-01).
    /// </summary>
    public int MaxLinkTargets { get; init; } = LinkTargetTable.DefaultMaxNames;

    /// <summary>Gets the number of bytes requested from a part stream per read. Tests lower it to vary where text chunks split.</summary>
    public int LexerReadSize { get; init; } = Sight.Common.Xml.XmlLexer.DefaultReadSize;

    /// <summary>Gets the most bytes of text that the paragraph buffer holds before it writes the paragraph in pieces (MD-LIM-02).</summary>
    public int ParagraphBufferBytes { get; init; } = 64 * 1024;

    /// <summary>Gets the most items (text, breaks, link marks, check boxes) that the paragraph buffer holds before it writes the paragraph in pieces (MD-LIM-02).</summary>
    public int ParagraphBufferItems { get; init; } = InlineBuffer.MaxItems;

    /// <summary>
    /// Gets the most rows that the table buffer holds before a table is written row by row (MD-LIM-03). Header detection
    /// reads a window of 51 rows, so a value below 52 only changes tests.
    /// </summary>
    public int TableBufferRows { get; init; } = 256;

    /// <summary>
    /// Gets the most bytes that the table buffer holds before a table is written row by row (MD-LIM-03). The count includes
    /// the text of the cells and a fixed charge for each buffered cell and row.
    /// </summary>
    public int TableBufferBytes { get; init; } = 256 * 1024;

    /// <summary>Gets the number of committed output bytes after which one conversion step returns to its caller.</summary>
    public int OutputFlushBytes { get; init; } = 32 * 1024;
}

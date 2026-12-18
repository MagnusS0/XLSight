using Sight.Common.Markdown;
using Sight.Common.Xml;

namespace PptSight.Internal.Package;

/// <summary>
/// The limits that bound how much PptSight reads from a package. The defaults are the product limits, sized for decks
/// (see <c>docs/pptsight-converting.md</c>); tests use smaller values to reach a limit without large inputs.
/// </summary>
internal sealed record PptxLimits
{
    public static PptxLimits Default { get; } = new();

    /// <summary>
    /// Gets the most entries that the zip directory of a package may hold. A package with more fails with a limit error
    /// before the archive reads the directory. <c>ZipArchive</c> keeps about 440 bytes for each entry, and the cap keeps 64
    /// concurrent archives of the same file inside 120 MB.
    /// </summary>
    public int MaxPackageEntries { get; init; } = 4096;

    /// <summary>Gets the most bytes that the zip central directory may span.</summary>
    public long MaxCentralDirectoryBytes { get; init; } = 512 * 1024;

    /// <summary>
    /// Gets the most bytes that the asynchronous methods copy into memory from an input stream that cannot seek. A larger input
    /// fails with a limit error. The limit does not apply to a seekable stream or a file, which are read in place.
    /// </summary>
    public long MaxBufferedInputBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Gets the most slides that the slide list of a presentation may hold.</summary>
    public int MaxSlides { get; init; } = 1000;

    /// <summary>Gets the most sections that PptSight reads. Slides in later sections have no section.</summary>
    public int MaxSections { get; init; } = 1024;

    /// <summary>Gets the most bytes PptSight reads from a slide, layout or master part.</summary>
    public long MaxSlidePartBytes { get; init; } = 32L * 1024 * 1024;

    /// <summary>
    /// Gets the most bytes that the chart and diagram parts of one conversion are charged together. A part is charged the size that the zip directory declares, and
    /// at least <see cref="MinimumDrawingPartCharge"/>, each time a frame opens it. A part that does not fit in what is left writes nothing, and the slide has the damage notice.
    /// </summary>
    public long MaxDrawingPartInflateBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Gets the least that a chart or diagram part is charged, so that many frames of one small part cannot make the conversion read the part without end.</summary>
    public long MinimumDrawingPartCharge { get; init; } = 4 * 1024;

    /// <summary>Gets the most series of a chart that become columns of its table. The chart line says how many series were left out (PS-CHT-01).</summary>
    public int MaxChartSeries { get; init; } = 64;

    /// <summary>Gets the most rows of a chart table. The chart line says how many rows were left out (PS-CHT-02).</summary>
    public int MaxChartRows { get; init; } = 512;

    /// <summary>Gets the bytes of text that all cells of a chart table share. A cell is also cut at 256 bytes.</summary>
    public int MaxChartTextBytes { get; init; } = 256 * 1024;

    /// <summary>Gets the most nodes of a SmartArt diagram that PptSight keeps. The diagram line says how many nodes were left out (PS-SMA-04).</summary>
    public int MaxDiagramNodes { get; init; } = 1024;

    /// <summary>Gets the most bytes of text of one SmartArt node. The text is cut at a code point.</summary>
    public int MaxDiagramNodeBytes { get; init; } = 1024;

    /// <summary>Gets the most comments of one slide that PptSight keeps, replies included. The comments section says how many were left out (PS-CMT-03).</summary>
    public int MaxSlideComments { get; init; } = 256;

    /// <summary>Gets the bytes of text that the comments of one slide share. A comment past it is counted as left out. One comment is also cut at <see cref="MaxCommentTextBytes"/>.</summary>
    public int MaxSlideCommentBytes { get; init; } = 256 * 1024;

    /// <summary>Gets the most bytes of text of one comment. The text is cut at a code point and ends with an ellipsis (PS-CMT-03).</summary>
    public int MaxCommentTextBytes { get; init; } = 8 * 1024;

    /// <summary>Gets the most comment authors that PptSight reads from the authors parts together. The comments of later authors have no name (PS-CMT-04).</summary>
    public int MaxCommentAuthors { get; init; } = 1024;

    /// <summary>Gets the most bytes of the name of a comment author. The name is cut at a code point.</summary>
    public int MaxAuthorNameBytes { get; init; } = 128;

    /// <summary>Gets the most bytes PptSight reads from the presentation part and from relationships and content-type parts.</summary>
    public long MaxAuxiliaryPartBytes { get; init; } = 4L * 1024 * 1024;

    /// <summary>Gets the most XML bytes that one operation inflates from all parts together. Media is never inflated.</summary>
    public long MaxInflateBytes { get; init; } = 128L * 1024 * 1024;

    /// <summary>
    /// Gets the inflated size above which the ratio check starts. Small parts can have a high
    /// ratio without harm, for example a part with a long run of spaces.
    /// </summary>
    public long RatioCheckThresholdBytes { get; init; } = 8L * 1024 * 1024;

    /// <summary>Gets the most inflated bytes per compressed byte that a part may have after <see cref="RatioCheckThresholdBytes"/>.</summary>
    public int MaxInflateRatio { get; init; } = 512;

    /// <summary>Gets the most relationships that a <see cref="RelationshipTable"/> keeps. Later ones are dropped.</summary>
    public int MaxRelationships { get; init; } = 4096;

    /// <summary>Gets the most bytes that a <see cref="RelationshipTable"/> uses for relationship ids and targets. Later relationships are dropped.</summary>
    public int MaxRelationshipArenaBytes { get; init; } = 256 * 1024;

    /// <summary>Gets the deepest element nesting of a part. A start tag beyond it fails with a limit error.</summary>
    public int MaxElementDepth { get; init; } = 256;

    /// <summary>Gets the deepest nesting of group shapes.</summary>
    public int MaxGroupDepth { get; init; } = 32;

    /// <summary>Gets the largest start tag, in bytes, whose attributes PptSight reads. The presentation part must not exceed it.</summary>
    public int MaxTagBytes { get; init; } = XmlLexer.DefaultMaxTagBytes;

    /// <summary>Gets the most layouts whose placeholder table stays in memory. The output does not depend on it.</summary>
    public int MaxLayoutCacheEntries { get; init; } = 256;

    /// <summary>Gets the most masters whose text styles stay in memory. The output does not depend on it.</summary>
    public int MaxMasterCacheEntries { get; init; } = 128;

    /// <summary>Gets the most placeholders that the table of one layout keeps.</summary>
    public int MaxLayoutPlaceholders { get; init; } = 64;

    /// <summary>Gets the bytes of text that the paragraph buffer holds. A longer paragraph is written in pieces, and the output does not depend on the size.</summary>
    public int ParagraphBufferBytes { get; init; } = 64 * 1024;

    /// <summary>Gets the most items (runs, breaks, links, tags) that the paragraph buffer holds. A paragraph with more is written in pieces.</summary>
    public int ParagraphBufferItems { get; init; } = InlineBuffer.MaxItems;

    /// <summary>Gets the most rows that one table may have. A table with more fails the conversion with a limit error.</summary>
    public int MaxTableRows { get; init; } = 1000;

    /// <summary>Gets the most cells that one table may have, covered cells included. A table with more fails the conversion with a limit error.</summary>
    public int MaxTableCells { get; init; } = 4096;

    /// <summary>Gets the most rows that the table writer holds before it writes a table row by row. The output does not depend on it.</summary>
    public int TableBufferRows { get; init; } = 256;

    /// <summary>Gets the most bytes that the table writer holds before it writes a table row by row. The output does not depend on it.</summary>
    public int TableBufferBytes { get; init; } = 256 * 1024;

    /// <summary>Gets the most bytes of alt text that PptSight keeps for a shape: the description and the title are each cut here.</summary>
    public int MaxAltTextBytes { get; init; } = 4096;

    /// <summary>Gets the most bytes of text in a slide heading. The heading is cut at a code point and ends with an ellipsis.</summary>
    public int MaxHeadingBytes { get; init; } = 1024;

    /// <summary>Gets the most bytes of a section name in the flags comment.</summary>
    public int MaxSectionNameBytes { get; init; } = 256;

    /// <summary>Gets the number of bytes requested from a part stream per read. Tests lower it to vary where text chunks split.</summary>
    public int LexerReadSize { get; init; } = XmlLexer.DefaultReadSize;

    /// <summary>Gets the number of committed output bytes after which one conversion step returns to its caller.</summary>
    public int OutputFlushBytes { get; init; } = 32 * 1024;
}

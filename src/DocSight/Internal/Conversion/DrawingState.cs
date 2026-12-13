using System.Runtime.InteropServices;

namespace DocSight.Internal.Conversion;

/// <summary>
/// The state of the drawing that is open in the run, as one small value (MD-LNK-05). The alt text and the <c>ProgID</c> are not in the
/// struct: they are in the reader's drawing text array, which the struct counts. An external image target is not copied either, because
/// the relationship table keeps its bytes for the whole conversion.
/// </summary>
[StructLayout(LayoutKind.Auto)]
internal struct DrawingState
{
    /// <summary>The longest alt text that the reader keeps, in bytes (MD-LIM-01). A longer text is cut at a code point.</summary>
    public const int MaxAltTextBytes = 4096;

    /// <summary>The longest <c>ProgID</c> that the reader keeps, in bytes.</summary>
    public const int MaxProgIdBytes = 64;

    /// <summary>The reader depth of the outermost <c>w:drawing</c>, <c>w:pict</c> or <c>w:object</c> of the run, or -1 when no drawing is open.</summary>
    public int RootDepth;

    /// <summary>What the drawing holds.</summary>
    public DrawingFlags Flags;

    /// <summary>The number of bytes of alt text at the start of the drawing text array.</summary>
    public int AltLength;

    /// <summary>The number of bytes of <c>ProgID</c> after the alt text.</summary>
    public int ProgIdLength;

    /// <summary>The reader depth of the first <c>wp:docPr</c> while the reader is inside it, else -1. A decorative mark counts only there.</summary>
    public int DocPrDepth;

    /// <summary>
    /// Which attribute gave the image relationship: 3 for <c>r:embed</c> of the first <c>a:blip</c>, 2 for its <c>r:link</c>, 1 for
    /// <c>r:id</c> of the first <c>v:imagedata</c>, 0 for none. The first <c>a:blip</c> wins over every <c>v:imagedata</c>.
    /// </summary>
    public byte ImageRank;

    /// <summary>The position in the relationship table of the image relationship, or -1 when the table has no relationship with that id.</summary>
    public int ImageRecord;

    /// <summary>The position in the relationship table of the relationship of the first chart, or -1 when there is none or the table has no relationship with that id.</summary>
    public int ChartRecord;

    /// <summary>The position in the relationship table of the relationship of the first diagram, or -1 when there is none or the table has no relationship with that id.</summary>
    public int DiagramRecord;

    /// <summary>Tests whether the drawing holds any of the given things.</summary>
    /// <param name="flags">The things to look for.</param>
    /// <returns><see langword="true"/> when at least one is set.</returns>
    public readonly bool Has(DrawingFlags flags) => (Flags & flags) != DrawingFlags.None;

    /// <summary>Gets a state with no open drawing.</summary>
    public static DrawingState Closed => new() { RootDepth = -1, DocPrDepth = -1, ImageRecord = -1, ChartRecord = -1, DiagramRecord = -1 };

    /// <summary>Starts a drawing at the given depth.</summary>
    /// <param name="depth">The depth of the drawing element.</param>
    /// <returns>The state of a drawing that holds nothing yet.</returns>
    public static DrawingState Open(int depth) => new() { RootDepth = depth, DocPrDepth = -1, ImageRecord = -1, ChartRecord = -1, DiagramRecord = -1 };
}

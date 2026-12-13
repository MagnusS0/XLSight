namespace DocSight.Internal.Conversion;

/// <summary>What the reader has met in the open drawing (MD-SPC-11).</summary>
[Flags]
internal enum DrawingFlags : byte
{
    /// <summary>Nothing yet.</summary>
    None = 0,

    /// <summary>A <c>wp:docPr</c> element was read. Only the first one gives the alt text.</summary>
    HasDocPr = 1,

    /// <summary>An <c>a:blip</c> element was read. Only the first one gives the image relationship.</summary>
    HasBlip = 2,

    /// <summary>A chart (<c>c:chart</c> with <c>r:id</c>). A chart is written as a title and a data table.</summary>
    Chart = 4,

    /// <summary>A SmartArt diagram (<c>dgm:relIds</c> with <c>r:dm</c>).</summary>
    Diagram = 8,

    /// <summary>An embedded object (<c>o:OLEObject</c>).</summary>
    Object = 16,

    /// <summary>The object has a <c>ProgID</c> attribute that is not empty.</summary>
    HasProgId = 32,

    /// <summary>The first <c>wp:docPr</c> holds <c>adec:decorative</c> with a true <c>val</c>: Word marks the picture as decorative (MD-LNK-05).</summary>
    Decorative = 64,
}

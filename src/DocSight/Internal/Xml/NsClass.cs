namespace DocSight.Internal.Xml;

/// <summary>
/// The namespace classes that DocSight tells apart. ISO Strict and Transitional URIs of the same
/// vocabulary map to one class, so code that reads a class cannot tell the two apart.
/// </summary>
internal enum NsClass : byte
{
    /// <summary>The element or prefix has no namespace in scope.</summary>
    Unbound,

    /// <summary>A namespace that DocSight does not read.</summary>
    Other,

    /// <summary>WordprocessingML.</summary>
    W,

    /// <summary>Office Open XML relationships.</summary>
    R,

    /// <summary>Markup Compatibility and Extensibility.</summary>
    MC,

    /// <summary>WordprocessingDrawing.</summary>
    WP,

    /// <summary>DrawingML main.</summary>
    A,

    /// <summary>DrawingML picture.</summary>
    Pic,

    /// <summary>DrawingML chart.</summary>
    Chart,

    /// <summary>DrawingML diagram.</summary>
    Dgm,

    /// <summary>Office math.</summary>
    M,

    /// <summary>VML.</summary>
    V,

    /// <summary>Office VML extensions.</summary>
    O,

    /// <summary>Word VML extensions.</summary>
    W10,

    /// <summary>WordprocessingShape (Word 2010).</summary>
    Wps,

    /// <summary>WordprocessingGroup (Word 2010).</summary>
    Wpg,

    /// <summary>Word 2010 WordprocessingML extensions.</summary>
    W14,

    /// <summary>The reserved <c>xml</c> prefix.</summary>
    Xml,

    /// <summary>Office 2019 decorative drawing extension (<c>adec</c>).</summary>
    Adec,
}

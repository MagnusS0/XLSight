namespace PptSight.Internal.Xml;

/// <summary>
/// The namespace classes that PptSight tells apart. ISO Strict and Transitional URIs of the same
/// vocabulary map to one class, so code that reads a class cannot tell the two apart.
/// </summary>
internal enum NsClass : byte
{
    /// <summary>The element or prefix has no namespace in scope.</summary>
    Unbound,

    /// <summary>A namespace that PptSight does not read.</summary>
    Other,

    /// <summary>PresentationML.</summary>
    P,

    /// <summary>DrawingML main.</summary>
    A,

    /// <summary>Office Open XML relationships.</summary>
    R,

    /// <summary>Markup Compatibility and Extensibility.</summary>
    MC,

    /// <summary>PowerPoint 2010 extensions (<c>p14</c>), such as sections.</summary>
    P14,

    /// <summary>Office 2010 drawing extensions (<c>a14</c>), such as math.</summary>
    A14,

    /// <summary>Office 2019 decorative drawing extension (<c>adec</c>).</summary>
    Adec,

    /// <summary>The reserved <c>xml</c> prefix.</summary>
    Xml,

    /// <summary>DrawingML chart (<c>c:</c>).</summary>
    Chart,

    /// <summary>Office extended charts (<c>cx:</c>), such as waterfall and funnel charts.</summary>
    Cx,

    /// <summary>DrawingML diagram (<c>dgm:</c>), the namespace of SmartArt.</summary>
    Dgm,

    /// <summary>Office math (<c>m:</c>), the namespace of the equations inside <c>a14:m</c>.</summary>
    Math,

    /// <summary>PowerPoint 2012 extensions (<c>p15</c>), the namespace of the thread of a legacy comment.</summary>
    P15,

    /// <summary>PowerPoint 2018 modern comments (<c>p188</c>).</summary>
    P188,

    /// <summary>Office 2013 chart extensions (<c>c15</c>), the namespace of the filtered lists of series.</summary>
    C15,
}

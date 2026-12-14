namespace PptSight.Internal.Slides;

/// <summary>The kind of a shape-tree child, from its element name.</summary>
internal enum ShapeKind : byte
{
    /// <summary>A shape (<c>p:sp</c>), including every text box and placeholder.</summary>
    Shape,

    /// <summary>A picture (<c>p:pic</c>).</summary>
    Picture,

    /// <summary>A table, chart, diagram or OLE frame (<c>p:graphicFrame</c>).</summary>
    GraphicFrame,

    /// <summary>A group of shapes (<c>p:grpSp</c>). The children of a kept group are walked in place.</summary>
    Group,

    /// <summary>A connector (<c>p:cxnSp</c>).</summary>
    Connector,

    /// <summary>A part that the shape tree embeds (<c>p:contentPart</c>), such as ink.</summary>
    ContentPart,
}

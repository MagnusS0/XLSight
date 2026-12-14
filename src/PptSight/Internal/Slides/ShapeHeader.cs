using System.Runtime.InteropServices;

namespace PptSight.Internal.Slides;

/// <summary>The fields of a shape that the header routine reads from its <c>nvXxPr</c> element.</summary>
[StructLayout(LayoutKind.Auto)]
internal struct ShapeHeader
{
    /// <summary>The placeholder index that means "no index": a slide placeholder can carry <see cref="uint.MaxValue"/>, which never matches a layout.</summary>
    public const uint AbsentIndex = uint.MaxValue;

    /// <summary>Gets the kind of the shape.</summary>
    public ShapeKind Kind { get; init; }

    /// <summary>
    /// Gets the position of the shape among the shapes of the tree in document order, from 0. A dropped shape counts, its children
    /// do not, and a group counts before its children. The same walk gives the same ordinal, so a scan can name a shape for a later pass.
    /// </summary>
    public int Ordinal { get; init; }

    /// <summary>Gets or sets a value indicating whether the author hid the shape (<c>cNvPr hidden</c>).</summary>
    public bool IsHidden { get; set; }

    /// <summary>Gets or sets a value indicating whether the author marked the shape as decorative. Only a header read with <see cref="ShapeNeeds.AltText"/> sets it.</summary>
    public bool IsDecorative { get; set; }

    /// <summary>Gets or sets the kind of media that the picture plays. Only a header read with <see cref="ShapeNeeds.Media"/> sets it.</summary>
    public MediaKind Media { get; set; }

    /// <summary>Gets or sets a value indicating whether the shape is a placeholder (<c>p:ph</c>).</summary>
    public bool IsPlaceholder { get; set; }

    /// <summary>Gets or sets a value indicating whether the placeholder has a <c>type</c> attribute.</summary>
    public bool HasType { get; set; }

    /// <summary>Gets or sets the type of the placeholder. It is <see cref="PlaceholderType.Obj"/> when the attribute is absent.</summary>
    public PlaceholderType Type { get; set; }

    /// <summary>Gets or sets a value indicating whether the placeholder has an index that can match a layout placeholder.</summary>
    public bool HasIndex { get; set; }

    /// <summary>Gets or sets the index of the placeholder. An absent attribute is 0, the schema default.</summary>
    public uint Index { get; set; }
}

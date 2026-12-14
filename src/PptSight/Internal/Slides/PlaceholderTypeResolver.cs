namespace PptSight.Internal.Slides;

/// <summary>
/// Gives the type of a placeholder that has no <c>type</c> attribute, normally from the layout. The walker calls it before it applies
/// the filter policy, so a typeless date, slide-number or footer placeholder is dropped like a typed one.
/// </summary>
/// <param name="header">The header of the placeholder, with <see cref="ShapeHeader.HasType"/> false.</param>
/// <returns>The resolved type.</returns>
internal delegate PlaceholderType PlaceholderTypeResolver(in ShapeHeader header);

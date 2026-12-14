namespace PptSight.Internal.Slides;

/// <summary>
/// The text styles of one slide master that the list cascade uses: the first title placeholder and the first body placeholder, and the three
/// styles of <c>p:txStyles</c>. A tier that the master does not have is all <see cref="BulletKind.Inherit"/>. The tables are a pure function of the master part.
/// </summary>
internal sealed class MasterStyles
{
    /// <summary>Gets the styles of a master that PptSight could not read.</summary>
    public static MasterStyles Empty { get; } = new();

    /// <summary>Gets the <c>a:lstStyle</c> of the first title placeholder.</summary>
    public ListLevel[] TitlePlaceholder { get; } = new ListLevel[ListLevel.Count];

    /// <summary>Gets the <c>a:lstStyle</c> of the first body placeholder.</summary>
    public ListLevel[] BodyPlaceholder { get; } = new ListLevel[ListLevel.Count];

    /// <summary>Gets <c>p:titleStyle</c>.</summary>
    public ListLevel[] TitleStyle { get; } = new ListLevel[ListLevel.Count];

    /// <summary>Gets <c>p:bodyStyle</c>.</summary>
    public ListLevel[] BodyStyle { get; } = new ListLevel[ListLevel.Count];

    /// <summary>Gets <c>p:otherStyle</c>.</summary>
    public ListLevel[] OtherStyle { get; } = new ListLevel[ListLevel.Count];

    /// <summary>
    /// Resolves the style of a placeholder class over this master: for each level, the first tier that sets the bullet wins. The tiers are the layout
    /// placeholder, the master placeholder, the style of the class and the presentation default.
    /// </summary>
    /// <param name="layout">The <c>a:lstStyle</c> of the layout placeholder, or an empty span for a class that has none.</param>
    /// <param name="placeholderClass">The class.</param>
    /// <param name="defaults">The <c>p:defaultTextStyle</c> of the presentation.</param>
    /// <returns>The nine levels, or an empty array when no tier sets any bullet.</returns>
    public ListLevel[] Resolve(ReadOnlySpan<ListLevel> layout, PlaceholderClass placeholderClass, ReadOnlySpan<ListLevel> defaults)
    {
        ReadOnlySpan<ListLevel> placeholder = placeholderClass switch
        {
            PlaceholderClass.Title => TitlePlaceholder,
            PlaceholderClass.Body => BodyPlaceholder,
            _ => default,
        };
        ReadOnlySpan<ListLevel> style = placeholderClass switch
        {
            PlaceholderClass.Title => TitleStyle,
            PlaceholderClass.Body => BodyStyle,
            _ => OtherStyle,
        };
        var resolved = new ListLevel[ListLevel.Count];
        bool any = false;
        for (int i = 0; i < resolved.Length; i++)
        {
            resolved[i] = First(layout, i, First(placeholder, i, First(style, i, First(defaults, i, default))));
            any |= resolved[i].Kind != BulletKind.Inherit;
        }

        return any ? resolved : [];
    }

    private static ListLevel First(ReadOnlySpan<ListLevel> tier, int level, ListLevel inherited) =>
        level < tier.Length && tier[level].Kind != BulletKind.Inherit ? tier[level] : inherited;
}

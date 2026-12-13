namespace DocSight.Internal.Markdown;

/// <summary>What an <see cref="AnchorMark"/> writes.</summary>
internal enum AnchorKind : byte
{
    /// <summary>A bookmark anchor, <c>&lt;a id="name"&gt;&lt;/a&gt;</c> (MD-LNK-04).</summary>
    Bookmark,

    /// <summary>The start of placeholder text, <c>&lt;!-- placeholder --&gt;</c> (MD-SPC-02).</summary>
    PlaceholderStart,

    /// <summary>The end of placeholder text, <c>&lt;!-- /placeholder --&gt;</c> (MD-SPC-02).</summary>
    PlaceholderEnd,
}

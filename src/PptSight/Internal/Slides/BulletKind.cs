namespace PptSight.Internal.Slides;

/// <summary>What a level of a list style or a paragraph says about its bullet.</summary>
internal enum BulletKind : byte
{
    /// <summary>The level says nothing, so the next tier of the cascade decides. A paragraph that no tier decides has no bullet.</summary>
    Inherit,

    /// <summary><c>a:buNone</c>.</summary>
    None,

    /// <summary><c>a:buChar</c> or <c>a:buBlip</c>. Markdown shows a bullet whatever the character is.</summary>
    Bullet,

    /// <summary><c>a:buAutoNum</c>.</summary>
    Number,
}

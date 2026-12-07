namespace DocSight.Internal.Conversion;

/// <summary>Whether the content of a story is shown.</summary>
internal enum StoryState : byte
{
    /// <summary>The story writes its blocks.</summary>
    Shown,

    /// <summary>The anchor of the story is not shown, so the story is read and none of its text is written.</summary>
    Suppressed,
}

namespace PptSight.Internal.Slides;

/// <summary>The kind of event that <see cref="ShapeTreeWalker"/> produced.</summary>
internal enum WalkEvent : byte
{
    /// <summary>The shape tree ended, or the part has none.</summary>
    End,

    /// <summary>
    /// A shape that the policy kept starts. Read <see cref="ShapeTreeWalker.Header"/>. A group is followed by the events of its
    /// children. Any other shape is followed by <see cref="Content"/> events, unless the consumer calls
    /// <see cref="ShapeTreeWalker.SkipContent"/>.
    /// </summary>
    ShapeStart,

    /// <summary>The shape that the last <see cref="ShapeStart"/> opened ends.</summary>
    ShapeEnd,

    /// <summary>The policy dropped a shape and its children. See <see cref="ShapeTreeWalker.SkipReason"/> and <see cref="ShapeTreeWalker.Header"/>.</summary>
    Skipped,

    /// <summary>An element start, element end or text inside a kept shape. Read it from <see cref="ShapeTreeWalker.Reader"/>.</summary>
    Content,
}

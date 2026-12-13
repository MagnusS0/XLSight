namespace DocSight.Internal.Package;

/// <summary>The part names of the header, footer and comments parts that the relationships of the main part name.</summary>
/// <param name="Headers">The header parts, in the order of their relationships, each once.</param>
/// <param name="Footers">The footer parts, in the order of their relationships, each once.</param>
/// <param name="Comments">The comments part, or <see langword="null"/> when there is none.</param>
/// <param name="CommentsExtended">The part with the comment threads, or <see langword="null"/> when there is none.</param>
internal sealed record StoryPartPaths(IReadOnlyList<string> Headers, IReadOnlyList<string> Footers, string? Comments, string? CommentsExtended);

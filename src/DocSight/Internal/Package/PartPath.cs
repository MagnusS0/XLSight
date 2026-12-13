namespace DocSight.Internal.Package;

/// <summary>Resolves relationship targets to part names.</summary>
internal static class PartPath
{
    /// <summary>
    /// Resolves a relationship <paramref name="target"/> against the part that owns the
    /// relationship.
    /// </summary>
    /// <param name="ownerPartPath">The part name of the owner, such as <c>word/document.xml</c>. Use an empty string for the package root.</param>
    /// <param name="target">The target as written in the relationship.</param>
    /// <returns>
    /// The part name without a leading slash, or <see langword="null"/> when the target is empty or
    /// leaves the package root.
    /// </returns>
    /// <remarks>
    /// A target that starts with <c>/</c> is relative to the package root. Any other target is
    /// relative to the folder of the owner. The method converts <c>\</c> to <c>/</c>, decodes
    /// percent escapes, and removes <c>.</c> and <c>..</c> segments.
    /// </remarks>
    public static string? Resolve(string ownerPartPath, string target)
    {
        if (target.Length == 0)
        {
            return null;
        }

        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(target.Replace('\\', '/'));
        }
        catch (UriFormatException)
        {
            return null;
        }

        string combined = decoded.StartsWith('/')
            ? decoded
            : $"{FolderOf(ownerPartPath.Replace('\\', '/'))}/{decoded}";

        var segments = new List<string>();
        foreach (string segment in combined.Split('/'))
        {
            switch (segment)
            {
                case "" or ".":
                    break;
                case "..":
                    if (segments.Count == 0)
                    {
                        return null;
                    }

                    segments.RemoveAt(segments.Count - 1);
                    break;
                default:
                    segments.Add(segment);
                    break;
            }
        }

        return segments.Count == 0 ? null : string.Join('/', segments);
    }

    private static string FolderOf(string path)
    {
        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }
}

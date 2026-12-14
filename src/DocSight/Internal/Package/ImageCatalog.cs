using System.IO.Compression;
using System.Text;
using DocSight.Internal.Markdown;

namespace DocSight.Internal.Package;

/// <summary>
/// The images of a document, read from relationships only, and the lookup from Markdown destination text to image. See
/// <see cref="DocxDocument.GetImages"/> for the contract.
/// </summary>
/// <remarks>
/// <para>
/// The owner parts are the main part, the header parts, the footer parts, the footnotes part, the endnotes part and the comments part, in this
/// order, found as the converter finds them. Within an owner the relationships keep their order. An image relationship counts when
/// <see cref="DocxPackage.ResolveImagePart"/> accepts it, which is the rule the converter uses for a part destination (MD-LNK-05). The first
/// relationship to a part name wins.
/// </para>
/// <para>
/// The relationships parts of the main, notes and comments parts each have the auxiliary part-size limit, as in a conversion. The relationships
/// parts of the headers and footers share the budget of <see cref="DocxLimits.MaxStoryPartBytes"/>, as in a conversion, which charges the same
/// parts to the same budget and also charges the header and footer parts. When the budget ends, the remaining headers and footers are left out,
/// as a conversion leaves them out (MD-LIM-09). So every header or footer that a conversion reads is listed, and the work is bounded however
/// many headers the document has.
/// </para>
/// </remarks>
internal sealed class ImageCatalog
{
    private readonly Dictionary<string, DocxImage?> _lookup;

    private ImageCatalog(DocxImage[] images, Dictionary<string, DocxImage?> lookup)
    {
        Images = images;
        _lookup = lookup;
    }

    public IReadOnlyList<DocxImage> Images { get; }

    /// <summary>Reads the image relationships of every owner part.</summary>
    /// <param name="owner">The document that the images belong to.</param>
    /// <param name="package">The package of <paramref name="owner"/>.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="DocSightException">A relationships part exceeds a limit.</exception>
    public static ImageCatalog Build(DocxDocument owner, DocxPackage package)
    {
        var builder = new Builder(owner, package);
        RelationshipTable main = package.ReadMainRelationships();
        builder.Add(package.MainPartPath, main);

        StoryPartPaths stories = package.ReadStoryParts();
        long storyBudget = package.Limits.MaxStoryPartBytes;
        foreach (string path in stories.Headers.Concat(stories.Footers))
        {
            if (storyBudget <= 0)
            {
                break;
            }

            RelationshipTable relationships = package.ReadStoryRelationships(path, storyBudget, out long bytesRead, out bool budgetEnded);
            storyBudget -= bytesRead;
            if (budgetEnded)
            {
                // A conversion does not write a part whose relationships the budget cut, nor any part after it.
                break;
            }

            builder.Add(path, relationships);
        }

        foreach (RelationshipKind kind in (ReadOnlySpan<RelationshipKind>)[RelationshipKind.Footnotes, RelationshipKind.Endnotes])
        {
            if (package.NotesPartPath(main, kind) is { } path)
            {
                builder.Add(path, package.ReadRelationships(path));
            }
        }

        if (stories.Comments is { } comments)
        {
            builder.Add(comments, package.ReadRelationships(comments));
        }

        DocxImage[] list = [.. builder.Images];
        return new ImageCatalog(list, BuildLookup(list));
    }

    /// <summary>Finds the image whose part name, or whose destination text as the converter writes it, is <paramref name="path"/>.</summary>
    public bool TryGet(string path, out DocxImage? image) => _lookup.TryGetValue(path, out image) && image is not null;

    // Each image has the key of its part name and the keys of its destination as LinkDestination writes it, with and without the <...> that
    // wraps a name with white space or parentheses. The keys come from the writer of the converter, so no text is unescaped here. A key that
    // two images share maps to null, which refuses it: a path must never give the bytes of a part that the caller did not mean.
    private static Dictionary<string, DocxImage?> BuildLookup(DocxImage[] images)
    {
        var lookup = new Dictionary<string, DocxImage?>(StringComparer.Ordinal);
        using var unit = new UnitBuffer();
        foreach (DocxImage image in images)
        {
            unit.Clear();
            LinkDestination.WriteExternal(Encoding.UTF8.GetBytes(image.PartName), unit);
            string destination = Encoding.UTF8.GetString(unit.Written);
            Add(lookup, image.PartName, image);
            Add(lookup, destination, image);
            if (destination is ['<', .., '>'] && !image.PartName.StartsWith('<'))
            {
                Add(lookup, destination[1..^1], image);
            }
        }

        return lookup;
    }

    private static void Add(Dictionary<string, DocxImage?> lookup, string key, DocxImage image)
    {
        if (!lookup.TryAdd(key, image) && !ReferenceEquals(lookup[key], image))
        {
            lookup[key] = null;
        }
    }

    // Collects the images in order. The first relationship to a part name wins.
    private sealed class Builder(DocxDocument owner, DocxPackage package)
    {
        private readonly HashSet<string> _names = new(StringComparer.Ordinal);
        private Dictionary<ZipArchiveEntry, int>? _positions;

        public List<DocxImage> Images { get; } = [];

        public void Add(string ownerPartPath, RelationshipTable relationships)
        {
            for (int record = 0; record < relationships.Count; record++)
            {
                Relationship relationship = relationships.At(record);
                if (package.ResolveImagePart(ownerPartPath, in relationship) is not { } entry)
                {
                    continue;
                }

                string partName = DocxPackage.ImagePartName(entry);
                if (_names.Add(partName))
                {
                    _positions ??= IndexEntries(package.Entries);
                    Images.Add(new DocxImage(owner, entry, _positions[entry], partName));
                }
            }
        }

        private static Dictionary<ZipArchiveEntry, int> IndexEntries(IReadOnlyList<ZipArchiveEntry> entries)
        {
            var positions = new Dictionary<ZipArchiveEntry, int>(entries.Count, ReferenceEqualityComparer.Instance);
            for (int i = 0; i < entries.Count; i++)
            {
                positions[entries[i]] = i;
            }

            return positions;
        }
    }
}

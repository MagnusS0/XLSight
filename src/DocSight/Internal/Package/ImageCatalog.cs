using System.Collections.ObjectModel;
using System.IO.Compression;
using Sight.Common.Images;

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
/// <para>
/// Only the main relationships part fails the whole list, because a conversion fails on it too. A conversion reads the other owners only for
/// some options or some content, so an owner whose relationships part passes a limit is left out of the list instead: a conversion that
/// reads it fails or leaves its images out, so the Markdown never names an image that the list leaves out. A damaged relationships part gives
/// no relationships, as in a conversion.
/// </para>
/// <para>
/// A part name that two zip entries share, such as <c>word/media/x.png</c> and <c>word\media\x.png</c>, is ambiguous: another zip reader can
/// take the other entry. The lookup refuses every key of an image with such a name. The image stays in the list.
/// </para>
/// </remarks>
internal sealed class ImageCatalog
{
    private readonly ImageLookup<DocxImage> _lookup;

    private ImageCatalog(DocxImage[] images, ImageLookup<DocxImage> lookup)
    {
        // One read-only wrapper for every call, so that a caller cannot cast the list back to the array and change it.
        Images = Array.AsReadOnly(images);
        _lookup = lookup;
    }

    public ReadOnlyCollection<DocxImage> Images { get; }

    /// <summary>Reads the image relationships of every owner part.</summary>
    /// <param name="owner">The token of the document that the images belong to.</param>
    /// <param name="package">The package of <paramref name="owner"/>.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="DocSightException">The relationships part of the main part exceeds a limit.</exception>
    public static ImageCatalog Build(object owner, DocxPackage package)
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

            RelationshipTable relationships;
            long bytesRead;
            bool budgetEnded;
            try
            {
                relationships = package.ReadStoryRelationships(path, storyBudget, out bytesRead, out budgetEnded);
            }
            catch (DocSightException ex) when (ex.Kind == DocSightErrorKind.LimitExceeded)
            {
                // The part passed the auxiliary limit, after reading that much of the budget. A conversion with headers fails here.
                storyBudget -= package.Limits.MaxAuxiliaryPartBytes;
                continue;
            }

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
                AddOptional(builder, package, path);
            }
        }

        if (stories.Comments is { } comments)
        {
            AddOptional(builder, package, comments);
        }

        DocxImage[] list = [.. builder.Images];
        return new ImageCatalog(list, new ImageLookup<DocxImage>(list, image => image.PartName, ImagePartNames.Shared(package.Entries)));
    }

    // An owner that a conversion does not always read. Its relationships part passing a limit leaves its images out, not the list.
    private static void AddOptional(Builder builder, DocxPackage package, string ownerPartPath)
    {
        RelationshipTable relationships;
        try
        {
            relationships = package.ReadRelationships(ownerPartPath);
        }
        catch (DocSightException ex) when (ex.Kind is DocSightErrorKind.LimitExceeded or DocSightErrorKind.InvalidPackage)
        {
            return;
        }

        builder.Add(ownerPartPath, relationships);
    }

    /// <summary>Finds the image whose part name, or whose destination text as the converter writes it, is <paramref name="path"/>.</summary>
    public bool TryGet(string path, out DocxImage? image) => _lookup.TryGet(path, out image);

    // Collects the images in order. The first relationship to a part name wins.
    private sealed class Builder(object owner, DocxPackage package)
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

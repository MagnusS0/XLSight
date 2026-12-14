using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Text;
using Sight.Common.Images;
using Sight.Common.Office;

namespace PptSight.Internal.Package;

/// <summary>
/// The images of a presentation, read from relationships only, and the lookup from Markdown destination text to image. See
/// <see cref="PptxDocument.GetImages"/> for the contract.
/// </summary>
/// <remarks>
/// <para>
/// The owner parts are the slide parts in presentation order, each followed by its notes slide part, found as the converter finds them. A slide
/// that two entries of the slide list name is read once. Within an owner the relationships keep their order. An image relationship counts when
/// <see cref="PptxPackage.ResolveImagePart(string, ReadOnlySpan{byte}, int)"/> accepts it, which is the rule the converter uses for a part destination (PS-IMG-03). The first
/// relationship to a part name wins.
/// </para>
/// <para>
/// The relationships parts share the inflate budget of a conversion, so the work is bounded however many slides the presentation has. An owner
/// whose relationships part passes a limit or is damaged beyond reading is left out of the list, as a conversion that reads it fails or leaves its
/// images out, so the Markdown never names an image that the list leaves out. A damaged relationships part gives no relationships, as in a
/// conversion.
/// </para>
/// <para>
/// A part name that two zip entries share, such as <c>ppt/media/x.png</c> and <c>ppt\media\x.png</c>, is ambiguous: another zip reader can take
/// the other entry. The lookup refuses every key of an image with such a name. The image stays in the list.
/// </para>
/// </remarks>
internal sealed class ImageCatalog
{
    private readonly ImageLookup<PptxImage> _lookup;

    private ImageCatalog(PptxImage[] images, ImageLookup<PptxImage> lookup)
    {
        // One read-only wrapper for every call, so that a caller cannot cast the list back to the array and change it.
        Images = Array.AsReadOnly(images);
        _lookup = lookup;
    }

    public ReadOnlyCollection<PptxImage> Images { get; }

    /// <summary>Reads the image relationships of every slide and notes part.</summary>
    /// <param name="owner">The token of the presentation that the images belong to.</param>
    /// <param name="package">The package of <paramref name="owner"/>.</param>
    /// <returns>The catalog.</returns>
    public static ImageCatalog Build(object owner, PptxPackage package)
    {
        var builder = new Builder(owner, package);
        var budget = new InflateBudget(package.Limits.MaxInflateBytes);
        var owners = new HashSet<int>();
        foreach (SlideEntry slide in package.Presentation.Slides)
        {
            if (slide.EntryIndex < 0 || !owners.Add(slide.EntryIndex))
            {
                continue;
            }

            string slidePath = ImagePartNames.Of(package.Archive.Entries[slide.EntryIndex]);
            if (TryRead(package, slidePath, budget) is not { } relationships)
            {
                continue;
            }

            builder.Add(slidePath, relationships);
            if (NotesPart(package, slidePath, relationships) is { } notesIndex && owners.Add(notesIndex))
            {
                string notesPath = ImagePartNames.Of(package.Archive.Entries[notesIndex]);
                if (TryRead(package, notesPath, budget) is { } notes)
                {
                    builder.Add(notesPath, notes);
                }
            }
        }

        PptxImage[] list = [.. builder.Images];
        return new ImageCatalog(list, new ImageLookup<PptxImage>(list, image => image.PartName, ImagePartNames.Shared(package.Archive.Entries)));
    }

    /// <summary>Finds the image whose part name, or whose destination text as the converter writes it, is <paramref name="path"/>.</summary>
    public bool TryGet(string path, out PptxImage? image) => _lookup.TryGet(path, out image);

    // A relationships part that passes a limit or the budget leaves its owner out of the list.
    private static RelationshipTable? TryRead(PptxPackage package, string ownerPartPath, InflateBudget budget)
    {
        try
        {
            return package.ReadRelationships(ownerPartPath, budget);
        }
        catch (PptSightException ex) when (ex.Kind is PptSightErrorKind.LimitExceeded or PptSightErrorKind.InvalidPackage)
        {
            return null;
        }
    }

    // The notes slide part of a slide, as the conversion finds it (PS-NOT-01).
    private static int? NotesPart(PptxPackage package, string slidePath, RelationshipTable relationships)
    {
        if (!relationships.TryGetFirst(RelationshipKind.NotesSlide, internalOnly: true, out Relationship relationship)
            || PartPath.Resolve(slidePath, Encoding.UTF8.GetString(relationship.Target)) is not { } notesPath)
        {
            return null;
        }

        int index = package.IndexOfEntry(notesPath);
        return index < 0 ? null : index;
    }

    // Collects the images in order. The first relationship to a part name wins.
    private sealed class Builder(object owner, PptxPackage package)
    {
        private readonly HashSet<string> _names = new(StringComparer.Ordinal);

        public List<PptxImage> Images { get; } = [];

        public void Add(string ownerPartPath, RelationshipTable relationships)
        {
            for (int record = 0; record < relationships.Count; record++)
            {
                Relationship relationship = relationships.At(record);
                if (package.ResolveImagePart(ownerPartPath, in relationship) is not (>= 0 and var index))
                {
                    continue;
                }

                ZipArchiveEntry entry = package.Archive.Entries[index];
                string partName = ImagePartNames.Of(entry);
                if (_names.Add(partName))
                {
                    Images.Add(new PptxImage(owner, entry, index, partName));
                }
            }
        }
    }
}

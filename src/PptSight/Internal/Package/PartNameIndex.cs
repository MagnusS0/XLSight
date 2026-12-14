using System.Collections.ObjectModel;
using System.IO.Compression;

namespace PptSight.Internal.Package;

/// <summary>
/// The case-insensitive part names of a zip directory, built once on the first lookup that has no exact match, so a
/// miss costs one hash lookup instead of a scan of the directory, which would cost up to entries × relationships comparisons in a hostile package.
/// </summary>
/// <remarks>
/// The keys are the entry names with <c>\</c> written as <c>/</c>, compared with <see cref="StringComparer.OrdinalIgnoreCase"/>. The first
/// entry in directory order keeps a key, as the first match of a scan would. The index holds positions, not entries, so the archives that a
/// file-backed document opens over the same file share one index.
/// </remarks>
internal sealed class PartNameIndex
{
    private Dictionary<string, int>? _folded;

    /// <summary>Finds the position of a part in the zip directory by name, ignoring case. The first entry in directory order wins.</summary>
    /// <param name="archive">An archive of the package.</param>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns>The position, or -1.</returns>
    public int IndexOf(ZipArchive archive, string path)
    {
        Dictionary<string, int> folded = Volatile.Read(ref _folded) ?? Build(archive.Entries);
        return folded.TryGetValue(path.Replace('\\', '/'), out int index) ? index : -1;
    }

    /// <summary>Finds an entry as <c>OpcPackage.FindEntry</c> does: the name with <c>/</c>, then the name as given, then any name that differs only in case.</summary>
    /// <param name="archive">An archive of the package. Its directory is the one that the index describes.</param>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public ZipArchiveEntry? Find(ZipArchive archive, string path)
    {
        string normalized = path.Replace('\\', '/');
        if ((archive.GetEntry(normalized) ?? archive.GetEntry(path)) is { } exact)
        {
            return exact;
        }

        var entries = archive.Entries;
        Dictionary<string, int> folded = Volatile.Read(ref _folded) ?? Build(entries);
        return folded.TryGetValue(normalized, out int index) ? entries[index] : null;
    }

    private Dictionary<string, int> Build(ReadOnlyCollection<ZipArchiveEntry> entries)
    {
        var folded = new Dictionary<string, int>(entries.Count, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < entries.Count; i++)
        {
            folded.TryAdd(entries[i].FullName.Replace('\\', '/'), i);
        }

        // Two threads can build at once on a file-backed document. Both maps are equal, and the first one stays.
        return Interlocked.CompareExchange(ref _folded, folded, null) ?? folded;
    }
}

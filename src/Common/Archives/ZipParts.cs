using System.IO.Compression;

namespace Sight.Common.Archives;

/// <summary>A zip archive of a package with the part-name lookup of a Sight package. The archives of one file-backed document share the index.</summary>
/// <param name="archive">The archive. The caller owns it.</param>
/// <param name="names">The part-name index of the package's zip directory.</param>
/// <param name="archiveLength">The length in bytes of the file that the archive reads.</param>
internal sealed class ZipParts(ZipArchive archive, PartNameIndex names, long archiveLength)
{
    /// <summary>Gets the archive.</summary>
    public ZipArchive Archive => archive;

    /// <summary>Gets the part-name index, which every archive of the same zip directory can share.</summary>
    public PartNameIndex Names => names;

    /// <summary>Gets the entries of the zip directory, in directory order.</summary>
    public IReadOnlyList<ZipArchiveEntry> Entries => archive.Entries;

    /// <summary>Gets the length in bytes of the file that the archive reads.</summary>
    public long ArchiveLength => archiveLength;

    /// <summary>
    /// Gets a value indicating whether the sizes that the zip directory declares for an entry are possible: neither is negative, and the compressed
    /// size fits in the file. A zip64 extra field can state any size, also a negative one, and <see cref="ZipArchive"/> adds the compressed size to
    /// the start of the data without a check, so an entry that fails this test must not be opened.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="false"/> when the entry cannot be opened.</returns>
    public bool EntryFits(ZipArchiveEntry entry) => EntryFits(entry, archiveLength);

    /// <summary>Tests the declared sizes of an entry against the length of the file. See <see cref="EntryFits(ZipArchiveEntry)"/>.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="archiveLength">The length in bytes of the file that the archive reads.</param>
    /// <returns><see langword="false"/> when the entry cannot be opened.</returns>
    public static bool EntryFits(ZipArchiveEntry entry, long archiveLength) =>
        entry.CompressedLength >= 0 && entry.CompressedLength <= archiveLength && entry.Length >= 0;

    /// <summary>Finds the entry of a part. See <see cref="PartNameIndex.Find"/>.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public ZipArchiveEntry? GetEntry(string path) => names.Find(archive, path);
}

using System.IO.Compression;

namespace Sight.Common.Archives;

/// <summary>A zip archive of a package with the part-name lookup of a Sight package. The archives of one file-backed document share the index.</summary>
/// <param name="archive">The archive. The caller owns it.</param>
/// <param name="names">The part-name index of the package's zip directory.</param>
internal sealed class ZipParts(ZipArchive archive, PartNameIndex names)
{
    /// <summary>Gets the archive.</summary>
    public ZipArchive Archive => archive;

    /// <summary>Gets the part-name index, which every archive of the same zip directory can share.</summary>
    public PartNameIndex Names => names;

    /// <summary>Gets the entries of the zip directory, in directory order.</summary>
    public IReadOnlyList<ZipArchiveEntry> Entries => archive.Entries;

    /// <summary>Finds the entry of a part. See <see cref="PartNameIndex.Find"/>.</summary>
    /// <param name="path">The part name, without a leading slash.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public ZipArchiveEntry? GetEntry(string path) => names.Find(archive, path);
}

using System.IO.Compression;

namespace Sight.Common.Images;

internal static class ImagePartNames
{
    /// <summary>Gets the part name that a product writes for an image entry: the entry name as the zip directory spells it, with <c>\</c> written as <c>/</c>.</summary>
    public static string Of(ZipArchiveEntry entry) => entry.FullName.Replace('\\', '/');

    /// <summary>Finds the part names that more than one zip entry gives, such as <c>x/media/a.png</c> and <c>x\media\a.png</c>.</summary>
    public static HashSet<string> Shared(IReadOnlyList<ZipArchiveEntry> entries)
    {
        var seen = new HashSet<string>(entries.Count, StringComparer.Ordinal);
        var shared = new HashSet<string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in entries)
        {
            string name = Of(entry);
            if (!seen.Add(name))
            {
                shared.Add(name);
            }
        }

        return shared;
    }
}

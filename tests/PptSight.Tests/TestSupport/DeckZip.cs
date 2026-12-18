using System.IO.Compression;

namespace PptSight.Tests.TestSupport;

/// <summary>Reads a part of a deck that a test built.</summary>
internal static class DeckZip
{
    public static byte[] Read(byte[] deck, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(deck), ZipArchiveMode.Read);
        using Stream stream = archive.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}

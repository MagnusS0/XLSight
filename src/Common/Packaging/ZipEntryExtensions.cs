using System.IO.Compression;

namespace Sight.Common.Packaging;

/// <summary>Opens package entries with read buffers sized to the entry.</summary>
internal static class ZipEntryExtensions
{
    private const int MaxReadBufferSize = 65536;
    private const int MinReadBufferSize = 512;

    /// <summary>
    /// Opens a zip entry with a read buffer of up to 64 KB.
    /// <para>
    /// Without buffering, the underlying <see cref="System.IO.Compression.DeflateStream"/>
    /// receives many small reads from XML parsers, and each read pays decompressor overhead.
    /// A buffer of up to 64 KB spreads that cost over far fewer calls.
    /// </para>
    /// </summary>
    internal static Stream OpenBuffered(this ZipArchiveEntry entry) =>
        new BufferedStream(entry.Open(), ReadBufferSize(entry));

    /// <summary>
    /// Sizes a read buffer to the entry's declared uncompressed length, capped at 64 KB.
    /// Most package parts, such as relationships and styles, are a few KB, so a fixed 64 KB
    /// buffer is mostly unused heap. The declared length is only a sizing hint: if it
    /// understates the real size the stream still reads correctly, just in smaller chunks.
    /// </summary>
    internal static int ReadBufferSize(ZipArchiveEntry entry) =>
        (int)Math.Clamp(entry.Length, MinReadBufferSize, MaxReadBufferSize);
}

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds small .docx packages in memory from XML strings, for package and reader tests.</summary>
internal sealed class DocxBuilder
{
    public const string TransitionalWordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    public const string StrictWordNamespace = "http://purl.oclc.org/ooxml/wordprocessingml/main";
    public const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    public const string StrictOfficeDocumentType = "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument";

    private readonly List<(string Name, byte[] Content, CompressionLevel Level)> _entries = [];

    /// <summary>The XML of a minimal Word document in the Transitional namespace.</summary>
    public static string DocumentXml(string wordNamespace = TransitionalWordNamespace, string body = "<w:p><w:r><w:t>Hello</w:t></w:r></w:p>") =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="{wordNamespace}"><w:body>{body}</w:body></w:document>""";

    /// <summary>The XML of a package relationships part that points to <paramref name="target"/> as the main document.</summary>
    public static string PackageRelationshipsXml(string target = "word/document.xml", string type = OfficeDocumentType) =>
        $"""<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{type}" Target="{target}"/></Relationships>""";

    /// <summary>Starts a package with a main part at <c>word/document.xml</c> and the matching package relationships.</summary>
    public static DocxBuilder Standard(string? documentXml = null) =>
        new DocxBuilder()
            .Add("_rels/.rels", PackageRelationshipsXml())
            .Add("word/document.xml", documentXml ?? DocumentXml());

    public DocxBuilder Add(string name, string content, CompressionLevel level = CompressionLevel.Optimal) =>
        Add(name, Encoding.UTF8.GetBytes(content), level);

    public DocxBuilder Add(string name, byte[] content, CompressionLevel level = CompressionLevel.Optimal)
    {
        _entries.Add((name, content, level));
        return this;
    }

    public DocxBuilder Replace(string name, string content)
    {
        _entries.RemoveAll(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
        return Add(name, content);
    }

    public DocxBuilder Remove(string name)
    {
        _entries.RemoveAll(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
        return this;
    }

    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content, CompressionLevel level) in _entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name, level);
                using Stream entryStream = entry.Open();
                entryStream.Write(content);
            }
        }

        return stream.ToArray();
    }

    public MemoryStream ToStream() => new(ToBytes());

    /// <summary>
    /// Returns a Compound File Binary file with a directory chain, as an Office file has. The directory lists a root
    /// entry, <paramref name="fillerEntries"/> stream entries, and then the stream named <paramref name="streamName"/>.
    /// </summary>
    /// <param name="streamName">The name of the last directory stream, or <see langword="null"/> for none.</param>
    /// <param name="directorySector">The index of the first directory sector. Sectors before it are empty, so a high value puts the directory far into the file.</param>
    /// <param name="fillerEntries">The number of other stream entries before the named one. A high value moves the named entry into a later directory sector.</param>
    /// <param name="sectorShift">9 for 512-byte sectors (version 3), 12 for 4096-byte sectors (version 4).</param>
    /// <param name="dataText">UTF-16 text to write into the first empty sector after the header, or <see langword="null"/> for none.</param>
    public static byte[] CompoundFile(string? streamName, int directorySector = 1, int fillerEntries = 0, int sectorShift = 9, string? dataText = null)
    {
        int sectorSize = 1 << sectorShift;
        int entriesPerSector = sectorSize / 128;
        int entryCount = 1 + fillerEntries + (streamName is null ? 0 : 1);
        int directorySectors = (entryCount + entriesPerSector - 1) / entriesPerSector;
        int fatEntriesPerSector = sectorSize / 4;
        int fatSectors = (directorySector + directorySectors + fatEntriesPerSector - 1) / fatEntriesPerSector;
        Assert.True(directorySector >= fatSectors && fatSectors <= 109, "the directory must follow the FAT sectors");

        byte[] bytes = new byte[sectorSize * (1 + directorySector + directorySectors)];
        byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
        signature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x18), 0x003E);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x1A), (ushort)(sectorShift == 9 ? 3 : 4));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x1C), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x1E), (ushort)sectorShift);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x20), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x2C), (uint)fatSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x30), (uint)directorySector);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x38), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x3C), 0xFFFFFFFE);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x44), 0xFFFFFFFE);
        for (int i = 0; i < 109; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x4C + (4 * i)), i < fatSectors ? (uint)i : 0xFFFFFFFF);
        }

        // FAT: the FAT sectors, the empty sectors, then the directory chain.
        for (int sector = 0; sector < fatSectors * fatEntriesPerSector; sector++)
        {
            uint next = sector < fatSectors ? 0xFFFFFFFD
                : sector < directorySector ? 0xFFFFFFFF
                : sector < directorySector + directorySectors - 1 ? (uint)(sector + 1)
                : sector == directorySector + directorySectors - 1 ? 0xFFFFFFFE
                : 0xFFFFFFFF;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(sectorSize * (1 + (sector / fatEntriesPerSector)) + (4 * (sector % fatEntriesPerSector))), next);
        }

        int directoryStart = sectorSize * (1 + directorySector);
        WriteDirectoryEntry(bytes.AsSpan(directoryStart), "Root Entry", objectType: 5);
        for (int i = 0; i < fillerEntries; i++)
        {
            WriteDirectoryEntry(bytes.AsSpan(directoryStart + (128 * (1 + i))), "Filler" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), objectType: 2);
        }

        if (streamName is not null)
        {
            WriteDirectoryEntry(bytes.AsSpan(directoryStart + (128 * (1 + fillerEntries))), streamName, objectType: 2);
        }

        if (dataText is not null)
        {
            Encoding.Unicode.GetBytes(dataText).CopyTo(bytes, sectorSize * (1 + fatSectors));
        }

        return bytes;
    }

    private static void WriteDirectoryEntry(Span<byte> entry, string name, byte objectType)
    {
        int length = Encoding.Unicode.GetBytes(name, entry);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[64..], (ushort)(length + 2));
        entry[66] = objectType;
    }
}

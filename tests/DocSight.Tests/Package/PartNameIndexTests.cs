using System.IO.Compression;
using DocSight.Internal.Package;
using Sight.Common.Archives;
using Sight.Common.Packaging;
using Xunit;

namespace DocSight.Tests.Package;

// PartNameIndex must find the entry that OpcPackage.FindEntry finds: the name with '/', then the name as given, then the first entry in
// directory order whose name differs only in case or in the slash.
public sealed class PartNameIndexTests
{
    public static TheoryData<string[], string> Cases => new()
    {
        // The name with '/' wins over the name as given.
        { ["word\\media\\a.png", "word/media/a.png"], "word\\media\\a.png" },
        // The name as given, when only it exists.
        { ["word\\media\\c.png"], "word\\media\\c.png" },
        // The first entry that differs only in case.
        { ["word/media/B.png", "word/media/b.PNG", "word/media/b.png"], "WORD/MEDIA/B.PNG" },
        { ["word/Media/X.png", "word/media/x.png"], "word/MEDIA/x.png" },
        // A name with '\' that differs in case from the query with '/'.
        { ["Word\\Media\\N.png"], "word/media/n.png" },
        // An exact match wins over an earlier entry that differs only in case.
        { ["word/media/D.png", "word/media/d.png"], "word/media/d.png" },
        // No match.
        { ["word/media/e.png"], "word/media/f.png" },
        { ["word/media/e.png"], "word/media/e.png/" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Find_PicksTheEntryThatOpcPackageFindEntryPicks(string[] entries, string query)
    {
        byte[] zip = Zip(entries);
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using OpcPackage opc = OpcPackage.Open(new MemoryStream(zip), ownsStream: true);

        ZipArchiveEntry? found = new PartNameIndex().Find(archive, query);
        ZipArchiveEntry? expected = opc.GetEntry(query);

        // The two archives read the same bytes, so a position names the same entry in both.
        Assert.Equal(expected is null ? -1 : expected.Archive.Entries.IndexOf(expected), found is null ? -1 : archive.Entries.IndexOf(found));
    }

    [Fact]
    public void Find_KeepsTheFirstOfTwoEntriesThatDifferOnlyInCase()
    {
        using var archive = new ZipArchive(new MemoryStream(Zip(["a/X.png", "a/x.png", "A/X.PNG"])), ZipArchiveMode.Read);

        Assert.Same(archive.Entries[0], new PartNameIndex().Find(archive, "a/X.Png"));
    }

    private static byte[] Zip(string[] names)
    {
        var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string name in names)
            {
                using Stream entry = archive.CreateEntry(name).Open();
                entry.Write([1, 2, 3]);
            }
        }

        return output.ToArray();
    }
}

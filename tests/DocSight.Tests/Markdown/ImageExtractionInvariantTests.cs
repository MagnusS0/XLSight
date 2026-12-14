using System.IO.Compression;
using System.Text.RegularExpressions;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.ImageXml;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// Every part destination that the converter writes resolves through DocxDocument.TryGetImage to the entry that the destination names, unless
// two entries share that name, which TryGetImage refuses (MD-LNK-05).
public sealed partial class ImageExtractionInvariantTests
{
    private static readonly string s_fixtures = Path.Combine(AppContext.BaseDirectory, "Golden", "Fixtures");

    public static TheoryData<string> Fixtures()
    {
        var data = new TheoryData<string>();
        foreach (string path in Directory.EnumerateFiles(s_fixtures, "*.docx").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(path));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void MD_LNK_05_EveryPartDestinationOfAFixtureResolvesToItsImage(string fixture)
    {
        AssertEveryDestinationResolves(File.ReadAllBytes(Path.Combine(s_fixtures, fixture)));
    }

    [Fact]
    public void MD_LNK_05_EveryPartDestinationOfEveryOwnerPartResolvesToItsImage()
    {
        string[] mainNames = ["my image (1).png", "a<b.png", "x|y.png", "A.png", "a.png", "b&amp;c.png", "t\tab.png"];
        var package = new ImagePackage(
            string.Concat(mainNames.Select(static (_, i) => P(PicRun("main", $"r:embed=\"rIdM{i}\""))))
            + P(PicRun(null, "r:embed=\"rIdBackslash\""))
            + P(PicRun("dup", "r:embed=\"rIdDuplicate\""))
            + P(R("note"), NotesXml.FootnoteRef(1), NotesXml.EndnoteRef(1))
            + P(StoryXml.Commented(0, R("commented"))));
        for (int i = 0; i < mainNames.Length; i++)
        {
            package.Image(ImagePackage.MainPart, $"rIdM{i}", "media/" + mainNames[i].Replace("%", "%25", StringComparison.Ordinal)).Entry("word/media/" + mainNames[i]);
        }

        package.Image(ImagePackage.MainPart, "rIdBackslash", "media/bs.png").Entry("word\\media\\bs.png")
            .Image(ImagePackage.MainPart, "rIdDuplicate", "media/dup.png").Entry("word/media/dup.png").Entry("word\\media\\dup.png")
            .Owner("header", "header1.xml", StoryXml.Header(P(PicRun("header")))).Image("word/header1.xml", "rIdImg", "media/h.png").Entry("word/media/h.png")
            .Owner("footer", "footer1.xml", StoryXml.Footer(P(PicRun(null)))).Image("word/footer1.xml", "rIdImg", "media/f b.png").Entry("word/media/f b.png")
            .Owner("footnotes", "footnotes.xml", NotesXml.Footnotes(NotesXml.Separators() + NotesXml.Note("1", P(PicRun("fn")))))
            .Image("word/footnotes.xml", "rIdImg", "media/fn.png").Entry("word/media/fn.png")
            .Owner("endnotes", "endnotes.xml", NotesXml.Endnotes(NotesXml.Separators(endnote: true) + NotesXml.Note("1", P(PicRun("en")), endnote: true)))
            .Image("word/endnotes.xml", "rIdImg", "/word/media/en.png").Entry("word/media/en.png")
            .Owner("comments", "comments.xml", StoryXml.CommentsPart(StoryXml.Comment(0, "A", P(PicRun("comment")))))
            .Image("word/comments.xml", "rIdImg", "media/c.png").Entry("word/media/c.png");

        int count = AssertEveryDestinationResolves(package.ToBytes());

        Assert.Equal(mainNames.Length + 7, count);
    }

    // Converts with headers, footers and comments, and checks each destination that is not a URL. Returns the number of destinations.
    private static int AssertEveryDestinationResolves(byte[] docx)
    {
        string markdown = Convert(docx, StoryXml.Both);
        using DocxDocument document = DocxDocument.Open(new MemoryStream(docx));
        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        int count = 0;
        foreach (Match match in ImageDestination().Matches(markdown))
        {
            string destination = match.Groups["d"].Value;
            if (UrlScheme().IsMatch(destination))
            {
                continue;
            }

            count++;
            ZipArchiveEntry[] entries = Entries(zip, destination);
            if (entries.Length > 1)
            {
                Assert.False(document.TryGetImage(destination, out _), destination);
                continue;
            }

            Assert.True(document.TryGetImage(destination, out DocxImage? image), destination);
            using var copy = new MemoryStream();
            document.CopyImageTo(image, copy);
            Assert.Equal(Bytes(Assert.Single(entries)), copy.ToArray());
        }

        return count;
    }

    // The entries that a destination names, read back as a reader of the Markdown would: without the <...> wrapper, with "&amp;" as "&" and with
    // the %XX escapes decoded. The zip directory is searched directly, not through DocSight.
    private static ZipArchiveEntry[] Entries(ZipArchive zip, string destination)
    {
        string name = destination is ['<', .., '>'] ? destination[1..^1] : destination;
        name = Uri.UnescapeDataString(name.Replace("&amp;", "&", StringComparison.Ordinal));
        return [.. zip.Entries.Where(e => string.Equals(e.FullName.Replace('\\', '/'), name, StringComparison.Ordinal))];
    }

    private static byte[] Bytes(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    [GeneratedRegex(@"!\[(?:\\.|[^\\\]])*\]\((?<d><[^>\n]*>|[^\s)]*)\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex ImageDestination();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.None, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex UrlScheme();
}

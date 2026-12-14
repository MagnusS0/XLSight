using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryXml;

namespace DocSight.Tests.Package;

// A zip64 extra field can state any size, also a negative or a huge one. ZipArchive adds the compressed size to the start of the data
// without a check, so an entry whose size cannot fit in the file must be refused before it opens, as an InvalidPackage (MD-ERR-01, MD-ERR-02).
public sealed class Zip64SizeTests
{
    public static TheoryData<long> Sizes => new() { -1L, long.MaxValue, 1L << 40 };

    private static byte[] Forged(string part, long compressedSize, byte[]? docx = null) =>
        ZipForge.SetZip64Sizes(
            docx ?? Docx(PT("Body"), H("header1.xml", Header(PT("Head"))), F("footer1.xml", Footer(PT("Foot"))), C(CommentsPart(Comment(1, "Ann", PT("Note"))))),
            part,
            uncompressedSize: 100,
            compressedSize);

    private static DocSightErrorKind? Fails(byte[] bytes, DocxMarkdownOptions options)
    {
        try
        {
            using DocxDocument document = DocxDocument.Open(new MemoryStream(bytes), options.Limits);
            document.ConvertToString(options);
            return null;
        }
        catch (DocSightException ex)
        {
            return ex.Kind;
        }
    }

    private static string Converts(byte[] bytes, DocxMarkdownOptions options)
    {
        using DocxDocument document = DocxDocument.Open(new MemoryStream(bytes), options.Limits);
        return document.ConvertToString(options);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void MD_LIM_06_MainPartWhoseZip64SizesCannotFitInThePackageFailsTheOpenAsAnInvalidPackage(long size) =>
        Assert.Equal(DocSightErrorKind.InvalidPackage, Fails(Forged("word/document.xml", size), Both));

    [Theory]
    [MemberData(nameof(Sizes))]
    public void MD_LIM_06_HeaderWhoseZip64SizesCannotFitInThePackageIsLeftOut(long size)
    {
        string markdown = Converts(Forged("word/header1.xml", size), HeadersAndFooters);

        Assert.DoesNotContain("Head", markdown, StringComparison.Ordinal);
        Assert.Contains("Body", markdown, StringComparison.Ordinal);
        Assert.Contains("Foot", markdown, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void MD_LIM_06_CommentsPartWhoseZip64SizesCannotFitInThePackageIsLeftOut(long size)
    {
        string markdown = Converts(Forged("word/comments.xml", size), Comments);

        Assert.DoesNotContain("Note", markdown, StringComparison.Ordinal);
        Assert.Contains("Body", markdown, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    public void MD_LIM_06_ImageWhoseZip64CompressedSizeCannotFitInThePackageFailsItsCopyAsAnInvalidPackage(long size)
    {
        byte[] docx = new ImagePackage().Image(ImagePackage.MainPart, "rIdImg", "media/a.png").Entry("word/media/a.png").ToBytes();
        using DocxDocument document = DocxDocument.Open(new MemoryStream(ZipForge.SetZip64Sizes(docx, "word/media/a.png", uncompressedSize: 10, size)));
        IReadOnlyList<DocxImage> images = document.GetImages();

        DocxImage image = Assert.Single(images);
        Assert.Equal(DocSightErrorKind.InvalidPackage, Assert.Throws<DocSightException>(() => document.CopyImageTo(image, Stream.Null)).Kind);
    }
}

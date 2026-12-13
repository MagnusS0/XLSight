using System.IO.Compression;
using System.Text;
using DocSight.Internal.Package;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.ImageXml;
using static DocSight.Tests.TestSupport.Md;
using static DocSight.Tests.TestSupport.StoryXml;

namespace DocSight.Tests.Markdown;

/// <summary>Images in the header, footer and comments parts (MD-LNK-05), and document text that looks like a marker (MD-DOC-10, MD-NOTE-04, MD-NOTE-05).</summary>
public sealed class StoryImageAndMarkerTextTests
{
    // Adds the relationships of a part, with one image relationship rIdImg, and an empty image part for each target.
    private static byte[] WithPartImages(byte[] docx, params (string Part, string Target, string ImagePart)[] images)
    {
        using var stream = new MemoryStream();
        stream.Write(docx);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach ((string part, string target, string imagePart) in images)
            {
                using (var rels = new StreamWriter(archive.CreateEntry($"word/_rels/{part}.rels").Open(), new UTF8Encoding(false)))
                {
                    rels.Write(Rels(("rIdImg", target, false)));
                }

                using Stream entry = archive.CreateEntry(imagePart).Open();
                entry.Write("PNG"u8);
            }
        }

        return stream.ToArray();
    }

    [Fact]
    public void MD_LNK_05_ImageInAHeaderFooterAndCommentResolvesThroughItsOwnPartRelationships()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Body"))),
            H("header1.xml", Header(P(PicRun("in header")))),
            F("footer1.xml", Footer(P(PicRun("in footer")))),
            C(CommentsPart(Comment(1, "Ann", P(PicRun("in comment"))))));
        docx = WithPartImages(
            docx,
            ("header1.xml", "media/head.png", "word/media/head.png"),
            ("footer1.xml", "../other/foot.png", "other/foot.png"),
            ("comments.xml", "/word/media/note.png", "word/media/note.png"));

        Assert.Equal(
            "<!-- header -->\n\n![in header](word/media/head.png)\n\n<!-- /header -->\n\nBody<!-- comment 1 -->\n\n"
                + "<!-- footer -->\n\n![in footer](other/foot.png)\n\n<!-- /footer -->\n\n"
                + "<!-- comments -->\n\n- Comment 1 (Ann): ![in comment](word/media/note.png)\n\n<!-- /comments -->\n",
            StoryXml.Convert(docx, Both));
    }

    [Fact]
    public void MD_LNK_05_ImageInAStoryPartWithoutItsOwnRelationshipWritesItsAltText()
    {
        byte[] docx = StoryXml.Docx(PT("Body"), H("header1.xml", Header(P(PicRun("in header")))));
        docx = WithImageParts(docx, "word/media/image1.png");

        Assert.Equal("<!-- header -->\n\nin header\n\n<!-- /header -->\n\nBody\n", StoryXml.Convert(docx, HeadersAndFooters));
    }

    [Fact]
    public void MD_DOC_10_MarkerLookingTextInTheBodyAHeaderAndACommentIsEscaped()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("<!-- header --> <!-- /header --> <!-- comment 1 --> <!-- comments --> <!-- /comments -->"))),
            H("header1.xml", Header(P(R("<!-- header -->")), P(R("<!-- /header -->")))),
            F("footer1.xml", Footer(P(R("<!-- footer -->")), P(R("<!-- /footer -->")))),
            C(CommentsPart(Comment(1, "Ann", P(R("<!-- comment 1 --> <!-- comments --> <!-- /comments -->"))))));

        Assert.Equal(
            "<!-- header -->\n\n\\<!-- header -->\n\n\\<!-- /header -->\n\n<!-- /header -->\n\n"
                + "\\<!-- header --> \\<!-- /header --> \\<!-- comment 1 --> \\<!-- comments --> \\<!-- /comments --><!-- comment 1 -->\n\n"
                + "<!-- footer -->\n\n\\<!-- footer -->\n\n\\<!-- /footer -->\n\n<!-- /footer -->\n\n"
                + "<!-- comments -->\n\n- Comment 1 (Ann): \\<!-- comment 1 --> \\<!-- comments --> \\<!-- /comments -->\n\n<!-- /comments -->\n",
            StoryXml.Convert(docx, Both));
    }

    [Fact]
    public void MD_NOTE_04_TextAroundAMarkerEscapesAsIfTheOptionWereOff()
    {
        byte[] docx = StoryXml.Docx(
            P(R("x [a"), Ref(1), R("] y"), Ref(2), R(" *b"), Ref(3), R("* _c_ "), Ref(4), R("<d>")),
            C(CommentsPart(Comment(1, "A", PT("1")), Comment(2, "A", PT("2")), Comment(3, "A", PT("3")), Comment(4, "A", PT("4")))));

        string off = Md.Convert(docx);
        string on = StoryXml.Convert(docx, Comments);
        string withoutMarkers = on[..on.IndexOf("\n\n<!-- comments -->", StringComparison.Ordinal)];
        for (int n = 1; n <= 4; n++)
        {
            withoutMarkers = withoutMarkers.Replace($"<!-- comment {n} -->", "", StringComparison.Ordinal);
        }

        Assert.Equal(off.TrimEnd('\n'), withoutMarkers);
        Assert.StartsWith("x [a<!-- comment 1 -->] y<!-- comment 2 -->", on, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_NOTE_05_CommentsExtendedOverALimitGivesAFlatListAndDoesNotFailTheConversion()
    {
        byte[] docx = StoryXml.Docx(
            P(Commented(1, R("Text"))),
            C(CommentsPart(Comment(1, "Ann", CommentParagraph("00000001", "Question")), Comment(2, "Bo", CommentParagraph("00000002", "Answer")))),
            X(Threads(Enumerable.Range(1, 200).Select(i => ($"{i:X8}", i == 2 ? "00000001" : (string?)null)).ToArray())));
        var limits = new DocxLimits { MaxAuxiliaryPartBytes = 4000 };

        Assert.Equal(
            "Text<!-- comment 1 -->\n\n<!-- comments -->\n\n- Comment 1 (Ann): Question\n\n- Comment 2 (Bo): Answer\n\n<!-- /comments -->\n",
            StoryXml.Convert(docx, Comments, limits));
    }
}

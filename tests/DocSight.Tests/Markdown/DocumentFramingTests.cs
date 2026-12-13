using System.Buffers;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class DocumentFramingTests
{
    [Fact]
    public void MD_DOC_01_BlocksAreJoinedByExactlyOneBlankLine()
    {
        string markdown = Convert(PT("one") + PT("two") + PT("three"));

        Assert.Equal("one\n\ntwo\n\nthree\n", markdown);
    }

    [Fact]
    public void MD_DOC_01_EmptyParagraphsBetweenBlocksAddNoBlankLines()
    {
        string markdown = Convert(PT("one") + "<w:p/>" + P(R("   ")) + "<w:p></w:p>" + PT("two"));

        Assert.Equal("one\n\ntwo\n", markdown);
        Assert.DoesNotContain("\n\n\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void MD_DOC_02_NonEmptyOutputEndsWithExactlyOneNewline()
    {
        string markdown = Convert(PT("only"));

        Assert.Equal("only\n", markdown);
    }

    [Fact]
    public void MD_DOC_02_EmptyDocumentProducesAnEmptyString()
    {
        Assert.Equal(string.Empty, Convert(string.Empty));
        Assert.Equal(string.Empty, Convert("<w:p/>"));
    }

    [Fact]
    public void MD_DOC_03_OutputUsesLineFeedsAndUtf8WithoutByteOrderMark()
    {
        var writer = new ArrayBufferWriter<byte>();
        using var stream = new MemoryStream(Docx(PT("café ☃") + P(R("a"), "<w:r><w:br/></w:r>", R("b"))));

        DocxMarkdown.Convert(stream, writer);

        ReadOnlySpan<byte> bytes = writer.WrittenSpan;
        Assert.False(bytes.StartsWith("﻿"u8) || bytes.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        Assert.DoesNotContain((byte)'\r', bytes.ToArray());
        Assert.Equal("café ☃\n\na\\\nb\n", System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void MD_DOC_04_ParagraphWithOnlyWhiteSpaceProducesNoOutput()
    {
        Assert.Equal(string.Empty, Convert(P(R(" \t ")) + P(R(" "))));
    }

    [Fact]
    public void MD_DOC_04_HeadingWithoutContentProducesNoOutput()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Heading1", name: "heading 1"));

        string markdown = Convert(PWith("<w:pStyle w:val=\"Heading1\"/>") + PWith("<w:pStyle w:val=\"Heading1\"/>", R("  ")), styles);

        Assert.Equal(string.Empty, markdown);
    }

    [Fact]
    public void MD_DOC_07_StrictAndTransitionalNamespacesGiveTheSameOutput()
    {
        string body = PT("Hello") + P(R("bold", "<w:b/>"));
        byte[] transitional = DocxBuilder.Standard(DocxBuilder.DocumentXml(DocxBuilder.TransitionalWordNamespace, body)).ToBytes();
        byte[] strict = DocxBuilder.Standard(DocxBuilder.DocumentXml(DocxBuilder.StrictWordNamespace, body)).ToBytes();

        Assert.Equal("Hello\n\n**bold**\n", Convert(transitional));
        Assert.Equal(Convert(transitional), Convert(strict));
    }

    [Fact]
    public void MD_DOC_05_HeadersFootersAndCommentsAreNotRendered()
    {
        byte[] docx = DocxBuilder.Standard(DocxBuilder.DocumentXml(body: PT("Body")))
            .Add("word/header1.xml", DocxBuilder.DocumentXml(body: PT("Header text")))
            .Add("word/comments.xml", DocxBuilder.DocumentXml(body: PT("Comment text")))
            .ToBytes();

        Assert.Equal("Body\n", Convert(docx));
    }

    [Fact]
    public void MD_DOC_08_PackageWithTwoEntriesOfTheSamePartNameIsReadFromTheFirst()
    {
        byte[] docx = DocxBuilder.Standard(DocxBuilder.DocumentXml(body: PT("first")))
            .Add("word/document.xml", DocxBuilder.DocumentXml(body: PT("second")))
            .ToBytes();

        Assert.Equal("first\n", Convert(docx));
    }
}

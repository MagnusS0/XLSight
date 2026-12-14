using PptSight.Internal.Package;

namespace PptSight.Tests.TestSupport;

/// <summary>Opens a deck from bytes and converts it.</summary>
internal static class Convert
{
    public static string ToMarkdown(byte[] deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null)
    {
        using PptxDocument document = PptxDocument.Open(new MemoryStream(deck), limits);
        return document.ConvertToString(options);
    }

    public static string ToMarkdown(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        ToMarkdown(deck.ToBytes(), options, limits);

    public static PptxMarkdownResult ToResult(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null)
    {
        using PptxDocument document = PptxDocument.Open(deck.ToStream(), limits);
        using var output = new MemoryStream();
        return document.ConvertToMarkdown(output, options);
    }

    public static PptSightException Fails(byte[] deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        Xunit.Assert.Throws<PptSightException>(() => ToMarkdown(deck, options, limits));
}

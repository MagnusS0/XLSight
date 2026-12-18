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

    /// <summary>Converts and keeps only the slide headings and their flags comments, so a test of the headings does not depend on the slide bodies.</summary>
    public static string ToHeadings(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        ToHeadings(deck.ToBytes(), options, limits);

    public static string ToHeadings(byte[] deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null)
    {
        string[] blocks = ToMarkdown(deck, options, limits).Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<string> kept = blocks.Select(static block => block.TrimEnd('\n')).Where(static block => block.StartsWith("# Slide", StringComparison.Ordinal) || block.StartsWith("<!-- slide", StringComparison.Ordinal));
        string joined = string.Join("\n\n", kept);
        return joined.Length == 0 ? string.Empty : joined + "\n";
    }

    public static PptxMarkdownResult ToResult(DeckBuilder deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null)
    {
        using PptxDocument document = PptxDocument.Open(deck.ToStream(), limits);
        using var output = new MemoryStream();
        return document.ConvertToMarkdown(output, options);
    }

    public static PptSightException Fails(byte[] deck, PptxMarkdownOptions? options = null, PptxLimits? limits = null) =>
        Xunit.Assert.Throws<PptSightException>(() => ToMarkdown(deck, options, limits));
}

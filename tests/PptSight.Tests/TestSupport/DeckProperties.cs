using System.Text.RegularExpressions;
using PptSight.Internal.Package;
using Xunit;

namespace PptSight.Tests.TestSupport;

/// <summary>
/// Properties that hold for every deck that converts in full: a slide range gives the bytes of its slides in the full output (PS-SLD-05),
/// the read size and the size of the layout cache do not change the output (PS-ERR-02, PS-LIM-01), and parallel conversions of one handle agree.
/// </summary>
internal static partial class DeckProperties
{
    private static readonly int[] s_readSizes = [1, 16, 64, 257];

    [GeneratedRegex(@"^# Slide (\d+)", RegexOptions.Multiline)]
    private static partial Regex Heading();

    /// <summary>Converts a deck with the default limits.</summary>
    public static string Convert(byte[] deck, PptxLimits? limits = null) => TestSupport.Convert.ToMarkdown(deck, limits: limits);

    /// <summary>Splits a full output at its slide headings. The key is the deck number of the slide.</summary>
    public static Dictionary<int, string> SplitIntoSlides(string full)
    {
        MatchCollection headings = Heading().Matches(full);
        var slides = new Dictionary<int, string>();
        for (int i = 0; i < headings.Count; i++)
        {
            int end = i + 1 < headings.Count ? headings[i + 1].Index : full.Length;
            slides[int.Parse(headings[i].Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)] = full[headings[i].Index..end].TrimEnd('\n') + "\n";
        }

        return slides;
    }

    // The heading line of a slide, and its flags comment when the next block is one.
    private static string HeadingUnit(string slide)
    {
        int line = slide.IndexOf('\n', StringComparison.Ordinal) + 1;
        const string Flags = "\n<!-- slide ";
        if (string.CompareOrdinal(slide, line, Flags, 0, Flags.Length) != 0)
        {
            return slide[..line];
        }

        int end = slide.IndexOf('\n', line + 1) + 1;
        return slide[..end];
    }

    /// <summary>Asserts that the outline gives every slide of the full output, with the heading unit that the slide starts with.</summary>
    public static void AssertOutlineMatchesTheHeadings(byte[] deck, string full)
    {
        using PptxDocument document = PptxDocument.Open(new MemoryStream(deck));
        IReadOnlyList<PptxSlideOutline> outline = document.ReadOutline();
        Dictionary<int, string> slides = SplitIntoSlides(full);
        Assert.Equal(slides.Count, outline.Count);
        using var unit = new Sight.Common.Markdown.UnitBuffer();
        foreach (PptxSlideOutline slide in outline)
        {
            PptSight.Internal.Slides.SlideHeadingWriter.Build(
                unit,
                separate: false,
                slide.Number,
                System.Text.Encoding.UTF8.GetBytes(slide.Title ?? string.Empty),
                slide.IsHidden,
                System.Text.Encoding.UTF8.GetBytes(slide.Section ?? string.Empty));
            string heading = System.Text.Encoding.UTF8.GetString(unit.Written);
            Assert.Equal(heading, HeadingUnit(slides[slide.Number]));
        }
    }

    /// <summary>Asserts that the range <c>k..k</c> writes exactly the bytes of slide k in the full output, for every slide.</summary>
    public static void AssertSlicesAreSlicesOfTheFullOutput(byte[] deck)
    {
        using PptxDocument document = PptxDocument.Open(new MemoryStream(deck));
        using var output = new MemoryStream();
        PptxMarkdownResult result = document.ConvertToMarkdown(output);
        Assert.False(result.IsTruncated);
        Dictionary<int, string> slides = SplitIntoSlides(System.Text.Encoding.UTF8.GetString(output.ToArray()));
        Assert.Equal(result.SlideCount, slides.Count);
        for (int number = 1; number <= result.SlideCount; number++)
        {
            string slice = document.ConvertToString(new PptxMarkdownOptions { Slides = new SlideRange(number, number) });

            Assert.Equal(slides[number], slice);
        }
    }

    /// <summary>Asserts that the output is the same for every read size of the lexer.</summary>
    public static void AssertReadSizeDoesNotChangeTheOutput(byte[] deck, bool includeOneByteReads = true)
    {
        string expected = Convert(deck);
        foreach (int readSize in s_readSizes.Where(size => includeOneByteReads || size > 1))
        {
            Assert.Equal(expected, Convert(deck, new PptxLimits { LexerReadSize = readSize }));
        }
    }

    /// <summary>Asserts that a layout cache of one entry gives the output of the default cache.</summary>
    public static void AssertLayoutCacheSizeDoesNotChangeTheOutput(byte[] deck) =>
        Assert.Equal(Convert(deck), Convert(deck, new PptxLimits { MaxLayoutCacheEntries = 1 }));

    /// <summary>Asserts that parallel conversions of one file-backed handle give the output of a single conversion.</summary>
    public static void AssertParallelConversionsAgree(string path, int parallel = 8)
    {
        using PptxDocument document = PptxDocument.Open(path);
        string expected = document.ConvertToString();
        string[] results = new string[parallel];

        Parallel.For(0, parallel, i => results[i] = document.ConvertToString());

        Assert.All(results, result => Assert.Equal(expected, result));
    }
}

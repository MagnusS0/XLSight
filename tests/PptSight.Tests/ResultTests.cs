using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PptSight.Internal.Package;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The totals of a conversion (PS-RES-01) with notes, damaged slides and truncation.
public sealed partial class ResultTests
{
    [GeneratedRegex(@"^> \*\*\[PptSight: output truncated at (\d+) bytes in slide (\d+) of (\d+); continue from slide (\d+)\]\*\*$", RegexOptions.Multiline)]
    private static partial Regex TruncationNotice();

    [GeneratedRegex(@"^> \*\*\[PptSight: slide (\d+) could not be read completely\]\*\*$", RegexOptions.Multiline)]
    private static partial Regex DamageNotice();

    [GeneratedRegex(@"^# Slide (\d+)", RegexOptions.Multiline)]
    private static partial Regex Heading();

    // Four slides: notes on 1 and 2, slide 2 hidden, slide 3 damaged, slide 4 with a long notes page.
    private static DeckBuilder Deck() =>
        new DeckBuilder()
            .Slide(Pml.Title("One") + Pml.TextBox("first")).Notes(Pml.NotesBody("note one"))
            .Slide(Pml.Title("Two"), hidden: true).Notes(Pml.NotesBody("note two"))
            .Slide(Pml.Title("Three")).Part("ppt/slides/slide3.xml", Pml.Slide(Pml.Title("Three") + Pml.TextBox("Tail"))[..130])
            .Slide(Pml.Title("Four") + Pml.TextBox(new string('x', 40))).Notes(Pml.NotesBody(new string('y', 40), new string('z', 40)));

    private static (string Markdown, PptxMarkdownResult Result) Run(DeckBuilder deck, PptxMarkdownOptions? options = null)
    {
        using PptxDocument document = PptxDocument.Open(deck.ToStream());
        using var output = new MemoryStream();
        PptxMarkdownResult result = document.ConvertToMarkdown(output, options);
        return (Encoding.UTF8.GetString(output.ToArray()), result);
    }

    [Fact]
    public void PS_RES_01_ResultCountsSlidesDamageBytesAndBlocks()
    {
        (string markdown, PptxMarkdownResult result) = Run(Deck());

        Assert.Equal(4, result.SlideCount);
        Assert.Equal(4, result.SlidesWritten);
        Assert.Equal(4, result.LastCompleteSlide);
        Assert.Equal(1, result.DamagedSlideCount);
        Assert.False(result.IsTruncated);
        Assert.Equal(Encoding.UTF8.GetByteCount(markdown), result.BytesWritten);
        Assert.Equal(DamageNotice().Count(markdown), result.DamagedSlideCount);
        Assert.True(result.BlockCount > 0);
    }

    [Fact]
    public void PS_RES_01_SkippedHiddenSlideIsNotWrittenAndKeepsItsNumber()
    {
        (string markdown, PptxMarkdownResult result) = Run(Deck(), new PptxMarkdownOptions { IncludeHiddenSlides = false });

        Assert.Equal(4, result.SlideCount);
        Assert.Equal(3, result.SlidesWritten);
        Assert.Equal(4, result.LastCompleteSlide);
        Assert.DoesNotContain("note two", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_RES_01_NotesOffGiveTheSameCountsAndFewerBytes()
    {
        PptxMarkdownResult with = Run(Deck()).Result;
        PptxMarkdownResult without = Run(Deck(), new PptxMarkdownOptions { IncludeNotes = false }).Result;

        Assert.Equal(with.SlidesWritten, without.SlidesWritten);
        Assert.True(without.BytesWritten < with.BytesWritten);
        Assert.True(without.BlockCount < with.BlockCount);
    }

    [Fact]
    public void PS_RES_01_SliceOfRangeCarriesNoDamageCountOfOtherSlides()
    {
        (_, PptxMarkdownResult result) = Run(Deck(), new PptxMarkdownOptions { Slides = new SlideRange(1, 2) });

        Assert.Equal(0, result.DamagedSlideCount);
        Assert.Equal(2, result.SlidesWritten);
        Assert.Equal(2, result.LastCompleteSlide);
        Assert.Equal(4, result.SlideCount);
    }

    [Fact]
    public void PS_TRN_01_NoticeAndResultAgreeAtEveryLimitWithNotesAndDamage()
    {
        (string full, _) = Run(Deck());
        int fullBytes = Encoding.UTF8.GetByteCount(full);
        int truncated = 0;

        for (int limit = 0; limit <= fullBytes + 1; limit++)
        {
            (string markdown, PptxMarkdownResult result) = Run(Deck(), new PptxMarkdownOptions { MaxOutputBytes = limit });

            Assert.True(Encoding.UTF8.GetByteCount(markdown) <= limit);
            Assert.Equal(Encoding.UTF8.GetByteCount(markdown), result.BytesWritten);
            Assert.Equal(Heading().Count(markdown), result.SlidesWritten);
            if (!result.IsTruncated)
            {
                Assert.Equal(full, markdown);
                continue;
            }

            truncated++;
            if (markdown.Length == 0)
            {
                continue;
            }

            Match notice = TruncationNotice().Match(markdown);
            Assert.True(notice.Success, markdown);
            int slide = int.Parse(notice.Groups[2].Value, CultureInfo.InvariantCulture);
            Assert.Equal(limit.ToString(CultureInfo.InvariantCulture), notice.Groups[1].Value);
            Assert.Equal("4", notice.Groups[3].Value);
            Assert.Equal(slide.ToString(CultureInfo.InvariantCulture), notice.Groups[4].Value);
            Assert.True(notice.Groups[0].Value.Length > 0);

            // The slides before the named slide are complete. The named slide is written again from its heading.
            Assert.Equal(slide - 1, result.LastCompleteSlide);
            int damagedBefore = DamageNotice().Matches(markdown).Count(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) < slide);
            Assert.Equal(damagedBefore, result.DamagedSlideCount);
        }

        Assert.True(truncated > 100);
    }

    [Fact]
    public void PS_TRN_01_CutInsideTheNotesNamesTheSlideOfTheNotes()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Title("One")).Notes(Pml.NotesBody("first note"))
            .Slide(Pml.Title("Two")).Notes(Pml.NotesBody(new string('a', 100), new string('b', 100)));
        (string full, _) = Run(deck);
        bool found = false;

        for (int limit = 0; limit < full.Length; limit++)
        {
            (string markdown, PptxMarkdownResult result) = Run(deck, new PptxMarkdownOptions { MaxOutputBytes = limit });
            if (!markdown.Contains("## Notes\n\naaaa", StringComparison.Ordinal) || !result.IsTruncated)
            {
                continue;
            }

            found = true;
            Assert.Contains("in slide 2 of 2; continue from slide 2]**", markdown, StringComparison.Ordinal);
            Assert.Equal(1, result.LastCompleteSlide);
            Assert.Equal(2, result.SlidesWritten);
            Assert.DoesNotContain(new string('b', 100), markdown, StringComparison.Ordinal);
        }

        Assert.True(found);
    }

    [Fact]
    public void PS_TRN_01_CutNeverLeavesAHeadingAsTheLastUnitBeforeTheNotice()
    {
        // Every slide has body text and notes, so a heading that ends the output is a heading without its content.
        var deck = new DeckBuilder()
            .Slide(Pml.Title("One") + Pml.TextBox("first")).Notes(Pml.NotesBody("note one"))
            .Slide(Pml.Title("Two") + Pml.TextBox("second")).Notes(Pml.NotesBody(new string('n', 60)))
            .Slide(Pml.Title("Three") + Pml.TextBox("third")).Notes(Pml.NotesBody("note three"));
        (string full, _) = Run(deck);
        int truncated = 0;

        for (int limit = 0; limit < full.Length; limit++)
        {
            (string markdown, PptxMarkdownResult result) = Run(deck, new PptxMarkdownOptions { MaxOutputBytes = limit });
            if (!result.IsTruncated || markdown.Length == 0)
            {
                continue;
            }

            truncated++;
            Match notice = TruncationNotice().Match(markdown);
            string[] lines = markdown[..notice.Index].TrimEnd('\n').Split('\n');
            Assert.NotEqual("## Notes", lines[^1]);
            Assert.False(lines[^1].StartsWith("# Slide ", StringComparison.Ordinal) || lines[^1].StartsWith("<!--", StringComparison.Ordinal), $"limit {limit} ends with a heading: {lines[^1]}");
        }

        Assert.True(truncated > 20);
    }

    [Fact]
    public void PS_TRN_01_HeadingOnlySlideWithCutNotesIsNotWritten()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Title("One") + Pml.TextBox("first"))
            .Slide(Pml.Title("Two")).Notes(Pml.NotesBody(new string('n', 400)));
        (string full, _) = Run(deck);
        int truncated = 0;

        for (int limit = 0; limit < full.Length; limit++)
        {
            (string markdown, PptxMarkdownResult result) = Run(deck, new PptxMarkdownOptions { MaxOutputBytes = limit });
            if (!result.IsTruncated || markdown.Length == 0)
            {
                continue;
            }

            truncated++;
            Assert.DoesNotContain("# Slide 2", markdown, StringComparison.Ordinal);
            Assert.DoesNotContain("## Notes", markdown, StringComparison.Ordinal);
        }

        Assert.True(truncated > 20);
    }

    [Fact]
    public void PS_SLD_05_RangeOfOneSlideIsTheSliceOfTheFullOutputWithNotesAndDamage()
    {
        DeckBuilder deck = Deck();
        string full = Run(deck).Markdown;
        string[] slides = full.Split("\n\n# Slide ", StringSplitOptions.None);
        Assert.Equal(4, slides.Length);

        for (int number = 1; number <= 4; number++)
        {
            string expected = (number == 1 ? slides[0] : "# Slide " + slides[number - 1]).TrimEnd('\n') + "\n";

            Assert.Equal(expected, Run(deck, new PptxMarkdownOptions { Slides = new SlideRange(number, number) }).Markdown);
        }
    }
}

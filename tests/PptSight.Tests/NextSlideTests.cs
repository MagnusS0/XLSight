using System.Buffers;
using System.Text;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// NextSlide (PS-RES-01): the slide to continue from after a truncation (PS-TRN-01).
public sealed class NextSlideTests
{
    private static DeckBuilder Deck(int slides, string? hiddenSlideText = null)
    {
        var deck = new DeckBuilder();
        for (int number = 1; number <= slides; number++)
        {
            deck.Slide(Pml.Title($"Title {number}") + Pml.TextBox(hiddenSlideText ?? $"body of slide {number}"), hidden: hiddenSlideText is not null && number == 2);
        }

        return deck;
    }

    private static (string Markdown, PptxMarkdownResult Result) Run(DeckBuilder deck, PptxMarkdownOptions? options = null)
    {
        using PptxDocument document = PptxDocument.Open(deck.ToStream());
        using var output = new MemoryStream();
        PptxMarkdownResult result = document.ConvertToMarkdown(output, options);
        return (Encoding.UTF8.GetString(output.ToArray()), result);
    }

    [Fact]
    public void PS_RES_01_NextSlideIsZeroWithoutTruncation()
    {
        (_, PptxMarkdownResult whole) = Run(Deck(5));
        (_, PptxMarkdownResult roomy) = Run(Deck(5), new PptxMarkdownOptions { MaxOutputBytes = 1_000_000 });

        Assert.False(whole.IsTruncated);
        Assert.Equal(0, whole.NextSlide);
        Assert.Equal(0, roomy.NextSlide);
    }

    [Fact]
    public void PS_RES_01_NextSlideIsTheSlideOfTheTruncationNoticeAtEveryLimit()
    {
        DeckBuilder deck = Deck(6);
        int fullBytes = Encoding.UTF8.GetByteCount(Run(deck).Markdown);
        int truncated = 0;

        for (int limit = 0; limit <= fullBytes; limit++)
        {
            (string markdown, PptxMarkdownResult result) = Run(deck, new PptxMarkdownOptions { MaxOutputBytes = limit });
            if (!result.IsTruncated)
            {
                Assert.Equal(0, result.NextSlide);
                continue;
            }

            truncated++;
            Assert.InRange(result.NextSlide, 1, 6);
            Assert.Equal(result.LastCompleteSlide + 1, result.NextSlide);
            if (markdown.Length > 0)
            {
                Assert.Contains($"; continue from slide {result.NextSlide}]**", markdown, StringComparison.Ordinal);
            }
        }

        Assert.True(truncated > 50);
    }

    [Fact]
    public void PS_RES_01_NextSlideNamesTheFirstSlideOfARangeWhenItsOwnSlideIsCut()
    {
        DeckBuilder deck = Deck(13);
        int rangeBytes = Encoding.UTF8.GetByteCount(Run(deck, new PptxMarkdownOptions { Slides = SlideRange.From(12) }).Markdown);
        int found = 0;

        for (int limit = 0; limit < rangeBytes; limit++)
        {
            (string markdown, PptxMarkdownResult result) = Run(deck, new PptxMarkdownOptions { Slides = SlideRange.From(12), MaxOutputBytes = limit });
            if (result.LastCompleteSlide != 0)
            {
                continue;
            }

            found++;
            Assert.True(result.IsTruncated);
            Assert.Equal(12, result.NextSlide);
            if (markdown.Length > 0)
            {
                Assert.Contains("continue from slide 12]**", markdown, StringComparison.Ordinal);
            }
        }

        Assert.True(found > 10);
    }

    [Fact]
    public void PS_RES_01_NextSlideIsInsideARangeThatTruncatesAndZeroWhenTheRangeFits()
    {
        DeckBuilder deck = Deck(8);
        string range = Run(deck, new PptxMarkdownOptions { Slides = new SlideRange(3, 5) }).Markdown;
        int rangeBytes = Encoding.UTF8.GetByteCount(range);

        (_, PptxMarkdownResult fits) = Run(deck, new PptxMarkdownOptions { Slides = new SlideRange(3, 5), MaxOutputBytes = rangeBytes });
        Assert.False(fits.IsTruncated);
        Assert.Equal(0, fits.NextSlide);

        (string cut, PptxMarkdownResult truncated) = Run(deck, new PptxMarkdownOptions { Slides = new SlideRange(3, 5), MaxOutputBytes = rangeBytes - 10 });
        Assert.True(truncated.IsTruncated);
        Assert.InRange(truncated.NextSlide, 3, 5);
        Assert.Contains($"continue from slide {truncated.NextSlide}]**", cut, StringComparison.Ordinal);
    }

    [Fact]
    public void PS_RES_01_NextSlideNamesAWrittenSlideAndNeverASkippedHiddenSlide()
    {
        DeckBuilder deck = Deck(4, hiddenSlideText: "text");
        var options = new PptxMarkdownOptions { IncludeHiddenSlides = false };
        int fullBytes = Encoding.UTF8.GetByteCount(Run(deck, options).Markdown);

        for (int limit = 0; limit < fullBytes; limit++)
        {
            (_, PptxMarkdownResult result) = Run(deck, new PptxMarkdownOptions { IncludeHiddenSlides = false, MaxOutputBytes = limit });

            Assert.True(result.IsTruncated);
            Assert.NotEqual(2, result.NextSlide);
        }
    }

    [Fact]
    public void PS_RES_01_SlideLargerThanTheLimitIsNamedAgainAsNextSlide()
    {
        var deck = new DeckBuilder()
            .Slide(Pml.Title("Small") + Pml.TextBox("fits"))
            .Slide(Pml.Title("Big") + Pml.TextBox(new string('x', 2000)));
        var first = new PptxMarkdownOptions { Slides = SlideRange.From(2), MaxOutputBytes = 500 };

        (_, PptxMarkdownResult result) = Run(deck, first);
        (_, PptxMarkdownResult again) = Run(deck, new PptxMarkdownOptions { Slides = SlideRange.From(result.NextSlide), MaxOutputBytes = 500 });

        Assert.True(result.IsTruncated);
        Assert.Equal(2, result.NextSlide);
        Assert.Equal(first.Slides!.Value.Start, result.NextSlide);
        Assert.Equal(2, again.NextSlide);
    }

    [Fact]
    public async Task PS_RES_01_NextSlideIsSetByTheAsyncAndBufferWriterOverloads()
    {
        DeckBuilder deck = Deck(6);
        var options = new PptxMarkdownOptions { Slides = SlideRange.From(2), MaxOutputBytes = 150 };
        using PptxDocument document = PptxDocument.Open(deck.ToStream());

        using var stream = new MemoryStream();
        PptxMarkdownResult viaStream = await document.ConvertToMarkdownAsync(stream, options, TestContext.Current.CancellationToken);
        var writer = new ArrayBufferWriter<byte>();
        PptxMarkdownResult viaWriter = document.ConvertToMarkdown(writer, options);

        Assert.True(viaStream.IsTruncated);
        Assert.InRange(viaStream.NextSlide, 2, 6);
        Assert.Equal(viaStream.NextSlide, viaWriter.NextSlide);
    }
}

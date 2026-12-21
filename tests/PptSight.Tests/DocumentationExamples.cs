#pragma warning disable CA2016 // The examples show the calls as the pages do.
using System.Buffers;
using Xunit;

namespace PptSight.Tests;

// The code blocks of the package README and of docs/pptsight-converting.md, compiled. DocumentationExampleTests checks that every
// line of a block in those pages is a line of this file, so an example in the docs cannot drift from the API.
public sealed class DocumentationExamples
{
    private static async Task ReadmeQuickStart(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        string markdown = deck.ConvertToString();

        // Or write to a stream, and stop at 1 MB
        using FileStream output = File.Create("deck.md");
        PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions { MaxOutputBytes = 1_000_000 });
        Console.WriteLine($"{result.SlidesWritten} slides, truncated: {result.IsTruncated}");

        // After a truncation, continue from NextSlide
        if (result.IsTruncated)
        {
            string rest = deck.ConvertToString(new PptxMarkdownOptions { Slides = SlideRange.From(result.NextSlide) });
        }

        // List the slides without converting them
        foreach (PptxSlideOutline slide in deck.ReadOutline())
        {
            Console.WriteLine($"{slide.Number}: {slide.Title ?? "(no title)"}");
        }

        // Copy an image that the Markdown links to
        if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? image))
        {
            using FileStream file = File.Create("image1.png");
            deck.CopyImageTo(image, file);
        }
        await Task.CompletedTask;
    }

    private static async Task OpenAndConvert(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        // From a file path (preferred; see Concurrency and lifetime)
        using PptxDocument deck = PptxDocument.Open("deck.pptx");

        // To a string
        string markdown = deck.ConvertToString();

        // To a stream (fixed buffers; memory does not grow with the deck)
        using FileStream output = File.Create("deck.md");
        PptxMarkdownResult result = deck.ConvertToMarkdown(output);
        Console.WriteLine($"{result.SlidesWritten} slides, {result.BytesWritten} bytes");

        // To an IBufferWriter<byte>
        var writer = new ArrayBufferWriter<byte>();
        deck.ConvertToMarkdown(writer);
        await Task.CompletedTask;
    }

    private static async Task ReadTheOutline(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        foreach (PptxSlideOutline slide in deck.ReadOutline())
        {
            string hidden = slide.IsHidden ? " (hidden)" : "";
            string section = slide.Section is { } name ? $" [{name}]" : "";
            Console.WriteLine($"{slide.Number}. {slide.Title ?? "(no title)"}{hidden}{section}");
        }
        await Task.CompletedTask;
    }

    private static async Task OpenAndConvertAsync(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        await using PptxDocument asyncDeck = await PptxDocument.OpenAsync("deck.pptx", cancellationToken);
        await using FileStream asyncOutput = File.Create("deck.md");
        await asyncDeck.ConvertToMarkdownAsync(asyncOutput, cancellationToken: cancellationToken);
    }

    private static async Task SelectSlides(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");

        // Slides 3 to 5 (1-based, inclusive)
        string part = deck.ConvertToString(new PptxMarkdownOptions { Slides = new SlideRange(3, 5) });

        // Slide 12 and every slide after it
        string tail = deck.ConvertToString(new PptxMarkdownOptions { Slides = SlideRange.From(12) });
        await Task.CompletedTask;
    }

    private static async Task TruncateAndContinue(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        int start = 1;
        while (start > 0)
        {
            using var output = new MemoryStream();
            var options = new PptxMarkdownOptions { Slides = SlideRange.From(start), MaxOutputBytes = 100_000 };
            PptxMarkdownResult result = deck.ConvertToMarkdown(output, options);
            Console.WriteLine($"Slides {start} to {result.LastCompleteSlide} are complete.");

            // A slide that is larger than the limit is named again. Stop, or raise the limit.
            if (result.NextSlide == start)
            {
                throw new InvalidOperationException($"Slide {start} does not fit in {options.MaxOutputBytes} bytes.");
            }

            start = result.NextSlide;
        }
        await Task.CompletedTask;
    }

    private static async Task ExtractImages(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        string markdown = deck.ConvertToString(new PptxMarkdownOptions { ImageBaseUrl = "https://files.example.com/deck-42/" });

        foreach (PptxImage image in deck.GetImages())
        {
            using FileStream file = File.Create(Path.Combine(outputFolder, $"{Guid.NewGuid():N}.bin"));
            deck.CopyImageTo(image, file, maxBytes: 8 * 1024 * 1024);
        }

        // One picture by the path the Markdown wrote, without the base URL
        if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? found))
        {
            await deck.CopyImageToAsync(found, stream, cancellationToken: cancellationToken);
        }
    }

    private static async Task HandleErrors(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            using PptxDocument deck = PptxDocument.Open("upload.pptx");
            string markdown = deck.ConvertToString();
        }
        catch (IOException)
        {
            // A missing or unreadable file (FileNotFoundException is an IOException)
        }
        catch (PptSightException ex) when (ex.Kind == PptSightErrorKind.Encrypted)
        {
            // Password protected
        }
        catch (PptSightException ex)
        {
            Console.WriteLine($"{ex.Kind}: {ex.Message}");
        }
        await Task.CompletedTask;
    }

    [Fact]
    public void ExamplesCompile() => Assert.NotNull(typeof(DocumentationExamples));
}

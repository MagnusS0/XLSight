#pragma warning disable CA2016 // The examples show the calls as the pages do.
using Xunit;

namespace PptSight.Tests;

// The code blocks of the package README and of docs/pptsight-converting.md, compiled. DocumentationExampleTests checks that every
// line of a block in those pages is a line of this file, so an example in the docs cannot drift from the API.
public sealed class DocumentationExamples
{
    private static async Task ReadmeExample1(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");

        // The whole output as a string, held in memory.
        string markdown = deck.ConvertToString();

        // To a stream: memory use does not grow with the presentation.
        // The output is UTF-8 without a byte order mark.
        using FileStream output = File.Create("deck.md");
        PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions
        {
            Slides = SlideRange.From(12),
            MaxOutputBytes = 1_000_000,
        });

        Console.WriteLine($"{result.SlidesWritten} of {result.SlideCount} slides, {result.BytesWritten} bytes");
        if (result.IsTruncated)
        {
            Console.WriteLine($"The output reached MaxOutputBytes. Continue from slide {result.NextSlide}.");
        }
        await Task.CompletedTask;
    }

    private static async Task ReadmeExample2(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        await using PptxDocument deck = await PptxDocument.OpenAsync("deck.pptx");
        if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? image))
        {
            await using FileStream file = File.Create("image1.png");
            await deck.CopyImageToAsync(image, file);
        }
        await Task.CompletedTask;
    }

    private static async Task ConvertingExample3(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        string markdown = deck.ConvertToString();
        await Task.CompletedTask;
    }

    private static async Task ConvertingExample4(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        using FileStream output = File.Create("deck.md");

        PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions { Slides = SlideRange.From(12) });
        Console.WriteLine($"{result.SlidesWritten} slides, {result.BytesWritten} bytes");
        await Task.CompletedTask;
    }

    private static async Task ConvertingExample5(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        await using PptxDocument deck = await PptxDocument.OpenAsync("deck.pptx", cancellationToken);
        await using FileStream output = File.Create("deck.md");

        PptxMarkdownResult result = await deck.ConvertToMarkdownAsync(output, cancellationToken: cancellationToken);
        Console.WriteLine($"{result.SlidesWritten} slides, {result.BytesWritten} bytes");
        await Task.CompletedTask;
    }

    private static async Task ConvertingExample6(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        string slideFive = deck.ConvertToString(new PptxMarkdownOptions { Slides = new SlideRange(5, 5) });
        await Task.CompletedTask;
    }

    private static async Task ConvertingExample6b(string outputFolder, Stream stream, CancellationToken cancellationToken)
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

    private static async Task ConvertingExample7(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        using PptxDocument deck = PptxDocument.Open("deck.pptx");
        string markdown = deck.ConvertToString(new PptxMarkdownOptions { ImageBaseUrl = "https://files.example.com/deck-42/" });

        foreach (PptxImage image in deck.GetImages())
        {
            using FileStream file = File.Create(Path.Combine(outputFolder, $"{Guid.NewGuid():N}.bin"));
            deck.CopyImageTo(image, file, maxBytes: 8 * 1024 * 1024);
        }

        // A tool that returns one picture: path is the destination from the Markdown, without the base URL.
        if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? found))
        {
            await deck.CopyImageToAsync(found, stream, cancellationToken: cancellationToken);
        }
        await Task.CompletedTask;
    }

    private static async Task ConvertingExample8(string outputFolder, Stream stream, CancellationToken cancellationToken)
    {
        static string ReadDeck(string path)
        {
            var options = new PptxMarkdownOptions { MaxOutputBytes = 256 * 1024 };
            using var output = new MemoryStream();
            try
            {
                using PptxDocument deck = PptxDocument.Open(path);
                PptxMarkdownResult result = deck.ConvertToMarkdown(output, options);
                string markdown = System.Text.Encoding.UTF8.GetString(output.ToArray());
                return result.IsTruncated
                    ? markdown + $"\n(The deck has {result.SlideCount} slides. The excerpt ends before slide {result.NextSlide}.)"
                    : markdown;
            }
            catch (IOException)
            {
                return "The file does not exist or cannot be read.";
            }
            catch (PptSightException ex)
            {
                return ex.Kind switch
                {
                    PptSightErrorKind.Encrypted => "The presentation is protected with a password.",
                    PptSightErrorKind.LimitExceeded => "The presentation is too large or too complex to read.",
                    PptSightErrorKind.InvalidPackage => "The file is not a readable PowerPoint presentation.",
                    PptSightErrorKind.InternalError => ReportBug(ex),
                    _ => "PptSight failed to read the presentation.",
                };
            }
        }

        // An InternalError is a defect in PptSight, not a problem with the presentation.
        static string ReportBug(PptSightException ex)
        {
            Console.Error.WriteLine(ex.InnerException);
            return "PptSight failed to read the presentation.";
        }
        _ = ReadDeck(outputFolder);
        await Task.CompletedTask;
    }

    [Fact]
    public void ExamplesCompile() => Assert.NotNull(typeof(DocumentationExamples));
}

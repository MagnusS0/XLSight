using PptSight;

// Touches every public type, so the trimmer and the AOT compiler analyze them.
var options = new PptxMarkdownOptions
{
    MaxOutputBytes = 1024,
    ImageBaseUrl = "https://example.com/deck/",
    Slides = new SlideRange(2, 4),
};

var result = new PptxMarkdownResult
{
    SlideCount = 4,
    SlidesWritten = 3,
    LastCompleteSlide = 4,
    DamagedSlideCount = 0,
    BytesWritten = 0,
    BlockCount = 0,
    IsTruncated = false,
};

var error = new PptSightException(PptSightErrorKind.InvalidPackage, "smoke");

Console.WriteLine($"{options.Slides} {result.SlideCount} {error.Kind}");
return error.Kind == PptSightErrorKind.InvalidPackage && options.Slides == new SlideRange(2, 4) ? 0 : 1;

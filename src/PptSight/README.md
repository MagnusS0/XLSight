# PptSight

PptSight converts PowerPoint presentations (`.pptx`) to GitHub-flavored Markdown in one streaming
pass, for AI agents and other tools that read text. It has no dependencies and targets Native AOT and
trimming.

**Status: in development.** No release is published. The converter writes the heading of each slide
with its number, its title and its flags (hidden, section), then its shapes in z-order (not a visual reading order):
paragraphs, bulleted and numbered lists (with the bullets that layouts and masters give), line breaks, fields, links, slide jumps,
bold, italic, strike, superscript and subscript; tables as pipe tables, with the header row and merged cells; pictures and media files as
`![alt](ppt/media/image1.png)` and `[alt](ppt/media/media1.mp4)` (the part name, with `ImageBaseUrl` before it when you set it); the
alt text of other shapes, charts (a title in bold and a table of the cached values, with category levels, number formats and a table for scatter and bubble series; extended charts with inline data too), SmartArt diagrams (a nested list of the text of the nodes), equations (as LaTeX between `$`), and for each embedded object one line and its preview picture. It honours `Slides`, `IncludeHiddenSlides` and `MaxOutputBytes` (the truncation notice names the slide where the
output ends), and reports typed errors. It also writes the click links of shapes as link lines, the speaker notes of each slide under `## Notes` (`IncludeNotes`, on by default) and, on request, its comments under `## Comments` (`IncludeComments`). A slide part,
a notes page or a comments part that is damaged does not stop the conversion: the slide has its heading, the text that could be read, and a notice, and `DamagedSlideCount` counts it. Do not depend on it.

## API

The API follows the handle of [DocSight](https://github.com/MagnusS0/XLSight/blob/master/src/DocSight/README.md):
open a presentation once, then convert it with per-call options.

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");
PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions
{
    Slides = SlideRange.From(12),
    MaxOutputBytes = 1_000_000,
});
```

`GetImages`, `TryGetImage` and `CopyImageToAsync` give the images that the Markdown links to. `TryGetImage` finds an image by its destination, and
`CopyImageToAsync` copies its bytes with a size cap and checks them against the zip directory:

```csharp
if (deck.TryGetImage("ppt/media/image1.png", out PptxImage? image))
{
    await using FileStream file = File.Create("image1.png");
    await deck.CopyImageToAsync(image, file);
}
```

The image bytes are file content. See
[Extract images](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md#extract-images) for the rules and the host checklist.

Each slide becomes a `# Slide N: Title` section, and its notes a `## Notes` section inside it. The
[output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md) and the
[API page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md) describe the
output, the limits and the errors. Both are drafts. The
[performance page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-performance.md) has the measured speed and memory.

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE). Third-party license notices ship in
the package as `THIRD-PARTY-NOTICES.txt`.

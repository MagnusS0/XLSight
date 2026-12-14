# PptSight

PptSight converts PowerPoint presentations (`.pptx`) to GitHub-flavored Markdown in one streaming
pass, for AI agents and other tools that read text. It has no dependencies and targets Native AOT and
trimming.

**Status: in development.** No release is published. The converter writes the heading of each slide
with its number, its title and its flags (hidden, section). It reads the slide list, the sections, the
hidden flag and the title of each slide, honours `Slides`, `IncludeHiddenSlides` and `MaxOutputBytes`, and reports typed
errors. The slide bodies (text, lists, tables, pictures, notes) are not written yet. Do not depend on it.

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

Each slide becomes a `# Slide N: Title` section. The
[output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md) and the
[API page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md) describe the
output, the limits and the errors. Both are drafts.

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE).

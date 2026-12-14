# PptSight

PptSight will convert PowerPoint presentations (`.pptx`) to GitHub-flavored Markdown in one streaming
pass, for AI agents and other tools that read text. It has no dependencies and targets Native AOT and
trimming.

**Status: in development.** This package has no converter yet. The public types for options, results
and errors exist, but no release is published and there is no `PptxDocument` to open a file. Do not
depend on it.

## Planned API

The API follows the handle of [DocSight](https://github.com/MagnusS0/XLSight/blob/master/src/DocSight/README.md):
open a presentation once, then convert it with per-call options.

```csharp
using PptSight;

using PptxDocument deck = PptxDocument.Open("deck.pptx");   // not implemented yet
PptxMarkdownResult result = deck.ConvertToMarkdown(output, new PptxMarkdownOptions
{
    Slides = SlideRange.From(12),
    MaxOutputBytes = 1_000_000,
});
```

Each slide becomes a `# Slide N: Title` section. The planned
[output contract](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-markdown.md) and
[API page](https://github.com/MagnusS0/XLSight/blob/master/docs/pptsight-converting.md) describe the
design. Both are drafts.

## License

[MIT](https://github.com/MagnusS0/XLSight/blob/master/LICENSE).

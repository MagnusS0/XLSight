# PptSight Markdown output contract

> **Status: draft.** PptSight has no converter yet. Every rule on this page is *planned*: it describes
> the intended output and can change before the first release.

This page will define the Markdown that PptSight writes for a `.pptx` file. Each rule has a permanent id
(`PS-<area>-<nn>`). Tests and links refer to the id, so PptSight never renumbers, renames or drops a rule.
PptSight ids never reuse an `MD-*` id of [DocSight](docsight-markdown.md), even when a rule matches.

For the API, see [Converting PowerPoint presentations](pptsight-converting.md).

## Id areas

| Area | Content |
|------|---------|
| `PS-EXC` | Content that PptSight leaves out, changes, or writes only on request |

More areas, such as the slide structure, text, lists, tables, pictures and limits, are added with the
rules that use them.

## Exclusions and policies

Nothing is dropped silently: every row names a default. Status of all rows: planned.

| Id | Content | Default |
|----|---------|---------|
| <a id="ps-exc-01"></a>PS-EXC-01 | Speaker notes | written by default; `IncludeNotes = false` drops them |
| <a id="ps-exc-02"></a>PS-EXC-02 | Hidden slides | written and flagged; `IncludeHiddenSlides = false` skips them without renumbering |
| <a id="ps-exc-03"></a>PS-EXC-03 | Date and slide-number placeholders | dropped; the slide heading has the number |
| <a id="ps-exc-04"></a>PS-EXC-04 | Footer placeholder text | dropped |
| <a id="ps-exc-05"></a>PS-EXC-05 | Static text and logos of layouts and masters | dropped |
| <a id="ps-exc-06"></a>PS-EXC-06 | Placeholder prompt text | dropped |
| <a id="ps-exc-07"></a>PS-EXC-07 | Empty placeholders and shapes | dropped |
| <a id="ps-exc-08"></a>PS-EXC-08 | Hidden shapes | dropped |
| <a id="ps-exc-09"></a>PS-EXC-09 | Comments | excluded by default; `IncludeComments = true` writes them |
| <a id="ps-exc-10"></a>PS-EXC-10 | Animations, transitions and timing | not written; they have no text |
| <a id="ps-exc-11"></a>PS-EXC-11 | Decorative pictures | skipped |
| <a id="ps-exc-12"></a>PS-EXC-12 | Ink, and connectors without text | dropped |
| <a id="ps-exc-13"></a>PS-EXC-13 | Document properties such as title and author | not written |
| <a id="ps-exc-14"></a>PS-EXC-14 | Alt text on shapes that are not pictures | written as a paragraph before the shape |
| <a id="ps-exc-15"></a>PS-EXC-15 | Pictures without alt text | written as `![](part)` |
| <a id="ps-exc-16"></a>PS-EXC-16 | The title attribute of a shape | appended to the alt text when it differs |
| <a id="ps-exc-17"></a>PS-EXC-17 | Shapes outside the slide area | written, with no marker |
| <a id="ps-exc-18"></a>PS-EXC-18 | Shape-level hyperlinks | a click link is written as a link line; a mouse-over link is ignored |
| <a id="ps-exc-19"></a>PS-EXC-19 | Superscript and subscript | `<sup>` and `<sub>` |
| <a id="ps-exc-20"></a>PS-EXC-20 | Chart axis titles, data labels, extra series and user shapes | axis titles written; data labels not written; series past the cap reported in a line; user shape text written |
| <a id="ps-exc-21"></a>PS-EXC-21 | Empty sections | not written |
| <a id="ps-exc-22"></a>PS-EXC-22 | Static text of the notes master | dropped; only the notes placeholders are written |
| <a id="ps-exc-23"></a>PS-EXC-23 | OLE payloads such as embedded workbooks and documents | not read; a line names the object |

# PptSight Markdown output contract

This page defines the Markdown that PptSight writes for a `.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` or `.ppsm`
file. The variant never changes the output. Each rule has a permanent id (`PS-<area>-<nn>`). Tests and links refer to
the id, so PptSight never renumbers, renames or drops a rule. PptSight ids never reuse an `MD-*` id of
[DocSight](docsight-markdown.md), even when a rule matches.

This page is a reference for the exact output. You do not need it to use PptSight: the
[README](../src/PptSight/README.md#what-it-writes) shows one converted slide, and
[Converting PowerPoint presentations](pptsight-converting.md) describes the API. Ids are permanent, and sections are ordered by topic, not by id.

## Terms

- A *slide number* is the 1-based position of a slide in the slide list of the presentation (`p:sldIdLst`). It is not the
  number that PowerPoint shows ([PS-SLD-04](#ps-sld-04)).
- A *unit* is the smallest piece of output that PptSight writes as a whole and never truncates inside: the heading of
  one slide with its flags comment, one paragraph (a very long paragraph is written in pieces, and each piece is a unit), one picture
  line, one table (a table that is larger than the table buffer is written in pieces, and each row is a unit), the `## Notes` heading, the `## Comments` heading, one comment, or a damage notice.
- A *title placeholder* is a placeholder (`p:ph`) of the type `title` or `ctrTitle`.

## Id areas

| Area | Content |
|------|---------|
| `PS-DOC` | The document as a whole |
| `PS-SLD` | One slide: heading, flags, numbering, selection |
| `PS-ORD` | The order of the shapes of a slide |
| `PS-TXT` | The text of shapes: paragraphs, runs, breaks, fields, links, scripts, private-use code points |
| `PS-LST` | Lists: bullets, numbers, levels |
| `PS-TBL` | Tables: rows, header, merged cells, cell text |
| `PS-IMG` | Pictures, picture fills, media files, alt text, decorative shapes |
| `PS-NOT` | Speaker notes |
| `PS-TRN` | Truncation by `MaxOutputBytes` |
| `PS-RES` | The result of a conversion |
| `PS-LIM` | Size, depth and count limits |
| `PS-ERR` | Errors that stop a conversion, and damage that does not |
| `PS-CHT` | Charts: title, tables, scatter and bubble series, category levels, number formats, caps, unreadable charts, extended charts |
| `PS-SMA` | SmartArt diagrams: nested list, node text, malformed trees, caps, unreadable diagrams, placement |
| `PS-MTH` | Equations: where they are read, inline and display form, conversion, limits, damage, titles |
| `PS-OBJ` | Embedded objects: the line and the preview picture |
| `PS-CMT` | Comments: the section, threads, caps, authors, damaged parts |
| `PS-EXC` | Content that PptSight leaves out, changes, or writes only on request |

## 1. Document level

<a id="ps-doc-01"></a>**PS-DOC-01 Document start.** The output starts with the heading of the first written slide. There is no front
matter and no title for the presentation. A presentation without slides, and a range that selects no slide, give an
empty output with no newline. A non-empty output ends with exactly one `\n`. The output is UTF-8 without a byte order
mark. Units are separated by exactly one blank line.

## 2. Slides

<a id="ps-sld-01"></a>**PS-SLD-01 Slide heading.** Each written slide starts with a level-1 heading that has the slide number:

```
# Slide 5: Quarterly revenue
```

A slide without a title ([PS-SLD-02](#ps-sld-02)) has the number only: `# Slide 5`. PptSight never invents a title. The
body of a slide never writes a heading, because the text of a shape is escaped ([PS-TXT-02](#ps-txt-02)), so every line that starts with `# ` is a slide heading,
and `^# Slide (\d+)` finds each slide.

<a id="ps-sld-02"></a>**PS-SLD-02 Heading text.** The title is the first title placeholder, in the order of the shape tree, that has
visible text and a `type` of its own (`title` or `ctrTitle`). When no such placeholder has text, it is the first title placeholder with
visible text whose type came from the layout. The rules:

- A placeholder has its own `type`. A placeholder without a `type` takes the type of the placeholder of its layout that has the
  same `idx`. A placeholder without an `idx` has `idx` 0. The `idx` value 4294967295 matches nothing. A layout that is missing or
  damaged leaves such a placeholder without a type, so it is not a title. A title of this kind is the heading only when the slide has
  no title with a type of its own and text; the other title is then body text.
- A title placeholder with no visible text does not count, and the search goes on. A second title placeholder with text
  is body text, not a second heading.
- Shapes inside groups count. A hidden shape, a hidden group with its children, and the date, slide-number and footer
  placeholders never give the heading ([PS-EXC-03](#ps-exc-03), [PS-EXC-04](#ps-exc-04), [PS-EXC-08](#ps-exc-08)).
- Inside `mc:AlternateContent`, only the first understood `mc:Choice` counts, else the `mc:Fallback`, never both.
- The text is plain: runs and field results are joined, and each paragraph, line break and field is set off by a
  space. White space runs collapse to one space, and the ends are trimmed. Emphasis, links and other formatting are not written.
- The text is cut after 1024 bytes at a code point, and `…` follows the cut.
- The text is escaped as Markdown text in a heading, so that it cannot start a list, a link, an emphasis span or HTML.

<a id="ps-sld-03"></a>**PS-SLD-03 Flags comment.** A slide that is hidden ([PS-SLD-06](#ps-sld-06)) or in a section
([PS-SLD-07](#ps-sld-07)) has one comment after its heading, set off by a blank line:

```
# Slide 5: Quarterly revenue

<!-- slide 5 hidden section="Results" -->
```

The comment has the word `hidden` when the slide is hidden, and `section="name"` when the slide is in a section that has
a name. A slide without a flag has no comment. The heading and the comment are one unit.

<a id="ps-sld-04"></a>**PS-SLD-04 Slide numbering.** The number of a slide is its position in the slide list, from 1. Hidden slides and
slides whose part is missing have a number. No option renumbers the slides: `IncludeHiddenSlides` and `Slides` only choose
which slides PptSight writes. The `firstSlideNum` of the presentation, which sets the number that PowerPoint shows on the first
slide, does not change the heading. Orphan slide parts that the slide list does not name are not slides.

<a id="ps-sld-05"></a>**PS-SLD-05 Slide range.** `Slides` selects the slides from `Start` to `End`, both included. A range without an end
runs to the last slide. An `End` past the last slide is the last slide. A `Start` past the last slide selects no slide. PptSight
does not read the parts of the slides that the range leaves out. For a deck that converts in full without truncation, the
output of a range is the bytes of its slides in the full output ([PS-SLD-08](#ps-sld-08)).

<a id="ps-sld-06"></a>**PS-SLD-06 Hidden slides.** A slide is hidden when its root element has `show="0"` (or `false`). By default PptSight writes a hidden
slide and flags it ([PS-SLD-03](#ps-sld-03)). With `IncludeHiddenSlides = false` it skips the slide: nothing of the slide is written
and the other slides keep their numbers.

<a id="ps-sld-07"></a>**PS-SLD-07 Sections.** PowerPoint sections give each slide in them a section name. The sections are in the extension of
the presentation part with the `uri` `{521415D9-36F7-43E2-AB2F-B90AF26B5E84}` (`p14:sectionLst`). A section names the ids of its slides. It does not
change the order of the slides. A slide that two sections name belongs to the first. A slide that no section names has no section. Every slide of
a section has the section name in its flags comment, so that a part of the output has the section without the slides before it. The name is
cleaned for a comment: line ends, tabs, `"`, `<` and `>` become a space, other control characters are removed, a hyphen that follows a hyphen becomes
a space, the ends are trimmed, and the name is cut after 256 bytes at a code point. A section whose cleaned name is empty gives no
`section` attribute. Sections are read only when the extension list follows the slide list, as PowerPoint writes it. PptSight reads at most 1024 sections. The slides of the sections after the limit have no section ([PS-LIM-01](#ps-lim-01)).

<a id="ps-sld-08"></a>**PS-SLD-08 Slide order and missing parts.** The slides come in the order of the slide list, not in the order of the file names or of the
zip directory. `p14:sldIdLst` inside a section is not the slide list. A slide whose relationship does not name a slide part that the package holds
is *dangling*. A dangling slide has a number and a heading without a title, and it is not hidden and has no content, and it has no notice: its part does not exist, so there is nothing to
damage. A slide part that exists but cannot be read is not dangling: it has a damage notice ([PS-ERR-02](#ps-err-02)).

*Slice property:* for a deck that converts in full, without truncation and
without `LimitExceeded`, the output of `Slides = n..n` is the bytes from the heading of slide n up to the byte before the
next written heading, without the blank line between them. For the last written slide it ends at the end of the output
without the final line end. The notes and the damage notice of a slide belong to the slide. Truncation and the inflate budget of the conversion ([PS-LIM-01](#ps-lim-01)) are the exceptions.

## 3. Order and text

<a id="ps-ord-01"></a>**PS-ORD-01 Order of the shapes.** The shapes of a slide are written in the order of the shape tree (z-order, back to front), with
the slide heading first. The shape that gave the heading is not written again in the body. Another title placeholder with text is
body text. This is the order in which the author stacked the shapes. It is *not* a visual reading order: a title that sits at the
bottom of the slide, or a text box that was added last and sits at the top, still comes in stacking order. The output has no positions, so an agent cannot rebuild a visual order from it.

<a id="ps-txt-01"></a>**PS-TXT-01 Paragraphs and runs.** The text of a shape (`p:txBody`) is written paragraph by paragraph. The runs of a paragraph are
joined without a separator, and each paragraph is a Markdown paragraph, set off by a blank line. A paragraph with no text, and a shape with no
paragraph that has text, write nothing ([PS-EXC-07](#ps-exc-07)). Text in the shapes of a group is written where the group stands, at any depth up to the
group limit ([PS-LIM-01](#ps-lim-01)). A paragraph that does not fit the paragraph buffer is written in pieces that form one block. Every paragraph is its own block ([PS-TXT-10](#ps-txt-10)).

<a id="ps-txt-02"></a>**PS-TXT-02 Escaping.** Text is escaped so that Markdown shows it as it is: it cannot start a heading, a list, a quote, a link, an emphasis
span, a code span or HTML. The rules are those of [MD-ESC-*](docsight-markdown.md), because both products use the same writer.
Entities are decoded, a no-break space is a space, a soft hyphen and zero-width characters are removed, control characters are removed, line ends in text are a
space, and bytes that are not valid UTF-8 become U+FFFD.

<a id="ps-txt-03"></a>**PS-TXT-03 Line breaks.** A line break (`a:br`) is a Markdown hard break (a backslash and a line end) when text follows it in the paragraph. A break at the
end of a paragraph writes nothing.

<a id="ps-txt-04"></a>**PS-TXT-04 Emphasis.** The direct properties of a run give the emphasis: `b` gives `**bold**`, `i` gives `*italic*`, and a `strike` that is not `noStrike`
gives `~~strike~~`. Only the properties that the run states count. Emphasis that comes from the layout, the master or the presentation defaults is not written (about 0.5% of the runs of body placeholders have it).
White space at the edge of an emphasised run stays outside the markers.

<a id="ps-txt-05"></a>**PS-TXT-05 Fields.** A field (`a:fld`) writes its cached text. The exception is a slide-number field (`type="slidenum"`): it writes the number that
PowerPoint shows, which is the position of the slide plus `firstSlideNum` minus 1. The heading keeps the position ([PS-SLD-04](#ps-sld-04)).

<a id="ps-txt-06"></a>**PS-TXT-06 Links.** A run with a click link (`a:hlinkClick` in its run properties) that has an external relationship is written as `[text](url)`.
Runs in a row with the same link are one link. A link whose text is empty or only white space is not written, and neither is its destination. A link without a relationship, a link whose `r:id` is empty, a link with an unusable scheme (`javascript:`, `vbscript:`,
`data:`), and a link with any `ppaction` other than a slide jump write the text only. The destination is escaped as in [MD-LNK-02](docsight-markdown.md). The mouse-over
link (`a:hlinkMouseOver`) is ignored. The click link of a shape is [PS-TXT-11](#ps-txt-11).

<a id="ps-txt-07"></a>**PS-TXT-07 Slide jumps.** A link with `action="ppaction://hlinksldjump"` whose relationship names a slide of the slide list is written as `[text](#slide-N)`, with the
slide number of [PS-SLD-04](#ps-sld-04). The output has no anchors: the link is a reference to a slide that a reader finds with `# Slide N`. A jump to a part that is no slide of the
list writes the text only.

<a id="ps-txt-08"></a>**PS-TXT-08 Superscript and subscript.** A run with a `baseline` above 0 is written between `<sup>` and `</sup>`, and one below 0 between `<sub>` and `</sub>`. Runs in a row with the
same baseline share one pair of tags. A tag never crosses a line break, a link boundary or the end of a paragraph. Emphasis markers stay inside the tags.

<a id="ps-txt-09"></a>**PS-TXT-09 Alternate content.** Inside `mc:AlternateContent`, PptSight reads the first `mc:Choice` whose `Requires` names only namespaces that it understands
(PresentationML, DrawingML, relationships, `a14`, `p14`), else the `mc:Fallback`, never both.

<a id="ps-txt-10"></a>**PS-TXT-10 Blocks.** Every paragraph of a shape is one Markdown block. Every line that a line break (`a:br`) starts is a line of that block, written after a hard break
([PS-TXT-03](#ps-txt-03)). PptSight never joins two paragraphs into one, never joins the text on the two sides of a line break into one word, and never splits a word. A reader that cuts the output at its blocks and at its
hard breaks gets the paragraphs and the lines of the slide as the author typed them. A table cell is one line, and its paragraphs are joined with `<br>` ([PS-TBL-04](#ps-tbl-04)). The alt text of a shape, a picture line, a media line and a link line are blocks of their own.

<a id="ps-txt-11"></a>**PS-TXT-11 Click link of a shape.** A shape (`p:sp`, `p:pic` or a graphic frame) can have a click link in `a:hlinkClick` of its `p:cNvPr`, so that a click on the whole shape follows it ([PS-EXC-18](#ps-exc-18)).
PptSight writes it as a link line, a paragraph of its own after everything that the shape wrote, with the fixed link text `Link`:

```markdown
Button text

[Link](https://example.com/a)
```

- The destination follows the rules of a link in a run ([PS-TXT-06](#ps-txt-06), [PS-TXT-07](#ps-txt-07)): an external relationship gives its URL, and `action="ppaction://hlinksldjump"` with a relationship to a slide of the slide list gives `#slide-N`.
- The link text is not the text or the alt text of the shape, so that the line repeats nothing that the shape wrote. The text is the same for every link line, so a reader can find them.
- The shape writes no link line when the relationship is missing or has no usable target, when the scheme is `javascript`, `vbscript` or `data`, when the `r:id` is empty (the play action of media has an empty `r:id`), when the action is not a slide jump, when it is hidden or decorative, and when its text is the heading of the slide ([PS-ORD-01](#ps-ord-01)).
- The shape writes no link line when a run of the same shape (a run of its text, or of a cell of its table) wrote a link of the same kind and the same destination: the line would repeat a link that the text already holds. The destinations are compared byte for byte, so a URL that differs in case or in a trailing slash is another destination, and the line is written. A link in another shape of the slide never hides the line.
- The mouse-over link (`a:hlinkMouseOver`) is ignored. A link on a group is ignored. A shape in a notes page has its link line in the notes ([PS-NOT-02](#ps-not-02)).

<a id="ps-txt-12"></a>**PS-TXT-12 Private-use code points.** A code point of a private-use area (U+E000 to U+F8FF and the planes 15 and 16) is written as stored. Symbol and Wingdings
runs hold their glyphs there (U+F0B7 is the bullet of Symbol), and decks with legacy-encoded text hold whole words there. PptSight does not read typefaces and does not map symbol fonts, so such a code point reaches the
output unchanged and a reader shows it as a box or nothing. The text of the characters is not lost, but it has no meaning without its font. A mapping of the Symbol and Wingdings tables is not part of the contract.

<a id="ps-lst-01"></a>**PS-LST-01 List items.** A paragraph is a list item when its effective bullet is a character (`a:buChar`), a picture (`a:buBlip`) or an automatic number
(`a:buAutoNum`). A bullet is written as `- `, a number as `1.`. A paragraph whose bullet is `a:buNone`, and a paragraph that no tier of the cascade gives a bullet, is a
plain paragraph. The bullet character, its font, colour and size, and the indent are not written. A list item with no text writes nothing, and a list item has the emphasis, links and
line breaks of any paragraph (a line break continues the item on an indented line).

<a id="ps-lst-02"></a>**PS-LST-02 Where the bullet comes from.** For the level of the paragraph, the first of these tiers that sets a bullet decides, and a tier that sets one replaces the bullet of every tier below it:

1. the `a:pPr` of the paragraph;
2. the `a:lstStyle` of the shape;
3. the `a:lstStyle` of the layout placeholder that the shape matches;
4. the `a:lstStyle` of the master placeholder of the same class as the layout placeholder;
5. the text style of the master for the class (`p:titleStyle`, `p:bodyStyle` or `p:otherStyle`);
6. the `p:defaultTextStyle` of the presentation.

A shape that is no placeholder (a text box or an autoshape) uses the tiers 1, 2, `p:otherStyle` and 6. The *class* of a placeholder type is title (`title`, `ctrTitle`), other (`dt`, `ftr`, `sldNum`, `hdr`)
or body (every other type, so `body`, `subTitle` and `obj` are alike). A slide placeholder matches the layout placeholder with the same `idx`, whatever the type; with no such `idx`, it matches the first layout placeholder of its class.
The `idx` value 4294967295 matches nothing. A placeholder that matches no layout placeholder uses the master tiers of its class (tiers 4 to 6). A placeholder without a `type` has the type of the layout placeholder with its `idx` ([PS-SLD-02](#ps-sld-02)).
The tiers 3 to 6 are read once for each layout, and the layout is read only when a paragraph needs it, so a paragraph that states its own bullet needs no layout. A layout, a master or a relationship that is missing or damaged gives no inherited bullet and stops nothing.
`a:defPPr` is not read. Master and layout text on the layout itself is not written ([PS-EXC-05](#ps-exc-05)).

<a id="ps-lst-03"></a>**PS-LST-03 Numbers.** Every automatic number is written as a decimal number and a period, whatever its scheme (`arabicParenR`, `romanLcPeriod`, `alphaUcPeriod` and the others). The numbers are counted for each text body and level.
A run of numbered paragraphs at one level has one scheme and one `startAt`. Its first number is `startAt` (1 when absent), and each later paragraph has the number after the one before. A run ends at the same level when a paragraph has no number
(a bullet, `a:buNone` or no bullet), or has another scheme or `startAt`; a paragraph at a shallower level ends the runs of all deeper levels. A paragraph at a deeper level does not end the run. A paragraph with no text is not counted and does not end a run.
The output writes the number of each item, so a reader sees the number that the deck shows, even where Markdown would renumber the list.

<a id="ps-lst-04"></a>**PS-LST-04 Levels.** The level (`lvl` of `a:pPr`, 0 to 8) nests the item under the item before it with a lower level, as in DocSight ([MD-LST-05](docsight-markdown.md)). A level above 8 is level 8, so the output nests nine levels at most. A `lvl` that is not a non-negative integer is level 0.

<a id="ps-lst-05"></a>**PS-LST-05 One list for each text body.** The items of one shape are one list. The lists of two shapes are two lists, and PptSight writes the second with the other marker (`*` or `)`) when no other block is between them, so that Markdown does not join them. A list does not continue into the next slide, because the slide heading comes between. The
output of a slide does not depend on the slides before it, so a range of one slide is the same bytes as the slide in the full conversion. Shapes of a group are lists in place, in z-order ([PS-TXT-01](#ps-txt-01)).

## 4. Tables

A table is a graphic frame whose data is `a:tbl`. PptSight writes it with the table writer that DocSight uses, so a table follows
[MD-TBL-01](docsight-markdown.md) to [MD-TBL-07](docsight-markdown.md) except where a rule below says otherwise.

<a id="ps-tbl-01"></a>**PS-TBL-01 Tables.** A table is written as a GFM pipe table at its place in the order of the shapes ([PS-ORD-01](#ps-ord-01)), also when it is in a group or in a table placeholder:

```markdown
| Name | Qty |
| --- | --- |
| Bolt | 4 |
```

- Each row is `| cell | cell |`, with one space on each side of the cell text. A row that is shorter than the table has empty cells at the end.
- A hidden table is dropped ([PS-EXC-08](#ps-exc-08)). The alt text of a table is a paragraph before it ([PS-EXC-14](#ps-exc-14)).
- A table is never a layout container. [MD-TBL-08](docsight-markdown.md) does not apply, so a table with one cell is a table.
- Trailing rows and columns that are blank are removed, and a table that has no content after that writes nothing ([MD-TBL-04](docsight-markdown.md)).
- A table that is larger than the table buffer (256 rows or 256 KiB) is written row by row, and the header is decided on the rows in the buffer ([MD-LIM-03](docsight-markdown.md)).
  Every other part of the output does not depend on the size of the buffer.

<a id="ps-tbl-02"></a>**PS-TBL-02 Header row.** The first row is the header when `a:tblPr` has `firstRow="1"` (or `true`). PowerPoint sets this flag for the *Header Row* check box.
Without the flag, the first row is promoted by the rules of [MD-TBL-02](docsight-markdown.md) (typed columns under text labels, at least two rows, no span in the first row). Otherwise the table has an
empty header row, `|  |  |`, followed by `| --- | --- |`, so that the rows stay data. Only the first row can be a header.

<a id="ps-tbl-03"></a>**PS-TBL-03 Merged cells.** A merged cell writes its text once, in its first column and row. The cells that it covers are empty cells.
- A cell with `gridSpan` or `rowSpan` is the first cell of a merge. The cells that it covers carry the merge: `hMerge="1"` covers a cell to the right, and `vMerge="1"` covers a cell below.
  PptSight reads these two flags and not the `gridSpan` and `rowSpan` attributes, because PowerPoint always writes the covered cells.
- A covered cell has no content: PptSight drops its paragraphs. A `vMerge` cell that no cell above reaches (a cell in the first row, or below a shorter row) is not covered, and keeps its content.
- A table whose first row has a merged cell is not promoted to a header by the rules of [MD-TBL-02](docsight-markdown.md).

```markdown
| Wide |  | End |
| --- | --- | --- |
| a | b | c |
```

<a id="ps-tbl-04"></a>**PS-TBL-04 Cell text.** The paragraphs of a cell follow the text rules ([PS-TXT-01](#ps-txt-01) to [PS-TXT-08](#ps-txt-08)): emphasis, links, superscript and subscript are written.
The rules of [MD-TBL-05](docsight-markdown.md) to [MD-TBL-07](docsight-markdown.md) decide how a cell is flattened to one line:
- The paragraphs of a cell are joined with `<br>`, and a paragraph that has no text writes nothing.
- A line break (`a:br`) in a cell is `<br>`.
- A list item in a cell is `• text` for a bullet and `3. text` for a number, with no nesting. The numbers of a cell are counted for the cell.
- `|` is written as `\|`. A cell has no line start, so a `#`, `-` or `1.` at the start of a paragraph is not escaped; the other escapes of [PS-TXT-02](#ps-txt-02) apply.

## 5. Pictures and media

PptSight never opens a picture or a media file. It writes the name of the part that holds it, so the size of the media does not change the memory of a conversion.

<a id="ps-img-01"></a>**PS-IMG-01 Pictures.** A picture (`p:pic`) is written as an image at its place in the order of the shapes, as a paragraph of its own, also when it is in a group or in a picture placeholder:

```markdown
![A red dot](ppt/media/image1.png)
```

- The part is the part name of the picture: the name of its zip entry, with no leading slash.
- A picture without alt text is `![](ppt/media/image1.png)` ([PS-EXC-15](#ps-exc-15)).
- A hidden picture is dropped ([PS-EXC-08](#ps-exc-08)). A decorative picture is not written ([PS-IMG-07](#ps-img-07)).
- A picture that plays media is a media line, and its poster is not written ([PS-IMG-05](#ps-img-05)).

<a id="ps-img-02"></a>**PS-IMG-02 Alt text.** The alt text of a shape is the `descr` attribute of its `p:cNvPr`, followed by one space (U+0020) and its `title` attribute when the title is not empty and differs from the description ([PS-EXC-16](#ps-exc-16)).
The two attributes are one text and one block, `descr title`, never two blocks, and the separator is the only text that PptSight adds. A shape with only a title has the title as its alt text, and a title that equals the description is written once.
PptSight never uses the name of the shape, which is a label such as `Picture 5`.
- The text is cleaned as text ([PS-TXT-02](#ps-txt-02)): a line end is a space and the ends are trimmed. The description and the title are each cut after 4096 bytes at a code point.
- In `![alt](...)` the alt text is escaped as in [MD-ESC-05](docsight-markdown.md). Alt text that is written as a paragraph is escaped as text.
- A picture that has no usable source ([PS-IMG-03](#ps-img-03)) writes its alt text as a paragraph. Without alt text it writes nothing.

<a id="ps-img-03"></a>**PS-IMG-03 Source and base URL.** The source is the `r:embed` of the first `a:blip` of the picture, else its `r:link`.
- An internal relationship of the type `image` names a part. PptSight resolves the target against the folder of the slide part, decodes percent escapes, and removes `.` and `..` segments. A target that starts with `/` is relative to the package root.
- The part is usable when the target stays inside the package and the package holds the part. PptSight finds the zip entry without regard to case, and writes the name as the zip directory spells it.
- A part is not usable when its name ends in `.xml` or `.rels`, or contains `:`, or when the destination is longer than 4096 bytes, or has a scheme that [MD-LNK-03](docsight-markdown.md) refuses.
- The destination is written as in [MD-LNK-02](docsight-markdown.md): a part name with white space or parentheses is wrapped, `![](<ppt/media/my image (1).png>)`.
- `PptxMarkdownOptions.ImageBaseUrl` comes before the part name, as it is. With `https://host/deck-42/`, the destination is `https://host/deck-42/ppt/media/image1.png`. PptSight adds no `/` and encodes nothing.
  A host that stores pictures under other names maps the part name and does not only prefix it. The option applies to the parts of pictures and of media files, and not to external targets.
- A relationship that is missing, or of another type, gives no usable source.
- Every part name that this rule writes for a picture ([PS-IMG-01](#ps-img-01), [PS-IMG-06](#ps-img-06), [PS-OBJ-02](#ps-obj-02)) names an image of `PptxDocument.GetImages`, and `PptxDocument.TryGetImage` finds it from the destination without the base URL ([Extract images](pptsight-converting.md#extract-images)). A media file of [PS-IMG-05](#ps-img-05) is not an image.

<a id="ps-img-04"></a>**PS-IMG-04 External pictures.** A relationship with `TargetMode="External"` gives `![alt](url)` when its target is usable: not empty, at most 4096 bytes, and a scheme other than `file`, `javascript`, `vbscript` and `data`.
`https`, `http`, `mailto` and relative targets are kept. The base URL does not apply. An embedded picture wins over an external one that the same `a:blip` names. A target that is not usable gives no source, so the alt text stands for the picture ([PS-IMG-02](#ps-img-02)).

<a id="ps-img-05"></a>**PS-IMG-05 Media.** A picture whose `p:nvPr` has `a:videoFile`, `a:audioFile` or `p14:media` plays media. It is written as a link line instead of an image:

```markdown
[Two mice](ppt/media/media1.mp4)
```

- The link text is the alt text. Without alt text it is `Video` for `a:videoFile`, `Audio` for `a:audioFile`, and `Media` when only `p14:media` names the file.
- The target is the `r:embed` of `p14:media`, else the `r:link` of `a:videoFile` or `a:audioFile`. An internal relationship of the type `video`, `audio` or `media` gives a part, written as in [PS-IMG-03](#ps-img-03), with the base URL.
  An external relationship gives its URL as in [PS-IMG-04](#ps-img-04), so a video of the web is a link to the web.
- Without a usable target the line is the alt text as a paragraph, or nothing.
- The poster picture of the media is not written. The play action of the shape (`ppaction://media` with an empty `r:id`) is not a link.

<a id="ps-img-06"></a>**PS-IMG-06 Picture fills.** A shape (`p:sp`) whose `p:spPr` has a picture fill (`a:blipFill`) writes the image line of [PS-IMG-01](#ps-img-01) with its own alt text, and then its text.
The source, the base URL and the decorative mark work as for a picture. Other fills are not written: the background of a slide, a bullet picture, the fill of a line, and the fill of a table cell.

<a id="ps-img-07"></a>**PS-IMG-07 Decorative shapes.** PowerPoint marks a shape as decorative with `adec:decorative` in the extension list of its `p:cNvPr`
(`adec` is `http://schemas.microsoft.com/office/drawing/2017/decorative`). A `val` of `1` or `true` marks the shape.
A decorative picture, media file or picture fill writes nothing ([PS-EXC-11](#ps-exc-11)). Another decorative shape writes no alt text, and writes its text as any shape does.

<a id="ps-img-08"></a>**PS-IMG-08 Alt text of other shapes.** The alt text of a shape that is not a picture is written as a plain paragraph before the content of the shape ([PS-EXC-14](#ps-exc-14)):
a text shape before its text, a group before its children, a table before its rows. A graphic frame that holds an embedded object writes its alt text and then its line ([PS-OBJ-01](#ps-obj-01)). A chart writes its alt text and then its title and table ([PS-CHT-03](#ps-cht-03)), and a diagram its alt text and then its list ([PS-SMA-06](#ps-sma-06)). A connector and an ink part write nothing ([PS-EXC-12](#ps-exc-12)). A hidden shape writes nothing, and neither does the title shape that the heading wrote ([PS-ORD-01](#ps-ord-01)).

<a id="ps-img-09"></a>**PS-IMG-09 Alt text that is a payload.** An alt text that holds data and no description is written as the marker `[embedded data]` and never as the data ([PS-EXC-27](#ps-exc-27)). The text is a payload when, after the cleaning of [PS-IMG-02](#ps-img-02) and before the cut at 4096 bytes, it
- starts with `data:`, `cid:`, `blob:` or `mk:@MSITStore:`, in any ASCII case, or
- is a run of 200 bytes or more that has only the characters `A-Z`, `a-z`, `0-9`, `+`, `/` and `=` (base64, and so hex).

The description and the title are tested one by one, and each one that is a payload is the marker. The rest of PS-IMG-02 applies to the result: the marker is escaped as any alt text (`\[embedded data\]` in `![...]`), a title that differs is written after it, and a payload title that equals a payload description is written once. An alt text that only mentions a payload after other text, an `http`, `https` or `file` address, a drive path and any text with a space or another character in a long run are written as they are.

## 6. Speaker notes

A slide can have a notes page: a part that the slide names with a relationship of the type `notesSlide`. The page has the same kinds of shapes as a slide, and a notes master gives it its styles.

<a id="ps-not-01"></a>**PS-NOT-01 Notes section.** After the shapes of a slide, PptSight writes the notes of the slide under a level-2 heading:

```markdown
# Slide 5: Quarterly revenue

First point

## Notes

Speaker text, with its own lists.
```

- `IncludeNotes` is `true` by default. With `false`, PptSight does not read the notes pages.
- The heading `## Notes` is one block of its own, and it counts as one block in `BlockCount` whatever the notes start with. PptSight writes it before the first paragraph, picture, media line or table of the notes that has content. When a table comes first, the heading is written with the first unit of the table, so a cut keeps or drops the two together. Notes without content write nothing, not even the heading: this is the case for a slide without a notes page,
  a relationship that names no part of the package, a page that has only the placeholders that [PS-NOT-02](#ps-not-02) leaves out, and a page whose paragraphs have no text.
- The body of a slide never writes a heading ([PS-SLD-01](#ps-sld-01)), so a line that starts with `## Notes` is the section. Every slide has at most one.
- The notes of a hidden slide are written with the slide. A hidden slide that `IncludeHiddenSlides = false` skips has no notes in the output.

<a id="ps-not-02"></a>**PS-NOT-02 Shapes of a notes page.** PptSight reads the notes page in the order of its shape tree and writes its shapes by the rules of a slide: text ([PS-TXT-01](#ps-txt-01) to [PS-TXT-11](#ps-txt-11)), lists, tables, pictures and alt text.
- The placeholders of the types `sldImg` (the picture of the slide), `sldNum`, `hdr`, `ftr` and `dt` are not written, and neither is a hidden shape ([PS-EXC-22](#ps-exc-22)).
- Every other shape is written: the body placeholder, and a text box that the author added to the page. A placeholder of the type `title` is not a heading here: its text is a paragraph.
- A field of the type `slidenum` writes the number of the slide that the notes belong to ([PS-TXT-05](#ps-txt-05)).
- The static text of the notes master is not written ([PS-EXC-22](#ps-exc-22)).

<a id="ps-not-03"></a>**PS-NOT-03 Lists in notes.** The bullet of a notes paragraph comes from the first of these tiers that sets one for its level:

1. the `a:pPr` of the paragraph;
2. the `a:lstStyle` of the shape;
3. the `a:lstStyle` of the placeholder of the notes master that the shape matches, by `idx` and then by class, as in [PS-LST-02](#ps-lst-02);
4. `p:notesStyle` of the notes master.

The text styles of the slide master and `p:defaultTextStyle` of the presentation do not apply to notes. A text box that is no placeholder uses the tiers 1 and 2 only. The notes master is found through the `notesMaster` relationship of the notes page. A notes master that is missing or damaged gives no inherited bullet and stops nothing.
Numbers, levels and the writer are those of [PS-LST-03](#ps-lst-03) to [PS-LST-05](#ps-lst-05).

<a id="ps-not-04"></a>**PS-NOT-04 When notes are read.** PptSight reads the notes page of a slide after the slide part, and only for a slide that it writes, so the memory of a conversion does not hold the notes of other slides. The notes master is read when the first notes paragraph needs it, and
kept for later pages ([PS-LIM-01](#ps-lim-01)). The notes page belongs to its slide: it counts in the slice of the slide ([PS-SLD-08](#ps-sld-08)), in the units of the slide ([PS-TRN-01](#ps-trn-01)) and in `LastCompleteSlide` ([PS-RES-01](#ps-res-01)).
A damaged notes page is [PS-ERR-03](#ps-err-03).

## 7. Truncation

<a id="ps-trn-01"></a>**PS-TRN-01 Truncation.** When the output would pass `MaxOutputBytes`, PptSight writes the units that fit, and a notice line:

```
> **[PptSight: output truncated at N bytes in slide S of T; continue from slide S]**
```

`N` is `MaxOutputBytes`, `T` is the number of slides in the presentation, and `S` is the number of the slide of the first unit that PptSight dropped. All three
are deck numbers ([PS-SLD-04](#ps-sld-04)), so a caller can continue with `Slides = SlideRange.From(S)`. A unit is never cut. The heading of a slide and the `## Notes` heading are written only together with the unit after them in the same slide, so the output never ends with a heading that has lost its content, and a slide that is only a heading is still written. The heading of a slide, the `## Notes` heading, each paragraph of the notes and a damage notice are units of the slide that they belong to, so a cut in the notes of slide 12 names slide 12, and a conversion that continues from slide 12 writes its heading and its notes again. The
output, including the notice, is not longer than the limit. If the notice does not fit, the output is empty. A document that fits
the limit exactly is not truncated. The result reports `IsTruncated`, the slides written, the number of the last slide written
in full, and `NextSlide`, which is `S` ([PS-RES-01](#ps-res-01)). A slide that is only a heading is complete.

## 8. Limits

<a id="ps-lim-01"></a>**PS-LIM-01 Limits.** A presentation that passes a limit fails with `PptSightErrorKind.LimitExceeded`. The limits
are sized for presentations, not for documents. See [the limits table](pptsight-converting.md#limits) for the values. The zip entry limit (4,096) is the practical ceiling for slides: a slide takes about 5.5 entries, so about 650 slides with notes fit. The slide limit (1,000) is separate.
A limit of the package or of the presentation part (zip entries, central directory, part size, slide count, tag size, nesting) fails the open.
The size of a part, its inflate ratio and the inflate budget are checked against the uncompressed size that the zip directory declares, before any byte is read, and the bytes that are inflated are checked again. The result of a limit therefore depends on the file, not on how much of a part a conversion reads. A limit of a slide, of its notes page, of a comments part, of a chart part or of a diagram part (part size, nesting, group depth, inflate ratio, the rows or cells of one table) and the inflate budget of one conversion fail the conversion, and the output that was
completed before the failure stays: a slide that fails can leave its heading and its first blocks. A table with more than 1,000 rows or 4,096 cells fails the conversion with `LimitExceeded`. The cells of a merge count, because PowerPoint writes them. The limits apply to each table. The table buffer is not a limit: a larger table is written row by row ([PS-TBL-01](#ps-tbl-01)).
The limit of sections is not an error: slides in the later sections have no section. A slide whose placeholder comes after the first 64 KiB of its part is inflated three times (the search for a placeholder, the scan of the shape tree and the conversion), and all three are charged to the inflate budget. A conversion that ends at `MaxOutputBytes` can open a part once more, uncharged, to check its limits. A notes page has the limits of a slide part, and a notes page that many slides name is read for each of them and charged to the inflate budget each time.

## 9. Errors

<a id="ps-err-01"></a>**PS-ERR-01 Errors.** PptSight reports a file that it cannot read as a `PptSightException`:

| Kind | Cause |
|------|-------|
| `Encrypted` | The input is an Office compound file with an encrypted package. |
| `InvalidPackage` | The input is not a zip archive; the zip directory is damaged; the package has no presentation part; the root of the presentation part is not `p:presentation` in the PresentationML namespace (Transitional or Strict); or the presentation part is damaged. A damaged slide part or notes part is not a cause: see [PS-ERR-02](#ps-err-02). |
| `LimitExceeded` | [PS-LIM-01](#ps-lim-01). |
| `InternalError` | A defect in PptSight. |

The relationships of the presentation part must fit the relationship limits, else the open fails with `LimitExceeded`. The presentation part is found through the `officeDocument` relationship of the package, else at `ppt/presentation.xml`. PptSight does not read
`[Content_Types].xml`. The root element decides, so the six variants open alike. A damaged relationships part leaves the slides dangling
([PS-SLD-08](#ps-sld-08)); a damaged layout leaves its placeholders without a type ([PS-SLD-02](#ps-sld-02)).

<a id="ps-err-02"></a>**PS-ERR-02 Damaged slide.** A slide part that is damaged does not stop the conversion. The part is damaged when its zip entry cannot be inflated (a deflate error, or a zip directory that declares a negative size or a compressed size larger than the package), when its root element is not a PresentationML `sld`, when it has a DOCTYPE declaration,
when its XML declaration names another encoding than UTF-8 or UTF-16 or is longer than PptSight reads, or when it ends inside markup or with elements still open. Damage is a property of the file, so it does not depend on how PptSight reads the part.
The slide then has:

1. its heading ([PS-SLD-01](#ps-sld-01)). The title, the hidden flag and the section are those that PptSight found before the damage: a part that is damaged before its title has `# Slide N`, and a part whose root element is read keeps its hidden flag;
2. the content that PptSight read before the damage point, complete: a paragraph that the damage cuts is written with the runs that were read, a table writes its complete rows and the cells that it read of the row that was cut, and every other construct that was open is closed. The content after the damage point is lost;
3. the damage notice, a unit of the slide, set off by a blank line:

```
> **[PptSight: slide 7 could not be read completely]**
```

4. the notes of the slide, as for any slide ([PS-NOT-01](#ps-not-01)), because the notes page is another part, and the comments with `IncludeComments` ([PS-CMT-01](#ps-cmt-01)).

PptSight does not check the CRC-32 of zip entries. Accidental damage that still decompresses can give wrong text without a notice, and the size and depth limits ([PS-LIM-01](#ps-lim-01)) apply either way. A stored CRC-32 that does not match intact data changes nothing. Image copies check the CRC-32.

The notice names the slide in deck numbers. A slide has one notice, also when its notes page is damaged too ([PS-ERR-03](#ps-err-03)). The conversion goes on with the next slide, and the result counts the slide ([PS-RES-01](#ps-res-01)).
A hidden slide that `IncludeHiddenSlides = false` skips is not read past its root element, so damage after the root element of a skipped slide is not seen. A limit of a slide ([PS-LIM-01](#ps-lim-01)), an encrypted package and a defect of PptSight are not damage: they stop the conversion.
A damaged layout, master, notes master or relationships part is not damage of the slide: it has no notice, and it leaves placeholders without a type or bullet and links without a destination.

<a id="ps-err-03"></a>**PS-ERR-03 Damaged notes page.** A notes page is damaged by the same criteria as a slide part ([PS-ERR-02](#ps-err-02)). The slide keeps its content and the notes that PptSight read before the damage, and the damage notice follows them. A comments part is damaged by the same criteria, and its notice is [PS-CMT-05](#ps-cmt-05). The `## Notes` heading is written only
when the notes had content before the damage. A slide whose notes page is damaged, and whose slide part is not, has the notice after the notes; a slide whose slide part is damaged has the notice before the notes. Notes pages are read only with `IncludeNotes = true`, so a damaged page is not seen with `false`.

## 10. Result

<a id="ps-res-01"></a>**PS-RES-01 Result.** `PptxMarkdownResult` describes the output of one conversion. The numbers are deck numbers ([PS-SLD-04](#ps-sld-04)).

| Field | Value |
|-------|-------|
| `SlideCount` | The number of slides in the slide list. It does not depend on `Slides` or `IncludeHiddenSlides`. |
| `SlidesWritten` | The slides whose heading is in the output. A hidden slide that is skipped is not written. |
| `LastCompleteSlide` | The number of the last slide that is complete in the output, with its notes and its damage notice, or 0. A slide that is only a heading is complete. After a truncation, it is the last written slide before the slide that the notice names. To continue, use `NextSlide`, not the slide after this one. |
| `NextSlide` | After a truncation, the number `S` in the truncation notice ([PS-TRN-01](#ps-trn-01)): the first slide that is not written in full, to pass to `SlideRange.From` to continue. 0 when the output is not truncated. It is not the slide after `LastCompleteSlide` when a skipped hidden slide or the start of a range lies between them: a cut inside the first slide of a range leaves `LastCompleteSlide` at 0. A slide that is larger than the limit on its own is named again by every continuation. |
| `DamagedSlideCount` | The slides before the end of the output that carry a damage notice ([PS-ERR-02](#ps-err-02)). A slide that the truncation cut is not counted: it is written again by a conversion that continues from it. |
| `BytesWritten` | The bytes in the output, including a truncation notice. |
| `BlockCount` | The blocks written: slide headings with their flags, paragraphs, list items, images, tables, headings of notes, headings of comments, comments and notices. |
| `IsTruncated` | `true` when `MaxOutputBytes` cut the output ([PS-TRN-01](#ps-trn-01)). |

A conversion that fails returns no result. The slide in the truncation notice, `LastCompleteSlide` and `SlidesWritten` agree: the notice names the slide `S` of the first unit that was dropped, and the complete slides are those before `S`.
The result has no count of the skipped hidden slides: `SlideCount - SlidesWritten` is that count for a conversion without `Slides` and without truncation.

## 11. Exclusions and policies

Nothing is dropped silently: every row names a default. Status: every row is implemented.

| Id | Content | Default |
|----|---------|---------|
| <a id="ps-exc-01"></a>PS-EXC-01 | Speaker notes | written by default under `## Notes` ([PS-NOT-01](#ps-not-01)); `IncludeNotes = false` drops them |
| <a id="ps-exc-02"></a>PS-EXC-02 | Hidden slides | written and flagged; `IncludeHiddenSlides = false` skips them without renumbering |
| <a id="ps-exc-03"></a>PS-EXC-03 | Date and slide-number placeholders | dropped; the slide heading has the number |
| <a id="ps-exc-04"></a>PS-EXC-04 | Footer placeholder text | dropped |
| <a id="ps-exc-05"></a>PS-EXC-05 | Static text and logos of layouts and masters | dropped |
| <a id="ps-exc-06"></a>PS-EXC-06 | Placeholder prompt text | dropped |
| <a id="ps-exc-07"></a>PS-EXC-07 | Empty placeholders and shapes | dropped |
| <a id="ps-exc-08"></a>PS-EXC-08 | Hidden shapes | dropped |
| <a id="ps-exc-09"></a>PS-EXC-09 | Comments | not written by default; `IncludeComments = true` writes them under `## Comments` ([PS-CMT-01](#ps-cmt-01)) |
| <a id="ps-exc-10"></a>PS-EXC-10 | Animations, transitions and timing | not written; they have no text |
| <a id="ps-exc-11"></a>PS-EXC-11 | Decorative pictures | skipped ([PS-IMG-07](#ps-img-07)) |
| <a id="ps-exc-12"></a>PS-EXC-12 | Ink, and connectors without text | dropped |
| <a id="ps-exc-13"></a>PS-EXC-13 | Document properties such as title and author | not written |
| <a id="ps-exc-14"></a>PS-EXC-14 | Alt text on shapes that are not pictures | written as a paragraph before the shape ([PS-IMG-08](#ps-img-08)) |
| <a id="ps-exc-15"></a>PS-EXC-15 | Pictures without alt text | written as `![](part)` ([PS-IMG-01](#ps-img-01)) |
| <a id="ps-exc-16"></a>PS-EXC-16 | The title attribute of a shape | appended to the alt text when it differs ([PS-IMG-02](#ps-img-02)) |
| <a id="ps-exc-17"></a>PS-EXC-17 | Shapes outside the slide area | written, with no marker |
| <a id="ps-exc-18"></a>PS-EXC-18 | Shape-level hyperlinks | a click link is written as a link line ([PS-TXT-11](#ps-txt-11)); a mouse-over link is ignored |
| <a id="ps-exc-19"></a>PS-EXC-19 | Superscript and subscript | `<sup>` and `<sub>` |
| <a id="ps-exc-20"></a>PS-EXC-20 | Chart axis titles beyond the first category axis, data labels, hidden series and user shapes | the title of the first category axis is the header of the innermost category column ([PS-CHT-03](#ps-cht-03), [PS-CHT-08](#ps-cht-08)); data labels not written; series, rows and levels past the caps reported in a line ([PS-CHT-01](#ps-cht-01), [PS-CHT-02](#ps-cht-02), [PS-CHT-08](#ps-cht-08)); the text of user shapes is not written; the series of a filtered list (`c15:filteredBarSeries` and the like), which PowerPoint hides, are not read and are counted in a line ([PS-CHT-13](#ps-cht-13)) |
| <a id="ps-exc-27"></a>PS-EXC-27 | Data that an alt text holds (a `data:` URI, a `cid:`, `blob:` or `mk:@MSITStore:` reference, a long base64 or hex run) | not written: the alt text is the marker `[embedded data]` ([PS-IMG-09](#ps-img-09)) |
| <a id="ps-exc-26"></a>PS-EXC-26 | Comment dates, resolved state and anchors | not written: a comment is its author and text, in the order of the file; the date, whether the thread is resolved, and the shape or text that a modern comment points at are not read ([PS-CMT-02](#ps-cmt-02)) |
| <a id="ps-exc-21"></a>PS-EXC-21 | Empty sections | not written |
| <a id="ps-exc-22"></a>PS-EXC-22 | Static text of the notes master | dropped; the header, footer, date, slide number and slide image placeholders of a notes page are not written either ([PS-NOT-02](#ps-not-02)) |
| <a id="ps-exc-23"></a>PS-EXC-23 | OLE payloads such as embedded workbooks and documents | not read; a line names the object ([PS-OBJ-01](#ps-obj-01)) |
| <a id="ps-exc-24"></a>PS-EXC-24 | SmartArt drawing, layout, style and colour parts, the points that are not nodes, and the text of connections | not read. The text of the nodes of the data model is written ([PS-SMA-01](#ps-sma-01)); nodes past 1,024 are counted in a line ([PS-SMA-04](#ps-sma-04)) |
| <a id="ps-exc-25"></a>PS-EXC-25 | Equation formatting, and the fallback of an equation | not written: the LaTeX has no font, size, colour or alignment, and the run of text or picture in the `mc:Fallback` of an equation is never written ([PS-MTH-03](#ps-mth-03), [PS-TXT-09](#ps-txt-09)) |

## 12. Charts

A chart is a `p:graphicFrame` whose `a:graphicData` has the chart `uri` (`http://schemas.openxmlformats.org/drawingml/2006/chart`, or the Strict form). Its `c:chart` element names the chart part by a relationship id, and
PptSight reads the values that the part caches (`c:pt` in `c:strCache`, `c:numCache` and `c:multiLvlStrCache`), the series of scatter and bubble charts (`c:xVal`, `c:yVal`, `c:bubbleSize`) and the inline data of extended charts. It never reads the workbook that the chart links or embeds, and it never recomputes a value.
The chart part is read in full before PptSight writes any of it.

<a id="ps-cht-03"></a>**PS-CHT-03 Title and table.** After the alt text of the frame ([PS-IMG-08](#ps-img-08)), PptSight writes the title of the chart as a paragraph in bold, and then a table:

```markdown
**Sales**

| Region | 2023 | 2024 |
| --- | --- | --- |
| North | 1 | 3 |
| South | 2 | 4 |
```

- The title is the `c:title` that is a child of `c:chart`: its paragraphs with text, joined by a space. A title that only has a formula (`c:f`) writes its cached text. A chart without a title writes no title paragraph. The title of an axis is never the title of the chart.
- The first row is the header row. Its first cell is the title of the first category axis (`c:catAx`), and the other cells are the names of the series. With several category levels ([PS-CHT-08](#ps-cht-08)) the axis title heads the innermost level.
- Each series has a column, in the order of the part and across all plots of the chart. The first column holds the categories.
- Each other row is a category. Rows are written in index order ([PS-CHT-04](#ps-cht-04)). A row without any text is not written.
- A cell is cut after 256 bytes, at a code point. All cells of a chart share 256 KiB of text: a cell that does not fit is cut, and the cells after it are empty. Text is cleaned and escaped as in any table cell ([PS-TBL-04](#ps-tbl-04)).
- A chart with a title and no table writes the title only. A chart with neither writes nothing, and its alt text is written as for any other frame.
- Scatter and bubble series are written as a table of their own ([PS-CHT-07](#ps-cht-07)), and a category axis with several levels gives a column for each level ([PS-CHT-08](#ps-cht-08)). Numbers are written by their format code ([PS-CHT-09](#ps-cht-09)).
- Several frames that name one chart part write it once for each frame. Charts in a group and charts on a notes page are written as the frame is: the frame is read where the group or the notes page has it.

<a id="ps-cht-04"></a>**PS-CHT-04 Cached values by index.** A point belongs to the row that its `idx` names, so a gap in the indexes leaves a row empty and never moves a later value up. The rules:

- Only the first series that has category points gives the categories, and its points give the rows. The rows are the highest category index plus one.
- A point takes its place in its list when its `idx` is missing or is not an unsigned number. An `idx` of a number past 2,147,483,647 names a row past the cap. A second point with the same `idx` is ignored.
- A value whose index is past the last row that the categories name is not written. A row without any text is not written.
- A chart whose series have values but no categories gets its rows from the values ([PS-CHT-10](#ps-cht-10)).

<a id="ps-cht-01"></a>**PS-CHT-01 Chart series past the cap.** A chart whose cached data has more series than PptSight writes ([PS-LIM-01](#ps-lim-01)) is followed by one line that says how many were left out. The count is the number of series that the table does not show:

```
> **[PptSight: 16 more chart series not written]**
```

The line is a block of its own, set off by blank lines, as the damage notice is. The limit is 64 series. A chart at the limit has no line.

<a id="ps-cht-02"></a>**PS-CHT-02 Chart rows past the cap.** A chart whose categories name more rows than PptSight writes is followed by one line that says how many rows were left out, in the form of [PS-CHT-01](#ps-cht-01). The count is the number of category points whose index names a row past the 512th, so a point at a huge index counts once, not by its distance. The values of a chart without categories count the same way ([PS-CHT-10](#ps-cht-10)). The points of scatter series have a line of their own, `> **[PptSight: 3 more chart scatter rows not written]**` ([PS-CHT-07](#ps-cht-07)), so that a chart with both tables says which of them lost rows. The order of the lines is that of [PS-CHT-13](#ps-cht-13):

```
> **[PptSight: 2507 more chart rows not written]**
```

<a id="ps-cht-07"></a>**PS-CHT-07 Scatter and bubble series.** A series that has `c:xVal` and `c:yVal` (and for a bubble chart `c:bubbleSize`) is written in a table of its own, after the category table of the chart when it has one:

```markdown
| Series | x | y |
| --- | --- | --- |
| Plot A | 1.5 | 10 |
| Plot A | 2 | 20 |
| Plot B | 3 | 30 |
```

- The header cells are the English words `Series`, `x`, `y` and, when a series has size points, `size`. They are not text of the file.
- Each point is a row. The first cell is the name of its series (empty when the series has none). The points of x, y and size that have the same `idx` in a series are one row, and a point that is missing leaves its cell empty: nothing moves to another row.
- The series come in the order of the part, and the rows of a series come after the rows of the series before it. A row without any text is not written.
- The series cap, the row cap and the cell text limits are those of the category table ([PS-CHT-01](#ps-cht-01), [PS-CHT-02](#ps-cht-02)), with a rows line of its own that says `scatter rows` ([PS-CHT-13](#ps-cht-13)). The rows of all series share the cap of 512.
- The row of a point is its `idx`, counted from the first row of its series. A point whose row is past the 512th has no room, and the line counts the points of the first of its scatter parts that a series has. The rows that no point of x, y or size of a series reaches are closed up when the series ends, so a series with gaps in its indexes uses the rows of its points only, and one series with a sparse or huge index cannot take the rows of the series after it. A series with a point at idx 0 and one at idx 2,000,000,000 uses one row, and the second point is counted as left out.
- A series that also has categories or values is a category series, whatever the order of its parts, and its scatter parts are not read: the points of `c:xVal`, `c:yVal` and `c:bubbleSize` that come before `c:cat` or `c:val` are given back. The name of a series is kept in whatever place `c:tx` is, and a series past the cap of its table has no name.
- Numbers are written as in [PS-CHT-09](#ps-cht-09).

<a id="ps-cht-08"></a>**PS-CHT-08 Category levels.** A category axis that has several levels (`c:multiLvlStrRef` with a `c:lvl` for each level) gives one leading column for each level, the outermost first. The first `c:lvl` of the part is the innermost level:

```markdown
|  | Month | Sales |
| --- | --- | --- |
| Q1 | Jan | 1 |
| Q1 | Feb | 2 |
| Q2 | Apr | 4 |
```

- An outer value is written on each row from its `idx` up to the row before the next outer point of that level. An outer point that is there with an empty value ends the group before it: its rows have an empty cell.
- The header cell of the innermost level is the title of the category axis, as in [PS-CHT-03](#ps-cht-03). The header cells of the outer levels are empty.
- A row is written when the innermost level or a series has text in it. A row that only has an outer value is not.
- PptSight writes at most 8 levels. The levels past them are not written, and one line says how many, after the tables and the other count lines ([PS-CHT-13](#ps-cht-13)): `> **[PptSight: 1 more chart category levels not written]**`.
- Only the series that gives the categories ([PS-CHT-04](#ps-cht-04)) gives the levels.

<a id="ps-cht-09"></a>**PS-CHT-09 Number formats.** A number of a cache (`c:numCache`, `c:numLit`) is written by its format code. This holds for the values, and also for categories, x, y and size that are numbers. A cache of text (`c:strCache`, `c:multiLvlStrCache`) is never changed.
- The code is the `c:formatCode` of the cache. A `formatCode` attribute on a `c:pt` wins for that point. A cache without a code has the code `General`.
- `General` is the shortest text that reads back as the same double. An exponent from -10 to 20 is written out in digits (`6.98914497899174E-05` is `0.0000698914497899174`), and any other exponent stays as it is.
- Other codes that are applied: `0` and `0.0` with any number of zeros after the point (up to 15), `#,##0` and `#,##0.00` with any number of decimals, each with a `%` after the number, and each with quoted text before or after (`"$"#,##0.00`, `0.0" kg"`, `0%" of total"`). The code is the text that its entities spell, at most 128 bytes, and the text rules leave the code as it is: a code with a control character, a no-break space, a soft hyphen, a zero-width character, a byte order mark or invalid UTF-8 is not applied, also when a character reference spells it (`&#10;`). This holds for the `c:formatCode` element and for the `formatCode` attribute of a point.
- A value is rounded to 15 significant digits, and then half away from zero to the decimals. A percent format multiplies by 100 first. The minus sign comes first, before quoted text before the number. A value that rounds to zero has no sign. Groups have a comma and the point is a full stop, whatever the culture of the machine.
- Any other code (dates, exponents, sections, conditions, colours, `_` and `\` forms, a code in another language), a text that is no number, and a number past the range of the format keep the text of the file. A code over 128 bytes is such a code: a point whose own code is that long keeps its text, and does not take the code of the series.

<a id="ps-cht-10"></a>**PS-CHT-10 Series without categories.** A chart whose series have values but no category point has a row for each value index: the rows are the highest value index plus one, and the first column is empty. The first column is empty because PowerPoint's own numbering of such rows is not in the part. Values past the row cap are counted in the rows line ([PS-CHT-02](#ps-cht-02)) as the largest count of one series.

<a id="ps-cht-13"></a>**PS-CHT-13 Lines after a chart, and hidden series.** The series of a filtered list (`c15:filteredBarSeries`, `c15:filteredScatterSeries` and the like) are the series that PowerPoint hides from the chart. They are not written, and not read: no cell of the table holds their values. Each `c15:ser` in such a list is counted, and one line says how many:

```
> **[PptSight: 5 hidden chart series not written]**
```

A chart that has hidden series and nothing else writes its alt text and this line. The lines that follow a chart are blocks of their own, and each is written only when its count is not zero. Their order is fixed, and this is the only place that fixes it:

1. `N more chart series not written` ([PS-CHT-01](#ps-cht-01)).
2. `N more chart rows not written` ([PS-CHT-02](#ps-cht-02)), for the category table and for a chart without categories.
3. `N more chart scatter rows not written` ([PS-CHT-07](#ps-cht-07)), for the scatter table.
4. `N hidden chart series not written`.
5. `N more chart category levels not written` ([PS-CHT-08](#ps-cht-08)).

PS-CHT-11 is not assigned and stays unassigned: the ids jump from 10 to 12, and a new rule never takes the number.

<a id="ps-cht-05"></a>**PS-CHT-05 Chart that cannot be read.** A chart part that is damaged (it is not XML, it ends inside an element, it has a DOCTYPE declaration, or its zip entry cannot be inflated) writes no title and no table, because its cached values can be partial. The rest of the slide is complete, and the slide has the damage notice ([PS-ERR-02](#ps-err-02)). The chart parts and the diagram parts of one conversion share a budget of 64 MiB, charged by the size that the zip directory declares and at least 4 KiB for each frame. A chart that does not fit in what is left of the budget writes nothing, and the slide has the damage notice.
A relationship that is missing, external, not of the chart type, or that names no part writes nothing and gives no notice: the alt text of the frame stands, as for a picture whose part is missing. A chart part over the size, the inflate ratio or the nesting limits of a slide fails the conversion with `LimitExceeded` ([PS-LIM-01](#ps-lim-01)).

<a id="ps-cht-06"></a>**PS-CHT-06 Extended charts.** A chart of the extended types (the namespaces that end in `/chartex`: waterfall, funnel, box and whisker, histogram, sunburst, treemap and the like) is read as far as [PS-CHT-12](#ps-cht-12) says. When its data does not map onto the table, the frame writes its alt text and then one line:

```
> **[PptSight: extended chart not read]**
```

The line is written when the relationship is missing, external or of another kind, when the part is missing, when the part has no category or value data inline (the data is in the workbook), and when the part is damaged. A damaged part also gives the slide the damage notice ([PS-CHT-05](#ps-cht-05)).

PowerPoint stores such a chart in an `mc:AlternateContent` whose `mc:Fallback` holds a picture or a text such as "This chart isn't available". PptSight takes the `mc:Choice`, so the text of the fallback is never written, and it writes the picture of the fallback neither.

<a id="ps-cht-12"></a>**PS-CHT-12 Extended chart data.** An extended chart whose part has data inline (`cx:data` with `cx:strDim` and `cx:numDim`) writes its alt text, its title in bold and a table, as a chart does ([PS-CHT-03](#ps-cht-03)). No line is written.
- The title is the text of `cx:title/cx:tx`: `cx:txData/cx:v`, or the `a:t` of `cx:rich` with its paragraphs joined by a space. The sample text in `cx:txPr` is not the title.
- The first `cx:strDim` of the type `cat` gives the categories, one column for each `cx:lvl`, the outermost first. The first `cx:lvl` is the innermost. A `cx:pt` goes to the row of its `idx`.
- Each `cx:numDim` of the type `val` or `size` is a series and a column. Its name is the `cx:tx/cx:txData/cx:v` of the first `cx:series` whose `cx:dataId` names the data of the dimension. Dimensions of other types are not written.
- The `formatCode` of a `cx:lvl` of numbers applies as in [PS-CHT-09](#ps-cht-09). A level without a `formatCode` has the code `General`. The header cells of the category columns are empty, because the part has no axis title for them.
- The caps, the count lines and the cell limits are those of a chart ([PS-CHT-01](#ps-cht-01), [PS-CHT-02](#ps-cht-02), [PS-CHT-08](#ps-cht-08)). A chart with a title and no data writes the line of [PS-CHT-06](#ps-cht-06).

## 13. SmartArt diagrams

A SmartArt diagram is a `p:graphicFrame` whose `a:graphicData` has the diagram `uri` (`http://schemas.openxmlformats.org/drawingml/2006/diagram`, or the Strict form). Its `dgm:relIds` element names the data part of the diagram by the relationship id `r:dm`.
PptSight reads only that part, the data model. The part that PowerPoint draws from it (`dsp`), and the layout, style and colour parts, are never read ([PS-EXC-24](#ps-exc-24)): the data model holds the text of every node, and the drawing holds no text that the model lacks.
The data part is read in full before PptSight writes any of it.

<a id="ps-sma-01"></a>**PS-SMA-01 Nested list.** After the alt text of the frame ([PS-IMG-08](#ps-img-08)), PptSight writes the nodes of the diagram as a bullet list, one item for each node with text, in the order of the data model:

```markdown
- Plan
  - Build
  - Ship
- Review
```

- A node is a point (`dgm:pt`) without a `type` or with the type `node` or `asst` (assistant). The point of the type `doc` is the root of the tree and is not written. The points of the types `pres`, `parTrans` and `sibTrans` are not nodes and are not written, and neither is their text.
- A connection (`dgm:cxn`) without a `type`, or of the type `parOf`, makes its source (`srcId`) the parent of its destination (`destId`). Other connection types are ignored.
- A node comes before its children. The children of a node follow the `srcOrd` of their connections, lowest first; nodes with the same `srcOrd` follow the order of their points in the part. The roots are the children of the root point, ordered in the same way, and then the nodes that no connection places.
- The list level of a node is the number of written nodes above it. A node without text is not written, and its children stay at its level ([PS-SMA-02](#ps-sma-02)). The list is a list of its own: it is not joined to the list of another shape.

<a id="ps-sma-02"></a>**PS-SMA-02 Text of a node.** The text of a node is all text under the first `dgm:t` of its point. The text is cleaned and escaped as any other text ([PS-TXT-01](#ps-txt-01)) and has no formatting. The paragraphs of the text are joined by one space. A line break (`a:br`) inside a paragraph is one space too, and no space is added where the text before or after the break already has white space there. The text is cut after 1,024 bytes, at a code point. A node whose text is empty or only white space is not written, and when no node has text the frame writes nothing but its alt text. An equation in the text of a node is written as an inline span in its list item ([PS-MTH-01](#ps-mth-01), [PS-MTH-02](#ps-mth-02)). The equation counts in the 1,024 bytes by the size of its LaTeX, and an equation that the cut would split is not written.

<a id="ps-sma-03"></a>**PS-SMA-03 Malformed trees.** The data part comes from an untrusted file, and PptSight writes every node with text exactly once, whatever the connections say:

- A node keeps the first parent that a connection names. A later connection to the same node is ignored.
- A connection from a node to itself is ignored. A connection whose source is not a node (the root point, a point of another type, an id that no point has) makes its destination a root. A connection whose destination is not a node is ignored.
- A node of a cycle, which no root reaches, starts a tree of its own at its first node in the part, and the cycle is cut there.
- Several points with one `modelId` are all nodes. A connection names the first of them. A point without a `modelId`, or with one longer than 64 bytes, is a node that no connection names.

<a id="ps-sma-04"></a>**PS-SMA-04 Caps.** A diagram keeps its first 1,024 nodes (the points that can be nodes, in the order of the part, with or without text). The list is followed by one line that says how many nodes were left out, as a block of its own, in the form of [PS-CHT-01](#ps-cht-01):

```
> **[PptSight: 16 more SmartArt nodes not written]**
```

A diagram at the limit has no line. The list has nine levels ([PS-LST-04](#ps-lst-04)): a node that is deeper is written at the last level, so that no node is lost.

<a id="ps-sma-05"></a>**PS-SMA-05 Diagram that cannot be read.** A data part that is damaged (it is not XML, it ends inside an element, it has a DOCTYPE declaration, or its zip entry cannot be inflated) writes no list, because its connections can be partial. The rest of the slide is complete, and the slide has the damage notice ([PS-ERR-02](#ps-err-02)). The chart parts and the diagram parts of one conversion share one budget of 64 MiB, charged by the size that the zip directory declares and at least 4 KiB for each frame ([PS-CHT-05](#ps-cht-05)). A diagram that does not fit in what is left of the budget writes nothing, and the slide has the damage notice. A data part over the size, the inflate ratio or the nesting limits of a slide fails the conversion with `LimitExceeded` ([PS-LIM-01](#ps-lim-01)).

<a id="ps-sma-06"></a>**PS-SMA-06 Relationship and place.** A relationship that is missing, external, not of the type `diagramData`, or that names no part writes nothing and gives no notice: the alt text of the frame stands. Several frames that name one data part write it once for each frame. A diagram in a group, and one on a notes page, is written as the frame is. The alt text of the frame comes first, as a paragraph, and then the list.

## 14. Equations

An equation in PowerPoint is an `a14:m` element in an `a:p`. PowerPoint writes it in an `mc:AlternateContent` whose `mc:Choice` requires `a14` and whose `mc:Fallback` has a run of text or a picture. PptSight takes the choice and never writes the fallback ([PS-TXT-09](#ps-txt-09)). The OMML (Office Math Markup Language) of the equation is written as LaTeX by the same writer as in DocSight, so the LaTeX is the one of [MD-MTH-03](docsight-markdown.md#md-mth-03) to [MD-MTH-05](docsight-markdown.md#md-mth-05).

<a id="ps-mth-01"></a>**PS-MTH-01 Where an equation is read.** PptSight reads an `a14:m` in a paragraph of a text body of a shape, of a table cell, of a notes page, of a shape in a group at any depth, and of the text of a SmartArt node ([PS-SMA-02](#ps-sma-02)). Each `m:oMath` in the element is one equation, also inside an `m:oMathPara`, and the equations come in the order of the element. An `a14:m` outside a paragraph writes nothing. An equation of a hidden shape, a hidden slide that is not written and a table cell that a merge covers is not written, as the text of those is not ([PS-EXC-08](#ps-exc-08)). An equation that has no LaTeX (it has no run, or its runs are empty) writes nothing and does not split its paragraph. An equation ends an open link ([PS-TXT-06](#ps-txt-06)), and a link does not hold it.

<a id="ps-mth-02"></a>**PS-MTH-02 Inline and display.** An equation is written at its position as `$latex$`, the form of [MD-MTH-01](docsight-markdown.md#md-mth-01): the LaTeX is trimmed, line ends are spaces, a `$` is `\$`, a final backslash that escapes nothing is dropped, and a space stands between a digit and the span. A paragraph whose only content is one equation (white space around it does not count) writes it as a display block, the form of [MD-MTH-02](docsight-markdown.md#md-mth-02):

```markdown
$$
E=mc^{2}
$$
```

The block is a paragraph of its own. These are inline: an equation in a paragraph that has other text, a line break or a link; a paragraph with two or more equations, which are set off by one space (`$a$ $b$`), whether they come from one `a14:m` or from several; an equation in a list item, which stays a list item (`- $a$`); and an equation in a table cell ([MD-TBL-05](docsight-markdown.md#md-tbl-05)) and in the node of a SmartArt diagram. The paragraph is decided by its content alone: the `m:oMathPara` element does not make an equation a display block, because PowerPoint writes it for an equation that stands in a line of text too.

<a id="ps-mth-03"></a>**PS-MTH-03 Conversion.** The conversion is [MD-MTH-03](docsight-markdown.md#md-mth-03) and [MD-MTH-04](docsight-markdown.md#md-mth-04). The `a:rPr` in a math run holds the properties of the host run, and PowerPoint has no hidden text, so no run is dropped. The font, the size, the colour and the alignment of the equation (`m:oMathParaPr`) are not written ([PS-EXC-25](#ps-exc-25)).

<a id="ps-mth-04"></a>**PS-MTH-04 Equation limits.** The limits are those of [MD-MTH-06](docsight-markdown.md#md-mth-06): 16 KiB of conversion buffer, 64 levels of nested elements and 8 KiB of LaTeX for one equation. An equation that passes one of them is not LaTeX: it is the text of its runs, in document order, as text of the paragraph ([PS-TXT-01](#ps-txt-01)), and it is never a display block, so a list item that holds it stays a list item. The limit of 256 levels of nested elements of a part ([PS-LIM-01](#ps-lim-01)) applies as to every part.

<a id="ps-mth-05"></a>**PS-MTH-05 Unknown and damaged markup.** An unknown element of an equation gives the LaTeX of its children ([MD-MTH-05](docsight-markdown.md#md-mth-05)); an element of another namespace in it is read as an unknown one. An `a14:m` in an `mc:Fallback` that PptSight takes (the choice requires a namespace that it does not understand) is read as any other. An end tag that does not match is repaired as in any part ([PS-ERR-02](#ps-err-02)). A slide part that ends inside an equation keeps the equation as far as it was read, and the slide has the damage notice. Nothing in an equation makes the conversion fail but the limits of the part.

<a id="ps-mth-06"></a>**PS-MTH-06 Title with an equation.** A title placeholder that holds an `a14:m` is not the heading of its slide: the heading is `# Slide N` or the next title that has no equation ([PS-SLD-02](#ps-sld-02)), and the shape is written in its place with the rules above, so that its text and its equation stay together. The heading holds plain text only, and an equation has none.

## 15. Embedded objects

An embedded or linked object (OLE) is a `p:graphicFrame` whose `a:graphicData` holds a `p:oleObj`, also inside `mc:AlternateContent`. PowerPoint writes the choice of such a frame for the VML namespace, which PptSight does not understand, so the frame comes from the `mc:Fallback`. PptSight never reads the object or the part that its relationship names, and it writes the preview picture of the object ([PS-OBJ-02](#ps-obj-02)).
The line is PptSight's own statement, in the form of the damage notice, and it does not repeat text of the file, except the program identifier.

<a id="ps-obj-01"></a>**PS-OBJ-01 Embedded object line.** An embedded or linked object writes its alt text as a paragraph ([PS-EXC-14](#ps-exc-14)), and then one line that names its program identifier (`progId`), when it has one:

```
> **[PptSight: embedded object (Excel.Sheet.12) not read]**
```

Without a program identifier, the line is `> **[PptSight: embedded object not read]**`. The identifier is cleaned as text ([PS-TXT-01](#ps-txt-01)): a line end becomes a space and control characters are removed. `*`, `[`, `]`, `\`, `<`, `>`, `` ` `` and `&` are removed too, and the identifier is cut after 64 bytes at a code point.
- The payload of the object (an embedded workbook or document) and a linked file are never opened, and an external target is never followed. A relationship that is missing or damaged changes nothing.
- A hidden frame writes nothing. An object on a notes page writes its line in the notes ([PS-NOT-02](#ps-not-02)). Every object of a slide has its line.

<a id="ps-obj-02"></a>**PS-OBJ-02 Preview picture.** The `p:pic` that is a child of `p:oleObj` is written as an image after the line, by the rules of a picture ([PS-IMG-01](#ps-img-01)):

```markdown
> **[PptSight: embedded object (Origin.Graph) not read]**

![Graph of dose and response](ppt/media/image3.png)
```

- Only the first picture of the object is written. The source is the `r:embed` of its `a:blip`, else its `r:link`, with the base URL and the limits of [PS-IMG-03](#ps-img-03) and [PS-IMG-04](#ps-img-04).
- The alt text is that of the preview picture itself ([PS-IMG-02](#ps-img-02)), not the alt text of the frame, which is written before the line. A picture without alt text is `![](part)`.
- A hidden or decorative preview picture ([PS-IMG-07](#ps-img-07)), and one without a usable source, writes nothing.
- The picture is a link: PptSight does not open it, whatever its format (a metafile too).

## 16. Comments

A slide names its comments by a relationship of its own: the modern format of PowerPoint (`ppt/comments/modernComment_*.xml`, in the `p188` namespace, with the authors in `ppt/authors.xml`) or the legacy format (`ppt/comments/commentN.xml`, with the authors in `ppt/commentAuthors.xml`). The presentation names the authors parts.
Comments are read only with `IncludeComments = true`, which is `false` by default ([PS-EXC-09](#ps-exc-09)).

<a id="ps-cmt-01"></a>**PS-CMT-01 Comments section.** After the notes of a slide, PptSight writes its comments under a level-2 heading:

```markdown
# Slide 5: Quarterly revenue

## Notes

Speaker text.

## Comments

- Ann Lee: Is this the final figure?
  - Bo Berg: Yes, approved on Monday.
- Cy: Add the source.
```

- The heading is a unit of its own, written before the first comment. A slide whose comments have no text, or that has no comments, writes no heading. A slide that is not written (a skipped hidden slide, or one outside `Slides`) writes no comments, and its comments part is not read.
- A slide that names both a modern and a legacy comments part gets the modern one. PowerPoint keeps the legacy part beside the modern one for older readers, and both hold the same comments; no deck of the corpus has both. The legacy part is not read then.
- A relationship that is external, of another type, or that names no part writes nothing, and gives no notice. The body of a slide never writes a heading ([PS-SLD-01](#ps-sld-01)), so a line that starts with `## Comments` is the section. Every slide has at most one.
- The comments belong to their slide: they count in the slice of the slide ([PS-SLD-08](#ps-sld-08)), in the units of the slide ([PS-TRN-01](#ps-trn-01)) and in `LastCompleteSlide` ([PS-RES-01](#ps-res-01)). Each comment is one block, and so is the heading.

<a id="ps-cmt-02"></a>**PS-CMT-02 Items and threads.** A comment is a list item `- Author: text`, and a comment without an author name is `- text`. The name and the text are written as text of a paragraph: Markdown characters are escaped ([PS-TXT-01](#ps-txt-01)) and links are not made.
- A modern comment holds its replies, in the order of the file. A reply is an item one level down, under its comment. A comment with replies is followed by all of them before the next comment.
- A legacy reply names its parent by the author and the number of the comment (`p15:parentCm`). A reply goes one level down, under the comment at the end of its chain of parents. A parent that comes after its reply is found as well. A reply to a parent that is not in the part, and a chain that loops (a comment that is its own parent, or two that name each other), give top-level items: nothing is dropped and nothing repeats. The order is that of the file, thread by thread.
- The paragraphs of a modern comment, and its line breaks, are lines of one item, joined by a line break. A legacy comment is one text, and a line end in it is a space.
- A comment whose text is empty or white space writes no item, and its replies are written as they are.
- The order is the order of the file, not the creation time: the date of a comment can be missing, equal or wrong, and the file order is stable.

<a id="ps-cmt-03"></a>**PS-CMT-03 Limits of the comments of a slide.** A slide keeps at most 256 comments, replies included, and 256 KiB of text for all of them; the limits are in [the limits table](pptsight-converting.md#limits). The 45 corpus decks with comments have at most 7 comments on a slide (17 in a deck), a comment of at most 535 bytes, and at most 15 authors. A comment past a limit is not written, and a line after the list counts them:

```
> **[PptSight: 12 more comments not written]**
```

The count is the number of comments that were left out, replies included. The text of one comment is cut at 8 KiB at a code point, and `…` follows the cut text. The part is read to its end before the section is written, so the output depends on the file only.

<a id="ps-cmt-04"></a>**PS-CMT-04 Authors.** The author of a comment is found by its `authorId` in the authors part that the presentation names (`commentAuthors` for the legacy format, `authors` for the modern one). The name is cleaned as text, trimmed, and cut at 128 bytes at a code point. PptSight keeps at most 1,024 authors.
- A comment whose author is not in the part, whose part is missing, external or damaged, or whose author has no name, is written without a name. A damaged authors part keeps the names that were read before the damage, and gives no notice.
- When authors past the limit were left out, and a comment of the slide names an author that is not in the table, one line follows the list: `> **[PptSight: the authors past the first 1024 have no name]**`.

<a id="ps-cmt-05"></a>**PS-CMT-05 Comments part that cannot be read.** A comments part is damaged by the criteria of [PS-ERR-02](#ps-err-02), and it is damaged also when its root element is not `cmLst` of the namespace of its format. The comments that were read before the damage are written, and the slide has the damage notice after them (the notice of the slide, once; [PS-ERR-03](#ps-err-03)). A comment that the damage cuts is not written.
A comments part over the size, the inflate ratio or the nesting limits of a slide fails the conversion with `LimitExceeded` ([PS-LIM-01](#ps-lim-01)). Comments parts are read only with `IncludeComments = true`, so a damaged part is not seen with `false`.

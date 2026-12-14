# PptSight Markdown output contract

> **Status: draft.** PptSight writes the slide headings and the text of the shapes: paragraphs, lists, runs, line breaks,
> fields, links, superscript and subscript. The rules for tables, pictures and notes are planned and are not on this
> page yet. The rules below are implemented. A rule marked *planned* is not. Every rule can still change before the first release.

This page defines the Markdown that PptSight writes for a `.pptx`, `.pptm`, `.potx`, `.potm`, `.ppsx` or `.ppsm`
file. The variant never changes the output. Each rule has a permanent id (`PS-<area>-<nn>`). Tests and links refer to
the id, so PptSight never renumbers, renames or drops a rule. PptSight ids never reuse an `MD-*` id of
[DocSight](docsight-markdown.md), even when a rule matches.

For the API, see [Converting PowerPoint presentations](pptsight-converting.md).

## Terms

- A *slide number* is the 1-based position of a slide in the slide list of the presentation (`p:sldIdLst`). It is not the
  number that PowerPoint shows ([PS-SLD-04](#ps-sld-04)).
- A *unit* is the smallest piece of output that PptSight writes as a whole and never truncates inside: the heading of
  one slide with its flags comment, or one paragraph (a very long paragraph is written in pieces, and each piece is a unit).
- A *title placeholder* is a placeholder (`p:ph`) of the type `title` or `ctrTitle`.

## Id areas

| Area | Content |
|------|---------|
| `PS-DOC` | The document as a whole |
| `PS-SLD` | One slide: heading, flags, numbering, selection |
| `PS-ORD` | The order of the shapes of a slide |
| `PS-TXT` | The text of shapes: paragraphs, runs, breaks, fields, links, scripts |
| `PS-LST` | Lists: bullets, numbers, levels |
| `PS-TRN` | Truncation by `MaxOutputBytes` |
| `PS-LIM` | Size, depth and count limits |
| `PS-ERR` | Errors that stop a conversion |
| `PS-EXC` | Content that PptSight leaves out, changes, or writes only on request |

More areas, such as tables, pictures, notes and charts, are added with the rules that use them.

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
visible text. The rules:

- A placeholder has its own `type`. A placeholder without a `type` takes the type of the placeholder of its layout that has the
  same `idx`. A placeholder without an `idx` has `idx` 0. The `idx` value 4294967295 matches nothing. A layout that is missing or
  damaged leaves such a placeholder without a type, so it is not a title.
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
is *dangling*. A dangling slide has a number and a heading without a title, and it is not hidden and has no content. This is the only damage to a slide that PptSight
accepts in this version: a slide part that cannot be read stops the conversion with a typed error ([PS-ERR-01](#ps-err-01)).

*Slice property (planned for the final rule set, true now):* for a deck that converts in full, without truncation and
without `LimitExceeded`, the output of `Slides = n..n` is the bytes from the heading of slide n up to the byte before the
next written heading, without the blank line between them. For the last written slide it ends at the end of the output
without the final line end. Truncation and the inflate budget of the conversion ([PS-LIM-01](#ps-lim-01)) are the exceptions.

## 3. Order and text

<a id="ps-ord-01"></a>**PS-ORD-01 Order of the shapes.** The shapes of a slide are written in the order of the shape tree (z-order, back to front), with
the slide heading first. The shape that gave the heading is not written again in the body. Another title placeholder with text is
body text. This is the order in which the author stacked the shapes. It is *not* a visual reading order: a title that sits at the
bottom of the slide, or a text box that was added last and sits at the top, still comes in stacking order. A layout mode that
writes positions is planned for agents that need a visual order.

<a id="ps-txt-01"></a>**PS-TXT-01 Paragraphs and runs.** The text of a shape (`p:txBody`) is written paragraph by paragraph. The runs of a paragraph are
joined without a separator, and each paragraph is a Markdown paragraph, set off by a blank line. A paragraph with no text, and a shape with no
paragraph that has text, write nothing ([PS-EXC-07](#ps-exc-07)). Text in the shapes of a group is written where the group stands, at any depth up to the
group limit ([PS-LIM-01](#ps-lim-01)). A paragraph that does not fit the paragraph buffer is written in pieces that form one block.

<a id="ps-txt-02"></a>**PS-TXT-02 Escaping.** Text is escaped so that Markdown shows it as it is: it cannot start a heading, a list, a quote, a link, an emphasis
span, a code span or HTML. The rules are those of [MD-ESC-*](docsight-markdown.md), because both products use the same writer.
Entities are decoded, a no-break space is a space, a soft hyphen and zero-width characters are removed, control characters are removed, line ends in text are a
space, and bytes that are not valid UTF-8 become U+FFFD.

<a id="ps-txt-03"></a>**PS-TXT-03 Line breaks.** A line break (`a:br`) is a Markdown hard break (a backslash and a line end) when text follows it in the paragraph. A break at the
end of a paragraph writes nothing.

<a id="ps-txt-04"></a>**PS-TXT-04 Emphasis.** The direct properties of a run give the emphasis: `b` gives `**bold**`, `i` gives `*italic*`, and a `strike` that is not `noStrike`
gives `~~strike~~`. Only the properties that the run states count. Emphasis that comes from the layout, the master or the presentation defaults is planned (it would change about 0.5% of the runs of body placeholders).
White space at the edge of an emphasised run stays outside the markers.

<a id="ps-txt-05"></a>**PS-TXT-05 Fields.** A field (`a:fld`) writes its cached text. The exception is a slide-number field (`type="slidenum"`): it writes the number that
PowerPoint shows, which is the position of the slide plus `firstSlideNum` minus 1. The heading keeps the position ([PS-SLD-04](#ps-sld-04)).

<a id="ps-txt-06"></a>**PS-TXT-06 Links.** A run with a click link (`a:hlinkClick` in its run properties) that has an external relationship is written as `[text](url)`.
Runs in a row with the same link are one link. A link whose text is empty or only white space is not written, and neither is its destination. A link without a relationship, a link whose `r:id` is empty, a link with an unusable scheme (`javascript:`, `vbscript:`,
`data:`), and a link with any `ppaction` other than a slide jump write the text only. The destination is escaped as in [MD-LNK-02](docsight-markdown.md). The mouse-over
link (`a:hlinkMouseOver`) is ignored. Links on shapes are planned ([PS-EXC-18](#ps-exc-18)).

<a id="ps-txt-07"></a>**PS-TXT-07 Slide jumps.** A link with `action="ppaction://hlinksldjump"` whose relationship names a slide of the slide list is written as `[text](#slide-N)`, with the
slide number of [PS-SLD-04](#ps-sld-04). The output has no anchors: the link is a reference to a slide that a reader finds with `# Slide N`. A jump to a part that is no slide of the
list writes the text only.

<a id="ps-txt-08"></a>**PS-TXT-08 Superscript and subscript.** A run with a `baseline` above 0 is written between `<sup>` and `</sup>`, and one below 0 between `<sub>` and `</sub>`. Runs in a row with the
same baseline share one pair of tags. A tag never crosses a line break, a link boundary or the end of a paragraph. Emphasis markers stay inside the tags.

<a id="ps-txt-09"></a>**PS-TXT-09 Alternate content.** Inside `mc:AlternateContent`, PptSight reads the first `mc:Choice` whose `Requires` names only namespaces that it understands
(PresentationML, DrawingML, relationships, `a14`, `p14`), else the `mc:Fallback`, never both.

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

## 4. Truncation

<a id="ps-trn-01"></a>**PS-TRN-01 Truncation.** When the output would pass `MaxOutputBytes`, PptSight writes the units that fit, and a notice line:

```
> **[PptSight: output truncated at N bytes in slide S of T; continue from slide S]**
```

`N` is `MaxOutputBytes`, `T` is the number of slides in the presentation, and `S` is the number of the slide of the first unit that PptSight dropped. All three
are deck numbers ([PS-SLD-04](#ps-sld-04)), so a caller can continue with `Slides = SlideRange.From(S)`. A unit is never cut. The
output, including the notice, is not longer than the limit. If the notice does not fit, the output is empty. A document that fits
the limit exactly is not truncated. The result reports `IsTruncated`, the slides written, and the number of the last slide written
in full. A slide that is only a heading is complete.

## 5. Limits

<a id="ps-lim-01"></a>**PS-LIM-01 Limits.** A presentation that passes a limit fails with `PptSightErrorKind.LimitExceeded`. The limits
are sized for presentations, not for documents. See [the limits table](pptsight-converting.md#limits) for the values. The zip entry limit (4,096) is the practical ceiling for slides: a slide takes about 5.5 entries, so about 650 slides with notes fit. The slide limit (1,000) is separate.
A limit of the package or of the presentation part (zip entries, central directory, part size, slide count, tag size, nesting) fails the open.
The size of a part, its inflate ratio and the inflate budget are checked against the uncompressed size that the zip directory declares, before any byte is read, and the bytes that are inflated are checked again. The result of a limit therefore depends on the file, not on how much of a part a conversion reads. A limit of a slide (part size, nesting, group depth, inflate ratio) and the inflate budget of one conversion fail the conversion, and the output that was
completed before the failure stays. The limit of sections is not an error: slides in the later sections have no section.

## 6. Errors

<a id="ps-err-01"></a>**PS-ERR-01 Errors.** PptSight reports a file that it cannot read as a `PptSightException`:

| Kind | Cause |
|------|-------|
| `Encrypted` | The input is an Office compound file with an encrypted package. |
| `InvalidPackage` | The input is not a zip archive; the zip directory is damaged; the package has no presentation part; the root of the presentation part is not `p:presentation` in the PresentationML namespace (Transitional or Strict); the presentation part is damaged; or a slide part is damaged, has another root element, ends inside markup or with elements still open, has a DOCTYPE declaration, or has a deflate stream that cannot be read. PptSight reads a slide part to its end, so the error does not depend on where the title is. A hidden slide that `IncludeHiddenSlides = false` skips is not read past its root element. The heading search stops at the title, and the pass that writes the body reads the part to its end, so a part that is damaged after its title also stops the conversion. |
| `LimitExceeded` | [PS-LIM-01](#ps-lim-01). |
| `InternalError` | A defect in PptSight. |

The relationships of the presentation part must fit the relationship limits, else the open fails with `LimitExceeded`. The presentation part is found through the `officeDocument` relationship of the package, else at `ppt/presentation.xml`. PptSight does not read
`[Content_Types].xml`. The root element decides, so the six variants open alike. A damaged relationships part leaves the slides dangling
([PS-SLD-08](#ps-sld-08)); a damaged layout leaves its placeholders without a type ([PS-SLD-02](#ps-sld-02)).

## 7. Exclusions and policies

Nothing is dropped silently: every row names a default. Status: PS-EXC-02, PS-EXC-03, PS-EXC-04, PS-EXC-07 (for text shapes), PS-EXC-08 and PS-EXC-19 are implemented, for the heading and for the text of the body. All other rows are planned.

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

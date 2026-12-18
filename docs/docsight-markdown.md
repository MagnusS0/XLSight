# DocSight Markdown output contract

This page defines the Markdown that DocSight writes for a `.docx`, `.docm`, or `.dotx` file. Each rule has a
permanent id (`MD-<area>-<nn>`). Tests and links refer to the id, so DocSight never renumbers or renames a rule.
The output is GitHub-flavored Markdown (GFM). It also uses two syntaxes that GitHub renders and the GFM
specification does not define: `[^n]` footnotes and `$` / `$$` math.

You do not need this page to use DocSight. The [Summary](#summary) table is the overview of what DocSight writes for
each Word feature. The rule ids are for tests and bug reports: a test name carries the id of the rule it covers, and
a report can name the rule it disputes. For the API, see [Converting Word documents](docsight-converting.md).

## Terms

- A *block* is a heading, paragraph, list, table, quote, code block, or math block.
- A *run* is a span of text with one set of formatting (a `w:r` element).
- A *marker* is the prefix of a list item (`- `, `3. `, or `- iv. `).
- *Link text* is the visible text of a link.
- The *accepted view* of tracked changes keeps tracked insertions and drops the content of tracked deletions.
- The *main document part* (the *main part*) is the XML part of the package that holds the body of the document.
- The *paragraph buffer* is the memory in which DocSight holds one paragraph before it writes it.
- A *partner* of a delimiter character (`*`, `_`, `~`, `` ` ``, `$`, `[`) is a later delimiter run that could pair with
  it. DocSight escapes the character only when a partner exists ([MD-ESC-03](#md-esc-03)).
- The *table buffer* is the memory in which DocSight holds one table before it writes it.
  It holds at most 256 rows and 256 KiB.
- A *unit* is the smallest piece of output that DocSight writes as a whole and never truncates inside.
  [MD-DOC-06](#md-doc-06) lists the units.

## Summary

| Word content | Markdown | Rules |
|---|---|---|
| Heading styles, outline levels | `#` to `######` | [MD-BLK-01](#md-blk-01) to [MD-BLK-06](#md-blk-06) |
| Paragraphs and line breaks | Paragraphs, `\` plus a newline | [MD-BLK-07](#md-blk-07) to [MD-BLK-10](#md-blk-10) |
| Quote and code styles | `>` quotes, fenced code blocks | [MD-BLK-11](#md-blk-11), [MD-BLK-12](#md-blk-12) |
| Bold, italic, strikethrough | `**`, `*`, `~~` | [MD-INL-01](#md-inl-01) to [MD-INL-10](#md-inl-10) |
| Special characters in text | Backslash escapes | [MD-ESC-01](#md-esc-01) to [MD-ESC-08](#md-esc-08) |
| Hyperlinks, bookmarks, images | `[text](url)`, `<a id>` anchors, `![alt](part)` | [MD-LNK-01](#md-lnk-01) to [MD-LNK-07](#md-lnk-07) |
| Footnotes and endnotes | `[^n]` and definitions after the body | [MD-NOTE-01](#md-note-01) to [MD-NOTE-03](#md-note-03) |
| Comments, with `IncludeComments` | `<!-- comment N -->` markers and a list after the notes | [MD-NOTE-04](#md-note-04), [MD-NOTE-05](#md-note-05) |
| Numbered and bulleted lists | Nested lists | [MD-LST-01](#md-lst-01) to [MD-LST-14](#md-lst-14) |
| Tables | GFM pipe tables | [MD-TBL-01](#md-tbl-01) to [MD-TBL-09](#md-tbl-09) |
| Text boxes, drawings | The text, at the position of the drawing | [MD-SPC-01](#md-spc-01) |
| Content controls, check boxes | The text, a placeholder comment, a check box | [MD-SPC-02](#md-spc-02), [MD-SPC-03](#md-spc-03) |
| Tracked changes | The accepted view | [MD-SPC-04](#md-spc-04) |
| Fields, table of contents | The field result, internal links | [MD-SPC-05](#md-spc-05), [MD-SPC-07](#md-spc-07) |
| Charts, SmartArt diagrams | A table, a bullet list | [MD-SPC-08](#md-spc-08), [MD-SPC-09](#md-spc-09), [MD-SPC-13](#md-spc-13) to [MD-SPC-15](#md-spc-15) |
| Embedded objects | A one-line description | [MD-SPC-10](#md-spc-10) |
| Equations | LaTeX between `$` or `$$` | [MD-MTH-01](#md-mth-01) to [MD-MTH-06](#md-mth-06) |
| Hidden text; headers, footers and comments by default | Not written | [MD-DOC-05](#md-doc-05) |
| Headers and footers, with `IncludeHeadersAndFooters` | Blocks before and after the body, between comment lines | [MD-DOC-10](#md-doc-10) |
| Block order and addresses | Ordinals 0 to `BlockCount - 1` | [MD-ORD-01](#md-ord-01) to [MD-ORD-03](#md-ord-03) |
| `MaxOutputBytes` | Truncation and a notice | [MD-DOC-06](#md-doc-06) |
| Size, depth and count limits | `LimitExceeded` errors, dropped entries | [MD-LIM-01](#md-lim-01) to [MD-LIM-09](#md-lim-09) |

## 1. Document level

<a id="md-doc-01"></a>**MD-DOC-01 Block separation.** DocSight joins top-level blocks with exactly one blank line.
The output never contains two consecutive blank lines. The exception is a fenced code block, where DocSight keeps the
line content as it is.

<a id="md-doc-02"></a>**MD-DOC-02 Trailing newline.** A non-empty output ends with exactly one `\n`. An empty document
produces an empty string, with no newline.

<a id="md-doc-03"></a>**MD-DOC-03 Line endings and encoding.** The output uses `\n` line endings and UTF-8 without a byte
order mark.

<a id="md-doc-04"></a>**MD-DOC-04 Empty blocks.** A paragraph, heading, list, or table with no visible content produces
no output. The exception is a numbered paragraph with no text: it is a list item, and it keeps its marker
([MD-LST-10](#md-lst-10)).

Visible content is anything that DocSight writes other than white space and anchors: text, a check box, a note
reference, an image, an equation, or the destination that an empty link writes as its text ([MD-LNK-03](#md-lnk-03)).

<a id="md-doc-05"></a>**MD-DOC-05 Excluded parts and hidden text.** By default, DocSight does not write headers, footers or
comments. `IncludeHeadersAndFooters` adds the headers and footers ([MD-DOC-10](#md-doc-10)), and `IncludeComments` adds
the comments ([MD-NOTE-04](#md-note-04), [MD-NOTE-05](#md-note-05)). DocSight never writes document properties.

- DocSight drops text that has `w:vanish`, set directly or from a style. Word does not display this hidden text, and
  hidden text can carry instructions that a person never sees but an AI agent reads.
- DocSight still reads field characters and field instructions in hidden runs, so the field state stays correct.
- DocSight drops a hidden run inside a field result like any other hidden run.
- A hyperlink whose text is all hidden writes nothing. DocSight does not write its destination in place of the text
  ([MD-LNK-03](#md-lnk-03)).

<a id="md-doc-06"></a>**MD-DOC-06 Truncation.** When the output reaches `MaxOutputBytes` (see
[Converting Word documents](docsight-converting.md)), DocSight truncates it after the last complete unit that fits, and then
writes a notice. A *unit* is the smallest piece of output that DocSight writes as a whole and never truncates.
The units are:

- A top-level block. This includes a code block, a table that fits the table buffer, and a block quote of one paragraph.
- One paragraph of a block quote with more than one paragraph ([MD-BLK-11](#md-blk-11)). The unit includes the `> `
  prefixes of the paragraph and the `>` separator line before it.
- One list item, without its nested items. Each nested item is a unit of its own.
- The header row and the delimiter row of a table that is larger than the table buffer, together as one unit. After
  them, each row of that table is a unit ([MD-LIM-03](#md-lim-03)).
- The buffered cells of a single row that is larger than the table buffer, as one unit. The unit holds the start of the
  row, the buffered cells, and the text of the open cell so far.
- One flattened block of one cell, when a single row is larger than the table buffer. The unit also holds the start of
  the row, the closing ` |` of the cell before it, and the opening space of the cell. DocSight joins the block to the
  previous block of the same cell with `<br>` ([MD-LIM-03](#md-lim-03)).
- One part of a code block that is larger than the paragraph buffer ([MD-BLK-12](#md-blk-12)). A part is one of these:
  the opening fence with the content held so far, the content that arrives with one piece of a paragraph, or the closing
  fence. A code block that fits the paragraph buffer is one unit.
- One piece of link text, when a single link is larger than the paragraph buffer. DocSight writes the piece as a
  complete link, `[piece](destination)`, and the next piece opens the same destination again
  ([MD-LIM-02](#md-lim-02)).
- One piece of a single run that is larger than the paragraph buffer. The piece ends at the last white space in the run,
  or at a code point boundary if the run has no white space ([MD-LIM-02](#md-lim-02)).
- One other piece of a paragraph that is larger than the paragraph buffer. Such a piece ends only at a run boundary
  outside link text, with all emphasis markers closed ([MD-LIM-02](#md-lim-02)).
- One block of a footnote or endnote definition, together with its `[^n]: ` prefix or the four-space indent of each
  line ([MD-NOTE-03](#md-note-03)). Truncation never separates a prefix from its text.
- One block of a comment item, together with its `- Comment N (Author): ` prefix or the indent of each line
  ([MD-NOTE-05](#md-note-05)).
- One wrapper line or comment marker line: `<!-- header -->`, `<!-- /header -->`, `<!-- footer -->`, `<!-- /footer -->`,
  `<!-- comments -->` or `<!-- /comments -->` ([MD-DOC-10](#md-doc-10), [MD-NOTE-05](#md-note-05)).

Truncation can therefore fall between two list items, two paragraphs of a quote, two rows or cell blocks of a large
table, two pieces of a large paragraph, two note definitions, or two blocks of one note definition.

Before DocSight writes a unit that another unit follows, it checks that these all fit: the unit, the text that closes
every open construct, a blank line, and the notice. The last unit of the document must fit only itself. A document that
fits `MaxOutputBytes` is therefore never truncated.

When DocSight truncates the output, or stops on a `LimitExceeded` error ([MD-LIM-05](#md-lim-05)), it first closes every
open construct:

- the emphasis markers;
- the `](destination)` of an open link;
- the closing fence of a fenced code block, inside the note definition when the code block is in one;
- the closing ` |` of an open table cell and row.

The output before the notice is therefore valid Markdown. DocSight then writes a blank line and this notice as the final
block:

```markdown
> **[DocSight: output truncated at 1048576 bytes]**
```

The total output, notice included, never exceeds `MaxOutputBytes`. If even the notice does not fit, the output is
empty.

DocSight writes the note definitions after the body ([MD-NOTE-03](#md-note-03)). Truncation in the body therefore drops
every definition. Truncation between definitions drops the definitions that come after it. The definitions that
DocSight writes are complete units, in the order of the full output.

- A truncated output with the notice can contain a `[^n]` reference without a definition.
- An output without the notice never contains a reference without a definition.

DocSight reserves no space for the definitions, because a reserve would truncate a body that fits.

The header, footer and comment blocks ([MD-DOC-10](#md-doc-10), [MD-NOTE-05](#md-note-05)) count toward
`MaxOutputBytes` like the body. A truncation inside one of these blocks leaves its closing line out, so the output ends
with the last complete unit and the notice. A truncation in the header block writes no body.

<a id="md-doc-07"></a>**MD-DOC-07 Strict namespaces.** DocSight reads ISO Strict and Transitional markup alike. The same
content produces the same output.

<a id="md-doc-08"></a>**MD-DOC-08 Duplicate part names.** When the package has two zip entries with the same part name,
DocSight reads the first entry in the zip directory.

<a id="md-doc-09"></a>**MD-DOC-09 One document body.** The schema allows one `w:body` in a `w:document`. When the main
document part has more than one, DocSight reads the first `w:body` and ignores all content of the others.

<a id="md-doc-10"></a>**MD-DOC-10 Headers and footers.** With `IncludeHeadersAndFooters`, DocSight writes the text of
the header and footer parts. Each header goes before the body and each footer after it:

```markdown
<!-- header -->

Contoso Ltd. | Annual report

<!-- /header -->

Body text.

<!-- footer -->

Page 3 of 9

<!-- /footer -->
```

- The order of the output is: headers, the body, footers, footnote and endnote definitions ([MD-NOTE-03](#md-note-03)),
  the comment list ([MD-NOTE-05](#md-note-05)).
- A section names its header and footer parts in its `w:sectPr`, which comes at the end of the section. DocSight writes
  the headers before the body, so it does not use the section properties. It reads every header part that the
  relationships of the main document part name, in the order of the relationships, and then every footer part in the
  same way. A part that two relationships name is read once.
- So DocSight writes the default, first-page and even-page headers of every section, in the order of the relationships.
  It writes no section or type label.
- DocSight writes a part only when it shows something that no earlier header part shows (for a header) or no earlier
  footer part shows (for a footer). It compares the shown text with all white space left out. An image counts only by its alt text, and
  DocSight does not compare link targets. It also compares the other items that write something: check boxes and
  equations by their content, footnote, endnote and comment references by their kind and id, and charts and
  diagrams by the name of the part that holds them. A reference counts only when it writes a marker, so a reference to a
  note that does not exist is not content. So text that repeats across
  sections is written once. A part that shows nothing is left out, with its wrapper lines.
- DocSight reads a header or footer part with the same rules as the body. A field writes its cached result, as in the
  body ([MD-SPC-05](#md-spc-05)), so a `PAGE` field writes the page number that Word last stored. Tables, images, text
  boxes, lists, charts and links follow their body rules. A list starts from the list counters of the body as they
  stand when DocSight reads the part ([MD-LST-02](#md-lst-02)): a header comes before the body, and a footer after it.
  DocSight then sets the counters back, so a header or footer does not change the numbers of the body or the notes.
- A note reference in a header gets its number when DocSight writes the header, so before every reference in the body
  ([MD-NOTE-01](#md-note-01)).
- A header or footer part that is missing, or that is not well-formed XML, is left out. A part above the limits of an
  auxiliary part fails the conversion with a `LimitExceeded` error ([MD-LIM-05](#md-lim-05)). The headers and footers
  together have the budget of [MD-LIM-09](#md-lim-09).
- Each block in a header or footer counts as a block ([MD-ORD-02](#md-ord-02)). The wrapper lines do not.
- When the output reaches `MaxOutputBytes` inside a header or footer, the closing line is not written
  ([MD-DOC-06](#md-doc-06)).

## 2. Blocks

### Headings

<a id="md-blk-01"></a>**MD-BLK-01 Heading level source.** DocSight takes the heading level from the paragraph style. It
walks the `basedOn` chain from the paragraph style to its base styles, and the first style that gives a result wins:

1. A style `w:name` equal to `heading N` (case-insensitive, N = 1..9) gives level N. `title` gives level 1.
2. Otherwise, the `outlineLvl` 0..8 of the style gives that value + 1. `outlineLvl` 9 means body text and stops the
   inheritance.

Other conditions:

- A direct `outlineLvl` on the paragraph overrides the style result.
- A paragraph in a built-in `heading N` style (step 1) ignores a direct `outlineLvl`, as Word does.
- DocSight matches the style *name*, not the style id.
- A paragraph without `w:pStyle` uses the default paragraph style ([MD-BLK-13](#md-blk-13)).

**Table of contents entries.** A paragraph in a built-in table of contents entry style is never a heading. DocSight
writes it as an ordinary paragraph.

- This holds whatever outline level the style inherits or sets, and whatever direct `outlineLvl` the paragraph has.
- A built-in entry style has the style *name* `toc 1` to `toc 9`, compared case-insensitively. The style id does not
  matter, because ids are localized and renamed.
- The rule covers only the paragraph's own style. A style that is *based on* `toc 1` and has another name follows the
  normal chain rules.
- `TOC Heading` is not an entry style and follows the normal chain rules. It is body text when it sets `outlineLvl` 9,
  as the `TOC Heading` style of Word does. It is a heading when it only inherits an outline level.

Why: LibreOffice writes `toc 1` based on a custom `Heading 11` style with `outlineLvl` 0, so without this rule every
entry would repeat a real heading.

<a id="md-blk-02"></a>**MD-BLK-02 Level clamping.** Levels above 6 render as level 6. DocSight does not renumber levels
to close gaps: `Heading 1` followed by `Heading 3` renders `#` then `###`.

<a id="md-blk-03"></a>**MD-BLK-03 Heading text.** A heading renders on one line as `#`×level, one space, and the inline
content. A line break inside a heading becomes a space.

- DocSight drops the emphasis (bold, italic, strikethrough) that the heading style supplies.
- DocSight keeps the emphasis that a run adds beyond the style.
- Links and other inline content stay.

```markdown
# Title
# **Notice**          (direct bold on a style that is not bold)
```

If a heading paragraph contains a text box, the heading goes to the first block of the paragraph
([MD-SPC-01](#md-spc-01)):

- If the box comes first, the blocks of the box come first. The heading follows, with the text after the box.
- Later text becomes ordinary paragraphs.
- The drawing blocks keep their source order.

<a id="md-blk-04"></a>**MD-BLK-04 Numbered headings.** If a heading paragraph has automatic numbering with an ordered
format, DocSight writes the number label and one space before the text. The counter advances as for any list
([MD-LST-02](#md-lst-02)).

- A heading with bullet numbering gets no label.
- The label is the full number text of the level, without control characters: `3.` for the default marker, and `1.2`
  or `iv)` for a composite or non-decimal level ([MD-LST-04](#md-lst-04)).
- The label is plain text inside the heading. A heading in a table cell therefore has the label inside the bold text
  ([MD-TBL-05](#md-tbl-05)).
- The label goes before the first thing that the heading writes, whatever its kind: text, a check box, an image, an
  equation, a link, or a note reference. Before a link, the label goes outside the link text: `# 1. [Intro](url)`,
  and `# 1. [x] Done` for a check box. An anchor of a bookmark that comes before the first written item stays before the
  label. An anchor of a bookmark inside the first link follows the label, because it goes directly before the link
  ([MD-LNK-04](#md-lnk-04)).
- A heading with no output writes no label, but it still advances the counter. A check box or an empty link that writes
  its destination ([MD-LNK-03](#md-lnk-03)) is output. A link whose text was hidden or deleted is not.
- A heading that follows paragraphs with deleted marks ([MD-SPC-04](#md-spc-04)) writes no label. The same holds for a
  paragraph with a deleted mark that no paragraph follows. Both still advance the counter.

```markdown
## 2.1 Scope
```

<a id="md-blk-05"></a>**MD-BLK-05 Title and subtitle.** The `Title` style renders as `#` ([MD-BLK-01](#md-blk-01)).
DocSight does not demote it when `Heading 1` also occurs. `Subtitle` is a normal paragraph. DocSight does not read
`docProps/core.xml` for a title.

<a id="md-blk-06"></a>**MD-BLK-06 No heading anchors.** A heading has no anchor of its own, and the GitHub slug of a
heading is never a link target. A bookmark inside a heading writes its anchor in the heading text like any other
bookmark ([MD-LNK-04](#md-lnk-04)).

### Paragraphs and breaks

<a id="md-blk-07"></a>**MD-BLK-07 Paragraph.** One `w:p` renders as one paragraph block.

- DocSight removes leading white space from each output line.
- DocSight removes trailing white space, unless the line ends in a hard break.
- Leading white space never creates an indented code block.

<a id="md-blk-08"></a>**MD-BLK-08 Hard break.** `w:br` without a type, `w:br type="textWrapping"`, and `w:cr` render as
a backslash plus `\n`.

- Line trimming keeps the backslash.
- DocSight drops a break at the start or end of a paragraph.
- Consecutive breaks collapse to one, so the paragraph stays one block.
- In headings the break is a space. In table cells it is `<br>` ([MD-TBL-06](#md-tbl-06)).

```markdown
Line one\
line two
```

<a id="md-blk-09"></a>**MD-BLK-09 Page, column, and section breaks.** `w:br type="page"`, `w:br type="column"`,
`w:lastRenderedPageBreak`, and `w:sectPr` produce no output, because they are layout, not line breaks. DocSight does not
write `---` for them. If a page break is between two words in one paragraph, one space separates the words.

<a id="md-blk-10"></a>**MD-BLK-10 Horizontal rule.** DocSight does not write `---` for `.docx` input. A paragraph border
is not a rule.

<a id="md-blk-11"></a>**MD-BLK-11 Block quote.** A paragraph is a quote paragraph when its style name, or the name of a
style in its `basedOn` chain, is `quote`, `intense quote`, `block text`, or `quotations`. The comparison is
case-insensitive and ignores white space at the start and end of the name.

DocSight decides the kind of a paragraph in this order: a heading ([MD-BLK-01](#md-blk-01)), then a list item
([MD-LST-01](#md-lst-01)), then a quote or code style. A numbered quote paragraph is therefore a list item, and a quote
style that carries a heading level is a heading.

Adjacent quote paragraphs form one block quote. It is one block in the count of [MD-ORD-02](#md-ord-02).

- The first paragraph starts the block, after a blank line.
- Each later paragraph of the same quote starts with the line `>` and has no blank line before it.
- Each output line starts with `> `. This includes the lines after a hard break: `\` at the end of the line, then `> `.
  DocSight therefore escapes the text of a paragraph as the start of a line ([MD-ESC-03](#md-esc-03)).

```markdown
> first paragraph
>
> second paragraph\
> after a break
```

A quote ends at:

- a paragraph of any other kind, **also one that writes nothing** (an empty paragraph, or one of white space only);
- a table;
- the start and the end of a text box ([MD-SPC-01](#md-spc-01)), a note ([MD-NOTE-03](#md-note-03)), and a layout
  container;
- the end of the document.

A quote does not end at:

- a quote paragraph that writes nothing;
- the start or end of a block-level content control (`w:sdt`) or a block-level `w:customXml`;
- a text box that writes nothing.

A text box in a quote paragraph splits the paragraph. The text before the box is a quote paragraph, and the quote ends.
The blocks of the box follow, and the text after the box starts a new quote.

The quote prefix and the note definition prefix are independent. DocSight writes `> ` as part of the quote, and then
adds `[^n]: ` or the four-space indent in front of it ([MD-NOTE-03](#md-note-03)). A quote in a note is `[^1]: > a`,
then `    >` and `    > b`.

A table cell flattens a quote to plain text ([MD-TBL-05](#md-tbl-05)). A layout container writes its quotes as the
body does ([MD-TBL-08](#md-tbl-08)).

<a id="md-blk-12"></a>**MD-BLK-12 Code block.** A paragraph is a code paragraph when its style name, or the name of a
style in its `basedOn` chain, is `source code`, `preformatted text`, or `html preformatted` (case-insensitive).
DocSight decides the kind of a paragraph as in [MD-BLK-11](#md-blk-11): a heading, then a list item, then a quote or
code style. DocSight writes adjacent code paragraphs as one fenced block, always fenced, with no language tag and no
escaping inside it.

**Content.** The content is the plain text of the runs.

- Each paragraph is a line. `w:br` and `w:cr` are line ends inside it.
- DocSight joins the paragraphs with a line end. It drops the blank paragraphs at the start and at the end, and the
  line ends at the very end. A paragraph that holds only white space is blank. Blank paragraphs inside the block stay.
- The leading spaces of a line stay.
- DocSight drops emphasis and link destinations, and keeps link text.
- An image is its alt text.
- A check box is `[x]` or `[ ]`, with no space after it.
- DocSight drops an anchor ([MD-LNK-04](#md-lnk-04)).
- DocSight does not write a note reference. It still reads, numbers, and writes the note as everywhere else, so the
  note definition has no reference in the body ([MD-NOTE-01](#md-note-01)).
- A `w:tab` or `w:ptab` is a TAB (see [MD-INL-07](#md-inl-07)). DocSight records up to 256 tab positions in a
  paragraph. A tab beyond that limit stays a space.
- In a chain of paragraphs with deleted marks ([MD-SPC-04](#md-spc-04)), the paragraph whose mark stays sets the rules.
  If that paragraph is code, tabs are TABs and DocSight writes no note references. If it is not code, tabs are spaces
  and DocSight writes the note references.
- To decide whether a paragraph is blank, DocSight holds its white space up to 4,096 bytes. DocSight writes a longer
  run of white space as it is.

**The fence.** DocSight holds the content up to the size of the paragraph buffer. A block that fits is one unit of
[MD-DOC-06](#md-doc-06): the fence, the lines, and the fence. The fence is a run of backticks, longer than the longest
backtick run in the content and at least three long.

DocSight writes a block that does not fit as the content arrives (*streamed*). It is still one block in the count of
[MD-ORD-02](#md-ord-02):

1. The opening fence is backticks. Its length is the longest backtick run in the first held bytes plus one, at least
   three and at most 64.
2. A line closes a fence of character `c` and length `n` when it has at most three spaces of indent, then a run of `c`
   of at least `n`, then only spaces and tabs up to the line end (CommonMark, fenced code blocks). Inside a note
   definition, DocSight counts the indent after the four spaces that the definition adds ([MD-NOTE-03](#md-note-03)).
3. DocSight checks the start of every line before it writes the line. It skips up to three spaces and counts a leading
   run of `c`. When the count reaches `n`, the line can close the fence, whatever follows the run. DocSight then closes
   the block and opens a new one with the other character (backtick or tilde) and length three, with a blank line
   between the two. That line starts with the old character, so it cannot close the new fence. The two parts are one
   block in the count of [MD-ORD-02](#md-ord-02) and two fenced blocks for a Markdown parser.
4. DocSight holds the start of a line until it can decide it, at most 67 bytes, across the pieces of a paragraph and
   across paragraphs. A unit therefore never ends inside an undecided line start. The output depends on the text
   alone, not on where the pieces end or on how DocSight read the input.
5. When DocSight truncates the output inside a streamed block, it closes the fence ([MD-DOC-06](#md-doc-06)). The
   closing fence has a line end before it when the last unit did not end its line, and it has the indent of the open
   note definition. DocSight counts this closing fence when it checks that a unit fits.

Code blocks in other places:

- A code block in a table cell is one code span ([MD-TBL-05](#md-tbl-05)).
- In a layout container ([MD-TBL-08](#md-tbl-08)) and in a text box, the block is a block of the body.
- In a note definition, DocSight writes `[^n]: ` before the opening fence and four spaces before each later line that
  is not blank.
- A code block after a list needs no separator, because the fence is at column 0 after a blank line.
- A code paragraph with numbering is a list item, and its text is the text of the item.

<a id="md-blk-13"></a>**MD-BLK-13 Default paragraph style.** A paragraph with no `w:pStyle` has the default paragraph
style: the `w:style` with `w:type="paragraph"` and `w:default="1"`. If several styles claim to be the default, the
first in the file wins. DocSight applies the default styles because Word does.

Everything that depends on the paragraph style then uses this style and its `basedOn` chain:

- heading level ([MD-BLK-01](#md-blk-01));
- block quote and code detection ([MD-BLK-11](#md-blk-11), [MD-BLK-12](#md-blk-12));
- toggle properties ([MD-INL-01](#md-inl-01));
- hidden text ([MD-DOC-05](#md-doc-05));
- numbering from the style ([MD-LST-13](#md-lst-13)).

A document with no default paragraph style behaves as if the paragraph had no style.

In the same way, a run with no `w:rStyle` has the default character style (`w:type="character"` and
`w:default="1"`), and its toggle properties apply to the run.

## 3. Inline content

### Run formatting

<a id="md-inl-01"></a>**MD-INL-01 Emphasis markers.** DocSight writes bold as `**`, italic as `*`, and strikethrough
as `~~`.
- `w:strike` and `w:dstrike` both give strikethrough.
- A run with several styles nests the markers in the order strike, bold, italic, from the outside.
- Underline, color, highlight, superscript, subscript, capitalization, and font produce no marker.
- DocSight ignores the complex-script toggles `w:bCs` and `w:iCs`.
- Toggle properties combine by XOR across the paragraph style chain, the character style chain, and
  `docDefaults`, as in Word. Direct formatting is absolute.

```markdown
~~**old**~~  ***bold italic***
```

<a id="md-inl-02"></a>**MD-INL-02 Inline code.** Removed. DocSight does not create inline code spans from run
formatting, character styles, or fonts. Code appears only as a code block ([MD-BLK-12](#md-blk-12)) or inside a
table cell ([MD-TBL-05](#md-tbl-05)).

<a id="md-inl-03"></a>**MD-INL-03 Run merging.** DocSight merges adjacent runs with identical styling into one span
before it writes markers.
- DocSight drops empty runs.
- DocSight removes the styling of a run that contains only white space.
- Styled runs that only white space separates join again: `**a** **b**` becomes `**a b**`.

Two adjacent styled runs that touch and differ in style share their outer markers:
- The outer markers are the leading markers of the first run, in the order of [MD-INL-01](#md-inl-01), that the
  second run also has.
- DocSight keeps the outer markers open across the join. It closes and opens only the other markers.
- Bold italic followed by bold is `***A*B**`, not `***A*****B**`. No parser pairs a sequence of five stars.
- Runs that share no outer marker close and open again: `**A***B*`.

<a id="md-inl-04"></a>**MD-INL-04 Edge whitespace.** DocSight moves the leading and trailing white space of a styled
run outside the markers, because `**bold **` is not valid emphasis.

```markdown
Word **bold** next      (not: Word **bold **next)
```

<a id="md-inl-05"></a>**MD-INL-05 Heading and link context.** Emphasis rules apply inside link text and table cells.
Delimiters never span a link boundary: `[**a**](u)` is valid, and DocSight does not produce `**[a](u)**`.

<a id="md-inl-10"></a>**MD-INL-10 Flanking.** A marker makes emphasis only when it flanks (CommonMark, *Emphasis and
strong emphasis*):
- An opening marker needs a character after it that is not white space. When that character is punctuation, the
  character before the marker must be white space or punctuation.
- A closing marker needs the same, mirrored.

DocSight tests this on the bytes that it writes, on both sides of every sequence of markers, and repairs the runs that
fail. DocSight never writes an HTML tag for emphasis.

**The test.**
- A *delimiter run* is a sequence of touching markers of one character. The closing markers of one run and the
  opening markers of the next run form one delimiter run (`***` in `**a***b*`). A `*` next to `~~` gives two
  delimiter runs.
- The neighbour of a delimiter run is the character that DocSight writes there. Markup that DocSight writes counts as
  it is:
  - an anchor ([MD-LNK-04](#md-lnk-04)), `<br>`, a check box `[x]`, and a note reference `[^n]` are punctuation;
  - the `\` of a hard break is punctuation;
  - the start and the end of a line are white space.
- A neighbour in the previous or the next piece of a long paragraph ([MD-LIM-02](#md-lim-02)) is not visible to
  DocSight. It counts as a letter, except at the start of a line.
- After the test, DocSight pairs the markers with the CommonMark delimiter algorithm ("process emphasis", with the
  rule of three and `openers_bottom`). The time is linear in the number of delimiter runs, and the test is exact at
  any count.
- The markers of each run must pair into the elements that DocSight wrote for that run. A run whose markers do not
  pair as written fails only its own markers.
- When DocSight writes a paragraph in pieces ([MD-LIM-02](#md-lim-02)), a delimiter run can start a piece with the
  same character that ended the previous piece. The two touch and form one longer delimiter run that pairs with
  neither, so those markers fail too.

**Four readings of punctuation.** Renderers differ on which characters are punctuation:
- markdown-it and CommonMark 0.31 count ASCII punctuation, the Unicode punctuation categories P, and the Unicode
  symbol categories S (definition PS).
- cmark-gfm, as GitHub runs it, counts ASCII punctuation and P only (definition P). A marker next to `€`, `©` or `→`
  flanks there as if it were next to a letter: `x**€**y` is strong in cmark-gfm and plain in markdown-it.
- cmark-gfm reads `~` as an ordinary character in most places (`a *E.*~x` does not close), and as punctuation in
  other places. It reads `~` as punctuation when a backslash escapes it.

A delimiter run must therefore pass under each of these combinations:
- P with `~` ordinary;
- P with `~` punctuation;
- PS with `~` punctuation;
- PS with `~` ordinary.

It must also pair under both forms of the rule of three that renderers use: with the lengths of the delimiter runs
as scanned, and with the lengths that remain.

DocSight never uses a `~~` delimiter run with punctuation on both sides, because cmark-gfm does not pair it next to
the markers of other emphasis (`*a~~b.~~*c`). GitHub also pairs a single `~`. DocSight writes no single `~` marker,
and it escapes a literal `~` that could pair ([MD-ESC-03](#md-esc-03)).

**Repairs.** DocSight repairs a failing delimiter run through the run that owns the failing marker. It tries the
repairs one at a time, in this order, and writes the paragraph again after each:
1. **Move punctuation out.** When the run starts with a punctuation character, that character and the white space
   after it move before the opening markers. When the run ends with a punctuation character, that character and the
   white space before it move after the closing markers ([MD-INL-04](#md-inl-04)). Examples:
   - `x`, then bold `(bar)`, then `baz` is `x(**bar**)baz`.
   - Bold `Note:`, then `Text` is `**Note**:Text`.
   - Bold `Students ... Forms (`, then italic `Exhibit K)` is `**Students ... Forms** (*Exhibit K)*`. It is not
     `**Students ... Forms (***Exhibit K)*`, where the three stars close nothing.
   - The Arabic `**أولاً:**الوحدة` is `**أولاً**:الوحدة`.
2. **A struck run keeps only the strike.** A run with strike and bold or italic loses the bold and the italic. It
   keeps the strike, which carries the meaning of removed text: `provide~~**s**~~ that` is `provide~~s~~ that`, and
   `2007,~~**and**~~2008` is `2007,~~and~~2008`.
3. **The run loses all its emphasis.** A run that is only punctuation, and any run that no other repair fixes, is
   plain text. The text `3`, bold `:`, ` 22` is `3: 22`. `Pr(`, bold `>`, italic `F`, `)` is `Pr(>*F*)`. A run
   whose characters have all moved out of the markers is plain text too, and DocSight writes it as text next to
   its neighbours.

Further conditions of the repairs:
- DocSight escapes each character that moves out of the markers as plain text, as if text follows it. So the
  character cannot start a tag, a reference, an image, or a block with its new neighbour
  ([MD-ESC-01](#md-esc-01), [MD-ESC-04](#md-esc-04), [MD-ESC-07](#md-esc-07)).
- DocSight writes an anchor at the start or the end of a styled run outside the markers:
  `**bold**<a id="x"></a>word`, not `**bold<a id="x"></a>**word`, which cannot close. An anchor inside a run stays
  where it is.
- DocSight writes the paragraph again after each repair, at most 32 times. If the paragraph still fails, no run of
  it has emphasis. The last resort is plain text, never a marker that does not pair.

The rule changes only the emphasis of the runs. The words and the order of the characters stay the same.

### Text cleanup

<a id="md-inl-06"></a>**MD-INL-06 Character cleanup.** DocSight applies these mappings to all text:

| Input | Output |
|---|---|
| U+00A0 no-break space | U+0020 space |
| U+00AD soft hyphen, U+200B, U+FEFF | removed |
| `w:noBreakHyphen` element | `-` |
| CR, LF, CRLF in `w:t` | one space |
| TAB in `w:t` | TAB (kept) |
| Other control characters | removed |
| U+200C ZWNJ, U+200D ZWJ | kept (needed for shaping and emoji) |

The `w:softHyphen` element produces nothing. U+2011 stays U+2011.

<a id="md-inl-07"></a>**MD-INL-07 Tabs.** `w:tab` and `w:ptab` render as one space. A tab inside a code block renders
as a tab.

<a id="md-inl-08"></a>**MD-INL-08 Symbols.** For a known Symbol or Wingdings code, `w:sym` renders the mapped Unicode
character (for example, Symbol `F0B7` gives U+2022). DocSight drops an unknown code and never writes U+FFFD.

<a id="md-inl-09"></a>**MD-INL-09 Whitespace in `w:t`.** DocSight keeps the text of `w:t` as written, including spaces
at the start and end, with or without `xml:space="preserve"`. Some producers omit the attribute and still store the
spaces between words at run edges.

### Escaping

<a id="md-esc-01"></a>**MD-ESC-01 Principle.** DocSight escapes a character with a backslash only when it could form
Markdown syntax in its context. Plain prose stays unescaped.

<a id="md-esc-02"></a>**MD-ESC-02 Always escaped.** DocSight always escapes `\`.

<a id="md-esc-03"></a>**MD-ESC-03 Pairable delimiters.** DocSight escapes the characters `*`, `_`, `~`, `` ` ``, `$`
and `[` only when a later delimiter run could pair with them.

A *partner* is a later delimiter run that can pair with the character (see Terms). DocSight searches for partners in
the whole paragraph, across hard breaks, not only on the rendered line:
- the rest of the text of the run;
- the later runs, styled runs, and links;
- in a table cell, the earlier blocks of the cell.

| Character | Escaped when | Not escaped when |
|---|---|---|
| `*`, `~` | the run is styled; or `*` starts a line; or a non-space follows and a later delimiter run can close | no later run can close: it follows white space, or it follows punctuation and a letter or digit follows it |
| `_` | as for `*` (not at the start of a line) | between two letters or digits (`snake_case`) |
| `$` | a non-space follows and a later `$` can close: it does not follow white space and does not precede a digit (each `$` of a run is tested alone) | `costs $5 or $6` |
| `` ` `` | the run is styled, or a later backtick exists | no later backtick exists |
| `[` | in link text; or a later `]` can pair with it (see below); or it follows `!` or `^`, or precedes `^` (an image, an inline note, a note reference: [MD-ESC-07](#md-esc-07)) | no later `]` can pair with it |

The conditions in detail:
- **A partner is a delimiter run that can close.**
  - A backtick always can.
  - A `]` can when the text goes on with `(`, `[` or `:`, or ends there, so that the next item decides. DocSight
    writes no link reference definition, so `[a] b` forms nothing.
  - `*`, `_` and `~` can when they do not follow white space and do not follow punctuation with a letter or digit
    after them. A `_` also must not be between two letters or digits.
  - A neighbour that the text does not show counts as the worst case. This holds at the edge of a run, at a piece
    boundary, and on the other side of an anchor (below).
- **Punctuation in these tests is the Unicode punctuation categories only.** Letters, digits and white space also
  follow the Unicode categories.
  - CommonMark 0.31 and markdown-it also count the symbols (`$ + < = > ^` `` ` `` `|` `~` and every other S
    category). cmark-gfm counts the ASCII symbols except `~`, and no other symbol.
  - A symbol is therefore an ordinary character here, so a delimiter next to it is a partner under every definition
    ([MD-INL-10](#md-inl-10)).
  - For a character that only some renderers count as a symbol, DocSight uses the wider test. A partner that
    DocSight finds by mistake adds a backslash. A partner that DocSight misses leaves a literal that a renderer can
    read as syntax.
- **A delimiter run cannot pair with itself.** Only a delimiter run after the one that holds the character counts.
  When DocSight escapes one character of a delimiter run, it escapes the rest of that run too. The characters after
  an escaped one form a delimiter run of their own, with other neighbours.
- **Later runs.** Each later item supplies these partners:
  - a plain run: the partners in its text;
  - a styled run: `*` (bold or italic), `~` (strike), a backtick, a `]` as above, and a `$` after a non-space;
  - a link: a backtick or `$` of its text or destination, because a code span and inline math cross a link
    boundary. A link supplies nothing else, because emphasis does not cross a link boundary;
  - an image with a source: a backtick of its alt text, and a backtick or `$` of its destination, as for a link;
  - a math span ([MD-MTH-01](#md-mth-01)): `$`;
  - a break, a check box, a note reference, and an anchor: nothing.

  A run that is followed by a link, an image, an equation, a note reference, or a styled run assumes that every
  partner exists.
- **Link text.** DocSight searches link text on its own, and adds the backtick and `$` partners of the text after
  the link. DocSight escapes every `[` and `]` in link text and in alt text ([MD-ESC-05](#md-esc-05)).
- **Written markup is a neighbour.**
  - An anchor ([MD-LNK-04](#md-lnk-04)), a check box, a note reference, and, in a table cell, `<br>` are non-space
    characters where DocSight writes them. So `a *<a id="x"></a> b c*` escapes the first `*`.
  - DocSight always escapes a literal `*` or `~` directly after a written emphasis marker of the same character,
    because the two would form one delimiter run.
  - DocSight always escapes a literal `$` directly before or after a math span.
  - An anchor between two identical delimiter characters ends the first delimiter run: `~~<a id="x"></a>~~` is two
    delimiter runs, and the first has a partner.
- **Table cell.** The blocks of a cell are one inline container, joined with `<br>`, so a delimiter in one block
  pairs with one in a later block.
  - A block can leave an opener unescaped: `*`, `_`, `~` or `$` before a non-space or at the end of the block
    (where a `<br>` may follow), or `[`. DocSight carries that opener to the later blocks of the cell.
  - Every later block of the cell, also in a nested table, escapes each delimiter that could close a carried
    opener, and each `]` that could continue a link, as the table above does.
  - The carried openers reset in the next cell.
  - DocSight escapes every backtick of a cell, so the only code spans of a cell are those that DocSight writes
    ([MD-TBL-05](#md-tbl-05)).
  - When an earlier block of the cell left a `$` that can open, DocSight writes a later equation in that cell as
    the plain text of its LaTeX, as in [MD-MTH-06](#md-mth-06). Neither `$` can be escaped any more.
- **Pieces of a long paragraph** ([MD-LIM-02](#md-lim-02)). A piece that is not the last assumes that every partner
  exists, for every delimiter in it. The last piece searches its own text and also applies the cell and styled-run rules above. The size of the paragraph buffer
  therefore changes the output only by backslashes, and the read size never changes it.

Inside emphasis markers, DocSight always escapes `*`, `_`, `~` and `` ` ``. It escapes `[` and `$` there by the
rule above, which also looks at the later runs of the paragraph.

<a id="md-esc-04"></a>**MD-ESC-04 Line-start syntax.** At the start of an output line, including the first line
inside a list item, DocSight escapes:
- `#` runs followed by whitespace or end of line,
- `-` or `+` followed by whitespace or end of line, and `-` lines that contain only `-`, spaces, and tabs,
- `*` always,
- `>` always,
- `=` lines that contain only `=`,
- digits followed by `.` or `)` and whitespace or end of line: `1\. text`,
- `|` at the start of a line outside a table (`\| a`): the line could be a table row, with the line before it as
  the header row,
- `_` when the line holds only three or more `_` and spaces or tabs (a thematic break): the first `_` (`\_____`),
- the first character of a line after a hard break that holds only `-`, `:`, `|`, spaces and tabs, with a `-` and
  a `|` or `:`, as in `\---|---`. Without the escape, `a | b`, a hard break, and `---|---` would be a table. A
  line `-:` would make a table of one column.

Further cases:
- An anchor that starts a line is a non-space character ([MD-LNK-04](#md-lnk-04)). The text after it does not start
  the line, so none of the rules above apply to that text.
- In a heading, DocSight also escapes the first `#` of a run of `#` that ends the heading and starts the text or
  follows a space, because CommonMark drops it as a closing sequence (`# Invoice \#`).
- Table cells have no line start ([MD-TBL-05](#md-tbl-05)).

```markdown
\# not a heading     1\. not a list     \> not a quote
```

<a id="md-esc-05"></a>**MD-ESC-05 Other characters.**
- `<` is escaped only before a letter, `/`, `!`, or `?`.
- `&` is written as `&amp;` only when it starts an entity (`&name;`, `&#...`).
- `!` is escaped only at the end of a run directly before a link or image. A `[` after a `!` is escaped as well.
- In link text and image alt text, `[` and `]` are always escaped.
- In a table cell, `|` is always escaped as `\|`.

<a id="md-esc-06"></a>**MD-ESC-06 Line-start fence markers.** DocSight escapes every character of a run of three or
more backticks or tildes at the start of a line (`` \`\`\` ``). A run of backticks with another backtick after it on
the same line is no fence, because the info string of a backtick fence cannot hold a backtick. Such a run can open a
code span, and DocSight leaves it as it is.

<a id="md-esc-07"></a>**MD-ESC-07 Note references.** A note reference `[^n]` must stay one reference, and text must
never turn into one. GitHub-flavored renderers disagree on some of these cases, so DocSight writes the safe form in
every case:

| Case | Problem | Rule |
|---|---|---|
| `[^n]` directly followed by `(` or `[` | `Year[^1](2009)` and `Year[^1][x]` become a link with the text `^1`, and the reference is lost | DocSight writes the first character of the text after a reference as `\(` or `\[`: `Year[^1]\(2009)` |
| `[^n]` first on its output line, directly followed by `:` | `[^1]: text` is a definition | DocSight writes `\:`: `[^1]\: text` |
| `[` before `^` in text, in any context | `[^1]` in text is a reference, and a paragraph that starts with `[^1]:` is read as a definition | `[` before `^` is always escaped, also in a definition and after a hard break in a definition (`\[^1]`), whatever the search for partners says ([MD-ESC-03](#md-esc-03)). A `[` after a `^` is escaped too, because `^[` starts an inline note in some renderers |
| A reference in link text | `[see[^1]](url)` keeps the link in one renderer and loses it in another | DocSight writes the reference after the link: `[see](url)[^1]`. A link that is written in pieces ([MD-LIM-02](#md-lim-02)) has the references of each piece after that piece. A link with no text other than references writes its destination as the text ([MD-LNK-03](#md-lnk-03)) and the references after it |
| `!` before a reference | none: `Wow![^1]` is a reference in both renderers | DocSight escapes the `!` (`Wow\![^1]`), because the reference is markup that follows the text ([MD-ESC-05](#md-esc-05)) |

The rule for `(` and `:` also holds when the reference ends one piece of a long paragraph and the text starts the
next piece ([MD-LIM-02](#md-lim-02)). DocSight escapes the text before it adds the prefix of a note definition, so
every rule above also holds on the continuation lines of a definition.

<a id="md-esc-08"></a>**MD-ESC-08 Display math marker.** DocSight writes `$$` at the start of an output line as
`\$\$`. A line that starts with `$$` opens a display math block that runs to the next such line, and DocSight can
write such a line itself ([MD-MTH-02](#md-mth-02)). DocSight escapes both `$` because it escapes a delimiter run as a
whole ([MD-ESC-03](#md-esc-03)).

### Links and images

<a id="md-lnk-01"></a>**MD-LNK-01 External links.** `w:hyperlink` with an external relationship, and
`HYPERLINK "url"` fields, render as `[link text](url)`. The link text is the formatted inline content.
- DocSight keeps relative targets as written. A target that is not an absolute URI is a relative link.
- White space at the edge of the link text moves outside the brackets, as [MD-INL-04](#md-inl-04) does for
  emphasis: `[link ](url)` is `[link](url) `, and `[ link](url)` is ` [link](url)`.
- DocSight writes the white space of each edge once, as it is. When the text after the link starts with white
  space, DocSight adds no second space.
- At the start of a line, DocSight drops the white space as usual ([MD-BLK-07](#md-blk-07)).
- A link whose text is only white space does not change ([MD-LNK-03](#md-lnk-03)).
- A link that DocSight writes in pieces ([MD-LIM-02](#md-lim-02)) moves the white space at the end of each piece in
  the same way.

<a id="md-lnk-02"></a>**MD-LNK-02 Destination formatting.** DocSight writes destinations so that a renderer reads the
URL that the document has:
- `<`, `>`, `|`, `\`, and control characters are percent-encoded (`%3C`, `%3E`, `%7C`, `%5C`, `%XX`). A `\` must not
  stay, because a destination that ends in one is no link in a renderer (`[x](http://a/b\)`).
- An `&` that starts a character reference (`&#58;`, `&colon;`, `&copy;`) is written `&amp;`. A renderer decodes a
  reference before it reads the scheme, so `javascript&#58;alert(1)` would be a script URL. The renderer decodes
  `&amp;` once, to the `&` that the document has, so the URL does not change ([MD-LNK-03](#md-lnk-03)).
- If the destination contains white space or parentheses, DocSight wraps it in `<...>`.

<a id="md-lnk-03"></a>**MD-LNK-03 Empty or unusable links.** DocSight writes a link that it cannot use as plain text:
- A link with no destination renders its content as plain inline text.
- A link with empty link text renders the destination as the link text (`[url](url)`). An internal link with empty
  link text renders nothing.
- A link that held hidden ([MD-DOC-05](#md-doc-05)) or deleted ([MD-SPC-04](#md-spc-04)) content, with nothing else
  in it that is shown, renders nothing. The content can be text, a text box, a check box, a note reference, or an
  equation. Its destination never stands in for the content that DocSight dropped. Such a link
  is empty for the rules of empty blocks ([MD-DOC-04](#md-doc-04)), blank notes ([MD-NOTE-02](#md-note-02)), and
  anchors ([MD-LNK-04](#md-lnk-04)).
- A destination longer than 4096 bytes is not usable.
- A destination whose scheme is `javascript`, `vbscript` or `data` is not usable either, and the link text stays as
  text. So DocSight never writes a link that runs a script when a reader follows it.
- DocSight reads the scheme as a browser does: ASCII case-insensitive, after leading white space and control
  characters, and with tab and line-end characters inside it ignored.
- The scheme test comes after [MD-LNK-02](#md-lnk-02), so a destination such as `javascript&#58;x` has no scheme
  at all.
- A link inside link text starts no second link: its text stays in the outer link.

<a id="md-lnk-04"></a>**MD-LNK-04 Internal links and anchors.** `w:hyperlink w:anchor`, `HYPERLINK \l "name"` and a URL
that starts with `#` render as `[link text](#name)`, where `name` is the bookmark name.
- In the fragment, DocSight keeps ASCII letters, digits, `-`, `.`, `_`, and `~`, and percent-encodes every other
  UTF-8 byte (`%XX`).
- A link to a name whose bookmark DocSight has not read yet stays a link, because the bookmark may still come.

DocSight writes `<a id="name"></a>` at a `w:bookmarkStart` only when an internal link to that name has already shown
text. Such a name is **linked**. DocSight decides in one pass, in the order of reading, and never looks ahead. Every
other bookmark that is shown writes no anchor, and its name is **passed**. An internal link to a passed name is not
a link: DocSight writes its text as plain text.

1. A name becomes linked at the end of an internal link when DocSight accepted visible text for that link. Visible
   text is text that is not white space, an image, or a check box. The end of the link is `</w:hyperlink>`, the end
   of the field result, or the end of the paragraph that closes the link. These links name nothing:
   - a link with empty, white-space, or hidden text ([MD-LNK-03](#md-lnk-03));
   - a link inside the text of another link (the outer link counts with its own name);
   - a link in a code paragraph ([MD-BLK-12](#md-blk-12)), which writes no link.
2. Links in a note count in the order in which DocSight writes the definitions, after the body
   ([MD-NOTE-03](#md-note-03)).
   - A link in a note to a bookmark of the body is text, because DocSight has already read the body.
   - A link in the body to a bookmark in a note gets the anchor in the definition.
   - DocSight reads a bookmark in a text box ([MD-SPC-01](#md-spc-01)) at its place in the source, like any other.
3. A bookmark inside the text of its own link is passed. The link has not ended yet, so DocSight does not write the
   anchor, and the link has no target in the output.
4. The `_GoBack`, `_Toc`, `_Ref` and `_Hlt` bookmarks that Word writes have no special case. A link to a `_Toc`
   bookmark, in the body or in a table of contents ([MD-SPC-07](#md-spc-07)), gets its anchor.
5. An anchor inside a word moves to the start of the word. A word is a sequence of letters, digits and combining
   marks.
   - The move happens only when the anchor sits between two word characters, and the word starts in text before
     the anchor that has one style. That text is in one run, or in runs that touch and share their emphasis.
   - An anchor in a word that continues in text with another style does not move.
   - An anchor next to white space or punctuation does not move.
6. The result does not depend on the size of the buffers, the size of the reads, or `MaxOutputBytes`.

DocSight writes the anchor itself like this:
- A paragraph holds at most 64 anchors. A name longer than 1024 bytes gets no anchor.
- In the id, DocSight writes the name as it is, except that `&`, `<`, `>`, and `"` become entities, and `|` in a
  table cell becomes `&#124;`.
- Duplicate bookmarks with one linked name produce duplicate anchors.
- A pending anchor in the paragraph that holds a text box stays with that paragraph. A pending anchor between blocks
  goes to the paragraph of a text box that starts next ([MD-SPC-01](#md-spc-01)).
- A link that named its bookmark can still end up not written. This happens when a chain of paragraphs with deleted
  marks ([MD-SPC-04](#md-spc-04)) ends in a code paragraph, or when a `LimitExceeded` error drops the piece that holds
  the link. The anchor then stays in the output with no link that points to it.
- The anchor sits in the inline flow at the bookmark position. In a heading it is part of the heading text
  ([MD-BLK-06](#md-blk-06)). Inside link text, DocSight writes it directly before the link.
- A `bookmarkStart` outside a paragraph (child of the body, a row, or a cell), and an anchor in a paragraph with no
  other visible content ([MD-DOC-04](#md-doc-04)), move to the start of the next paragraph in the same container. If
  there is none, DocSight drops the anchor. An empty link that writes its destination is visible content, so the
  anchor stays with it ([MD-LNK-03](#md-lnk-03)).
- DocSight drops an anchor inside a code block or inside text that is not rendered (hidden or deleted text). A
  bookmark in such text is neither linked nor passed.
- An anchor is not text. It never splits a styled span or a run merge ([MD-INL-03](#md-inl-03)).
- For escaping, an anchor counts as a non-space character at its position ([MD-ESC-03](#md-esc-03)). DocSight judges
  a delimiter next to it as if `<` or `>` stood there. Text after an anchor at the start of a line is not at the
  start of the line ([MD-ESC-04](#md-esc-04)).

**Limit.** DocSight records at most 8,192 bookmark names, including the names that the links of a table of contents
add ([MD-SPC-07](#md-spc-07)).
- DocSight compares names by a 64-bit hash, so two names with the same hash count as one name.
- When the limit is reached, DocSight records no new name. A link to that name writes no anchor later, and a
  bookmark with that name writes no anchor.
- Later links to a bookmark that DocSight did not record stay links, as for a missing bookmark
  ([MD-LIM-01](#md-lim-01)).

<a id="md-lnk-05"></a>**MD-LNK-05 Images.** A drawing (`w:drawing`, `w:pict`, `w:object`) writes at most one thing, at
the position of the drawing. This holds in a paragraph, heading, list item, table cell, link text, text box, or note.
The image source and the alt text decide the output:
- An embedded image renders `![alt](part)`. `part` is the name of the image part in the package, which is the name of
  its zip entry, with no leading slash: `![A red dot](word/media/image1.png)`.
- An image whose relationship is external and has a usable target renders `![alt](url)`.
- An image without alt text renders `![](part)` or `![](url)`.
- An image that Word marks as decorative renders nothing, also when it has alt text.
- An image without a usable source renders its alt text as plain text. The output does not mark the text as an
  image, and the text has no emphasis, also in a bold run. Without alt text, the image renders nothing.
- A drawing that holds no picture and no object renders its alt text as plain text, if it has any.

**Source.** The relationship is `r:embed` of the first `a:blip`, else its `r:link`, else `r:id` of the first
`v:imagedata`.
- An internal relationship of the image type names a part. DocSight resolves the target against the folder of the part
  that holds the relationship (`word/` for `word/document.xml`). The notes, header, footer and comments parts each resolve their images against their own
  relationships. It decodes
  percent escapes and removes `.` and `..` segments. A target that starts with `/` is relative to the package root.
- The part is usable when the target stays inside the package and the package holds the part. DocSight finds the zip
  entry without regard to case and writes its name as the zip directory spells it. It never opens the part.
- A part name that has a scheme of [MD-LNK-03](#md-lnk-03) or `file`, such as a root entry `javascript:x`, is not usable.
- A part whose zip entry name ends in `.xml` or `.rels`, without regard to case, is not usable. This refuses
  `word/document.xml`, `[Content_Types].xml` and every other XML part that a package labels as an image. Word never stores
  an image under such a name.
- A part whose zip entry name contains `:` is not usable. A host could take a name such as `C:/x.png` for an absolute
  path on Windows. Word never stores an image under such a name.
- `DocxDocument.TryGetImage` finds the image part behind every part destination that DocSight writes, with the
  same rule, unless two images or two zip entries give the same destination text. It refuses such text
  ([Extract images](docsight-converting.md#extract-images)).
- An external target is usable when it is not empty, is not longer than 4096 bytes, and its scheme is not `file`,
  `javascript`, `vbscript` or `data` ([MD-LNK-03](#md-lnk-03)). DocSight drops `file:` targets because they are paths
  on the author's computer, and some viewers fetch them when they show the page. DocSight keeps `http`, `https`,
  `mailto` and relative targets.
- A missing relationship and an internal relationship of another type give no usable source.

**Destination.** DocSight writes the destination as in [MD-LNK-02](#md-lnk-02).
- A part name with white space or parentheses is wrapped: `![](<word/media/my image (1).png>)`.
- A CommonMark parser reads the destination back as the part name, unless the name holds `<`, `>`, `|`, `\` or a
  control character, which DocSight writes as `%XX`.
- `DocxMarkdownOptions.ImageBaseUrl` comes before the part name, as it is: with `https://host/doc/`, the destination
  is `https://host/doc/word/media/image1.png`. DocSight adds no `/` and encodes nothing. An external image does not
  use the option. A part name can hold characters, such as a space, `#` or `%`, that are not valid in a URL after a plain
  prefix. A host that stores images under other names maps the part name, and does not only prefix it.
- A destination longer than 4096 bytes is not usable, so the image renders its alt text as plain text.
- The option may not have the scheme `javascript`, `vbscript` or `data`. Setting such a value throws
  `ArgumentException`. A `file:` value is allowed, because the host chooses it.

**Decorative.** Word marks a decorative picture with `adec:decorative` in the `a:extLst` of the first `wp:docPr`,
where `adec` is `http://schemas.microsoft.com/office/drawing/2017/decorative`. A `val` of `1` or `true` marks the
image. A decorative image is empty for the rules of empty blocks ([MD-DOC-04](#md-doc-04)) and blank notes
([MD-NOTE-02](#md-note-02)). The mark does not change a text box, chart, SmartArt diagram or embedded object.

**Alt text** is the `descr` attribute of the first `wp:docPr` of the drawing, when that element comes before any text
box.
- DocSight reads no other attribute: not `title`, not `name`, and not the `alt` and `o:title` attributes of VML.
- DocSight cleans the text as in [MD-INL-06](#md-inl-06) (a line break is a space), trims it, and keeps at most
  4096 bytes, truncated at a code point boundary ([MD-LIM-01](#md-lim-01)).
- DocSight escapes the alt text of `![alt](...)` as in [MD-ESC-05](#md-esc-05). Alt text that DocSight writes as
  plain text is escaped as the text it is, at its place in the line.
- A VML image (`v:imagedata`) has no `wp:docPr`, so it has no alt text unless the same `w:object` carries a drawing
  that has one. A VML image with a usable source renders `![](part)` or `![](url)`.
- A drawing that holds a text box renders only the text box ([MD-SPC-01](#md-spc-01), [MD-SPC-11](#md-spc-11)).
- A SmartArt diagram writes its points and no alt text ([MD-SPC-09](#md-spc-09)).
- A chart writes its title and table, and no alt text ([MD-SPC-08](#md-spc-08)).
- An embedded object writes its line, not its preview image ([MD-SPC-10](#md-spc-10)).

An image is shown only where text is shown. A hidden run, a deleted table row, a field instruction, and the content
of a check box control drop it ([MD-DOC-05](#md-doc-05), [MD-SPC-04](#md-spc-04), [MD-SPC-05](#md-spc-05)).
DocSight never opens a picture, so the size of the pictures does not change memory use. A `w:object` that holds a
`w:drawing` is one drawing: DocSight reads the inner element as part of the outer one.

- Inside link text the image is part of the text: `[![alt](word/media/image1.png)](https://example.com/)`.
- A code block writes only the alt text of an image ([MD-BLK-12](#md-blk-12)), and a code block in a table cell does the
  same.
- A placeholder that shows an image with alt text gets its markers ([MD-SPC-02](#md-spc-02)).

**Spacing.** DocSight keeps alt text that it writes as plain text from joining the words next to it:
- When the character directly before the alt text is a letter or digit, and the alt text starts with one, DocSight
  writes one space between them.
- The same holds for the end of the alt text and the character that follows it.
- "Directly" means with no white space, break, link boundary, or other item between. The next character can be in
  another run.
- DocSight also writes a space next to an image whose external target it does not write.
- The same rule applies to the line of [MD-SPC-10](#md-spc-10).
- `![alt](...)` gets no space: the brackets keep it apart from the words next to it.

**Alt text and part names are document content.** Word does not show alt text on the page, so it can hold anything
that the author, or the program that made the picture, typed: a file name, a path with a user directory, or text for
a reader that a page hides. A part name is chosen by the program that wrote the package. DocSight copies both as it
copies every other text, so treat them as untrusted input. A host that fetches an image by its part name reads it
from the package that it converted.

<a id="md-lnk-06"></a>**MD-LNK-06 Hyperlink with relationship and anchor.** A `w:hyperlink` with both `r:id` and
`w:anchor` renders the relationship target followed by `#` and the anchor (`[text](file.docx#bookmark)`). Word writes
both attributes for a link to a bookmark in another file.

<a id="md-lnk-07"></a>**MD-LNK-07 HYPERLINK field instruction.** DocSight reads the keyword `HYPERLINK`
case-insensitively and applies these rules:
- The first word that is not a switch argument is the URL. A quoted URL may contain `\"` and `\\`.
- `\l "frag"` appends `#frag` to the URL. Without a URL, `\l` makes an internal link ([MD-LNK-04](#md-lnk-04)).
- `\o` and `\t` take one argument, which DocSight ignores. A switch followed directly by another switch has no
  argument.
- A URL that starts with `#` is an internal link.
- A field whose result is empty produces no link.

### Footnotes and endnotes

<a id="md-note-01"></a>**MD-NOTE-01 Reference.** A footnote or endnote reference renders `[^n]` with no surrounding
space.
- Footnotes and endnotes share one numbering sequence.
- DocSight assigns `n` in the order of the first reference as it reads the document, starting at 1. It does not use
  the source id.
- The number does not depend on buffer sizes or on `MaxOutputBytes`.
- A note that no reference points to gets its number when DocSight writes its definition
  ([MD-NOTE-03](#md-note-03)).
- A note keeps the number that it first received.
- A reference in a note gives the note that it names a number when DocSight writes the definition that holds the
  reference.

DocSight drops a reference, and writes nothing for it, in these cases:
- The note has no definition that shows something: it is blank, missing, or of a skipped type, or it is above the
  limit of [MD-LIM-04](#md-lim-04) ([MD-NOTE-02](#md-note-02)).
- The reference has no `w:id`, or its id is not a 32-bit integer.
- The text that holds the reference is not shown: a hidden run, a deleted table row, or a text box that is not
  shown, as for any other content ([MD-DOC-05](#md-doc-05), [MD-SPC-04](#md-spc-04)).
- The reference is in the instruction of a field ([MD-SPC-05](#md-spc-05)), because the instruction is not shown.
  Unlike the other cases, this does not make DocSight drop the note ([MD-NOTE-02](#md-note-02)).

A reference in a table cell, a heading, a list item, a text box ([MD-SPC-01](#md-spc-01)), or a note counts. DocSight
writes a reference in link text after the link ([MD-ESC-07](#md-esc-07)). DocSight ignores `w:customMarkFollows`: the
custom mark that follows is ordinary text.

<a id="md-note-02"></a>**MD-NOTE-02 Skipped notes.** DocSight ignores notes of type `separator`,
`continuationSeparator`, or `continuationNotice`, and notes with no usable `w:id`.

A note is blank when it would write nothing. A note has content when it has any of these:
- text that is shown;
- a check box;
- an image that writes something ([MD-LNK-05](#md-lnk-05));
- an embedded object line ([MD-SPC-10](#md-spc-10));
- an equation ([MD-MTH-01](#md-mth-01));
- an external link with empty text, which writes its destination ([MD-LNK-03](#md-lnk-03)). A link whose text was
  hidden or deleted writes nothing, so it is no content;
- a chart or SmartArt drawing whose relationship names a part of the package ([MD-SPC-08](#md-spc-08),
  [MD-SPC-09](#md-spc-09));
- a table cell with such content.

A note whose only content is such a drawing is not blank, even when the part then writes nothing. Its definition is
the bare line `[^n]:` ([MD-NOTE-03](#md-note-03)).

DocSight drops a blank note and its references:
- Before the body, DocSight reads the notes parts and finds the blank notes. So at each reference, DocSight knows
  whether to drop it.
- DocSight records only the notes that are not blank, so a part full of blank notes cannot use up the limit of
  [MD-LIM-04](#md-lim-04).
- For a duplicate id, the first definition that is not blank wins.

DocSight also drops a note when it drops every reference to that note because the text is not shown. The note is
then part of the hidden content ([MD-DOC-05](#md-doc-05)).
- DocSight decides this when it reaches the note in its part.
- When a later note shows a reference to a note that DocSight already dropped, DocSight drops that reference too.
  The definition cannot be written after its turn has passed.
- A reference in the instruction of a field is not text, and DocSight drops it ([MD-SPC-05](#md-spc-05)). It does
  not hide the note, because it is not a reference in hidden content.
- A note that only such references point to is a note that nothing refers to. DocSight writes it like a note that
  never had a reference in the source ([MD-NOTE-03](#md-note-03)). Its definition has no reference in the body, so a
  Markdown renderer lists it as an unreferenced definition.

<a id="md-note-03"></a>**MD-NOTE-03 Definitions.** DocSight appends definitions at the end of the document, in the file
order of the notes parts (`footnotes.xml`, then `endnotes.xml`). Each definition is its own block and carries the
number from [MD-NOTE-01](#md-note-01). The numbers can therefore appear out of order. Here the first note in the file
was referenced second:

```markdown
Text[^1] and more[^2].

[^2]: Stored first in the file, referenced second.

[^1]: Stored second in the file, referenced first.

    Second paragraph, indented four spaces.
```

The layout of a definition:
- One blank line separates two definitions, as in [MD-DOC-01](#md-doc-01).
- The first line of the first block of a definition starts with `[^n]: `. Each later non-empty line of the
  definition starts with four spaces.
- A heading is a block like any other. A heading that comes first is on the first line: `[^1]: # Head`. The next
  block is indented by four spaces. A heading that is not the first block is indented ([MD-BLK-03](#md-blk-03)).
- Blank lines stay blank.
- A hard break, a list, and a table in the definition continue on indented lines.
- A note referenced from inside another note takes the next number, unless it already has one.
- DocSight writes a note that no reference points to at its file position, with the next free number, unless the
  note is blank.

A definition whose blocks write nothing still gets the line `[^n]:`, so that every reference in the output has a
definition. This happens when DocSight finds visible content in a note before the body, and then writes nothing for
it. An example is text in a table cell that a vertical merge covers.

A list in a note uses the list counters of the body, and continues to count where the body left them
([MD-LST-02](#md-lst-02)). A note that DocSight writes before another one steps the counters first.

A note referenced inside a table cell renders `[^n]` in the cell. DocSight still places the definition at the end.

DocSight writes the definitions after the body, so the body is complete before DocSight reads the first note. A
`LimitExceeded` error in a notes part ([MD-LIM-05](#md-lim-05)) therefore comes after DocSight has written the body
and the notes before the error, and the output before the error is valid Markdown. When DocSight truncates the
output in the body, it writes no definition ([MD-DOC-06](#md-doc-06)).

<a id="md-note-04"></a>**MD-NOTE-04 Comment marker.** With `IncludeComments`, DocSight writes `<!-- comment N -->` at
each comment reference (`w:commentReference`). Word puts this reference after the end of the commented range, so the
marker follows the commented text. DocSight does not use `w:commentRangeStart` and `w:commentRangeEnd`.

```markdown
The budget is final<!-- comment 1 --> for this year.
```

- `N` counts the comments in output order, from 1. It has its own sequence, separate from the note numbers. A comment
  gets its number at its first marker. A comment that no marker points to gets the next free number when DocSight
  writes its item ([MD-NOTE-05](#md-note-05)). The number does not depend on buffer sizes or on `MaxOutputBytes`.
- DocSight drops a marker in the cases where it drops a note reference ([MD-NOTE-01](#md-note-01)): the comment is
  blank, missing or beyond the limit of [MD-LIM-04](#md-lim-04), or the text that holds the reference is not shown. A
  comment whose every marker is dropped because its text is not shown is also left out of the list.
- A reference in a tracked deletion is not read, as for any deleted text ([MD-SPC-04](#md-spc-04)). So that comment has
  no marker, and DocSight lists it as a comment that no marker points to.
- A comment in a part that DocSight does not write, such as a header without `IncludeHeadersAndFooters`, has no marker.
  DocSight lists it as a comment that no marker points to.
- A marker counts as absent for the escaping rules, as an anchor does ([MD-LNK-04](#md-lnk-04)).
- A marker that would start a line with text after it goes on a line of its own, so that the line does not start an
  HTML block. The text follows on the next line. A marker in link text goes after the link ([MD-ESC-07](#md-esc-07)). A
  marker in a code block is dropped, and the comment stays in the list.
- A paragraph with only a marker writes the marker as a paragraph of its own. A table cell with only a marker is not
  empty, so it keeps its column ([MD-TBL-04](#md-tbl-04)).
- A marker next to emphasis can split the emphasis: `**bold** <!-- comment 1 -->**text**`. A space before the
  marker at the end of a paragraph stays in the output.

<a id="md-note-05"></a>**MD-NOTE-05 Comment list.** With `IncludeComments`, DocSight writes the comments as a list after
the note definitions, at the end of the output ([MD-DOC-10](#md-doc-10)):

```markdown
<!-- comments -->

- Comment 1 (Ann Lee): Is this the final figure?

  - Comment 3 (Bo Berg): Yes, approved on Monday.

- Comment 2 (Cy): First paragraph.

  Second paragraph.

<!-- /comments -->
```

- The items are in the file order of the comments part. An item starts with `- Comment N (Author): `, where `N` is the
  number from [MD-NOTE-04](#md-note-04). A comment with no `w:author` starts with `- Comment N: `.
- DocSight cleans the author name as text ([MD-INL-06](#md-inl-06)), collapses its white space, and cuts it to 128 bytes
  at a character boundary. It escapes `\`, `` ` ``, `*`, `_`, `[`, `]`, `<`, `>`, `&`, `~` and `$` with a backslash.
- A comment with more than one block writes its later blocks as continuation blocks of the item, indented two spaces
  (four for a reply), after a blank line. A list or table in a comment is indented in the same way.
- DocSight reads the threads from `commentsExtended.xml`. A reply goes under the comment that starts its thread,
  indented two spaces, when that comment is the item that DocSight wrote last at the top level. Every reply in a thread
  goes at the same depth. Otherwise, and when the document has no `commentsExtended.xml` or DocSight cannot read it (it is
  damaged, or it is over a limit of `DocxLimits`; the conversion goes on), the reply is a top-level item. A thread whose parents form a loop, or that is deeper than 64 levels, gives top-level items.
- A blank comment writes no item ([MD-NOTE-02](#md-note-02)). The list is not written when it has no item.
- A note reference or comment reference inside a comment writes nothing.
- DocSight reads the comments part before the body, as for the notes parts. It records at most 16,384 comments that are
  not blank, separately from the notes. A `LimitExceeded` error in the comments part comes after DocSight has written the
  body and the note definitions, as in [MD-NOTE-03](#md-note-03). A comments part that is not well-formed XML counts as
  absent: no comment has a marker or an item.
- Each item counts as one block ([MD-ORD-02](#md-ord-02)). The wrapper lines do not.

## 4. Lists

<a id="md-lst-01"></a>**MD-LST-01 Bullet or ordered.** The list type comes only from the `numFmt` of the numbering
level.
- `bullet` renders `- `.
- `decimal` renders `N. `.
- `none` renders no marker. The paragraph is an ordinary paragraph.
- Unknown formats (ordinal, CJK, and so on) render as decimal.
- A level that its definition does not contain is a bullet that starts at 1.

A paragraph is also an ordinary paragraph in these cases:
- Its `numId` names no `w:num`.
- The `w:num` names no `w:abstractNum`.
- The document has no numbering part.

The numbering part is the target of the `numbering` relationship of the main part. If that relationship
is missing, DocSight uses `numbering.xml` next to the main part. DocSight treats a numbering part that
it cannot read as XML (for example, because of an unsupported encoding) as a missing numbering part. A
numbering part that exceeds a limit stops the conversion with a `LimitExceeded` error
([MD-LIM-07](#md-lim-07)).

<a id="md-lst-02"></a>**MD-LST-02 Counters and start numbers.** DocSight numbers list items as Word does:
- Counters belong to the abstract numbering definition (`w:abstractNum`). All `w:num` elements that
  point to the same definition share one set of counters. A list that continues after an interruption
  keeps counting.
- Counters are document-wide. The body, text boxes, footnotes, and endnotes all use the same counters,
  in the order in which DocSight writes the paragraphs.
  - A text box steps the counters at its position in the body.
  - A paragraph steps them at its first shown content, or at its end. White space, a line break, and
    text that DocSight drops are not shown content. A text box that comes before the first shown
    content of its anchor paragraph steps the counters first.
  - The paragraphs of a note step them when DocSight writes the note definition
    ([MD-NOTE-03](#md-note-03)), after the body.
  - A note that DocSight drops does not step them.
  - A paragraph in a deleted table row does not step them ([MD-SPC-04](#md-spc-04)).
- A `startOverride` in a `w:lvlOverride` applies at the first paragraph that uses that `w:num` at that
  level. It sets the counter to the override value, also when other instances of the definition have
  already counted. Later paragraphs continue from it. When the level restarts later (see the next
  item), it also starts at the override value.
- When a paragraph uses level L, deeper levels restart. `lvlRestart` controls this:
  - Absent: the level restarts when any higher level is used.
  - `0`: the level never restarts.
  - N: the level restarts when level N or any higher level is used. N counts from 1.
  - A level with the format `bullet` or `none` counts and restarts like any other level.
- The first number of a level is its `w:start`. It is 1 when `w:start` is absent, and 0 when it is
  negative. The counter stops at 2147483647. Further items keep that number ([MD-LST-11](#md-lst-11)).
- `numId` 0 switches numbering off.
- An ordered list starts at its actual number. A Markdown renderer uses only the first number, so
  DocSight writes later items as `start + index`.

```markdown
1. One

Interrupting paragraph.

2. Two continues
```

<a id="md-lst-03"></a>**MD-LST-03 Roman and alphabetic levels.** A roman or alphabetic level renders as a bullet item
with the literal marker as text: `- iv. text`, `- B. text`, `- aa. text`.
- Alphabetic markers use bijective base 26 (`z`, then `aa`).
- A roman number renders as decimal digits when it is 0 or above 3999.
- An alphabetic number renders as `0` when it is 0.
- DocSight escapes the marker like text at line start ([MD-ESC-04](#md-esc-04)).

Why: GFM has no roman or alphabetic lists.

<a id="md-lst-04"></a>**MD-LST-04 Composite markers.** If `lvlText` produces a marker other than `N.` (for example
`1.2)` or `(a)`), the item renders as `- <marker> text`.
- DocSight removes control characters from the marker and escapes it.
- A marker equal to the default `N.` uses native Markdown numbering.
- The placeholders `%1` to `%9` in `lvlText` stand for the numbers of the levels 1 to 9.
- A level that has not started to count shows its start value.
- A placeholder shows the number in the format of its level, or in decimal when `isLgl` is on.
- A `lvlText` that is empty, or that has only control characters, gives the default marker.
- DocSight keeps at most 96 bytes of `lvlText` and writes at most 64 bytes of marker. The expansion
  stops before the first piece that does not fit.

Why: the size of a marker never grows with the document, whatever its placeholders.

<a id="md-lst-05"></a>**MD-LST-05 Nesting and indent.** A nested list is inside its parent item, indented by the width of
the Markdown marker of the parent item.
- The indent is 2 for `- `, 3 for `1. `, and 4 for `10. `. Continuation lines use the same indent.
- The indent adds up from parent to child.
- The literal marker of a roman, alphabetic or composite level ([MD-LST-03](#md-lst-03)) is text of the
  item and does not count: `- iv. text` also indents its children by 2.
- An `ilvl` above 8 counts as 8.

The first item of a nested list follows the text of its parent item directly. If that item cannot
interrupt a paragraph in CommonMark, a blank line comes before it ([MD-LST-07](#md-lst-07)).

Nesting is relative to the first item of a list run:
- The first item is a root item, at indent 0, whatever its `ilvl`.
- A later item with a higher level than the item before it nests in that item, one step deeper. This
  also holds when it skips levels.
- A later item with a lower level than the first item is written at the level of the first item. Its
  level then becomes the root level, so a later item with a higher level nests in it.

Why: CommonMark reads a line that is indented 4 or more columns inside an item as text, so a larger
indent would turn nested items into text of their parent.

```markdown
- First item (ilvl 2)
- Later item (ilvl 0), written as a sibling
```

```markdown
1. One
   - Child
     - Grandchild
2. Two
```

<a id="md-lst-06"></a>**MD-LST-06 Further blocks in an item.** A list item has no further blocks.
- A `.docx` paragraph with numbering is one item. The next numbered paragraph is the next item.
- An unnumbered paragraph does not continue an item, even if it has an indent. It ends the list
  ([MD-LST-08](#md-lst-08)).
- A text box ([MD-SPC-01](#md-spc-01)), a display equation ([MD-MTH-02](#md-mth-02)), a chart
  ([MD-SPC-08](#md-spc-08)) and a SmartArt diagram ([MD-SPC-09](#md-spc-09)) in a numbered paragraph
  are not nested in the item. Their blocks are ordinary blocks of the container. A list in a text box
  is a separate list.
- If the item has text before such a block, DocSight writes the item first. The blocks and the text
  after them follow as ordinary blocks. The list ends there ([MD-LST-08](#md-lst-08)), and its counter
  continues.
- If the blocks come before the text, DocSight writes the blocks first, then the item with the text
  after them.

Why: the text of a text box then does not depend on the marker of the paragraph around it.

<a id="md-lst-07"></a>**MD-LST-07 Tight and loose.** DocSight chooses the separator for each pair of neighboring
items, not for the whole list.
- An item has several blocks if its paragraph produced further blocks ([MD-LST-06](#md-lst-06)). A
  nested list does not count as a block.
- A blank line separates item k from item k+1 when item k or item k+1 has several blocks or contains a
  blank line.
- Otherwise `\n` separates them.

The first item of a nested list can need one more blank line. That item directly follows the text of
its parent item, so it interrupts a paragraph. CommonMark lets an item interrupt a paragraph only in
these cases:
- It is a bullet item with content.
- It is an ordered item whose number is 1.

An ordered nested item with another number, or an empty nested item, would otherwise be text of the
parent: `  3. text` is a paragraph line. DocSight writes a blank line before such an item, so it
parses as a list item. The parent item then renders as a loose item, and the text does not change:

```markdown
- parent

  3. third
  4. fourth
```

Why: DocSight writes each separator before it reads the later items.

<a id="md-lst-08"></a>**MD-LST-08 Lists after other blocks.** Any block that is not a list ends the list.
- A list that follows continues the counter ([MD-LST-02](#md-lst-02)) but starts a new Markdown list.
- A table, a heading and a code block end the list.
- A paragraph with no output ([MD-DOC-04](#md-doc-04)) is not a block and does not end the list. The
  items on both sides of it are one Markdown list.
- A list item inside a table cell is not a block of the list ([MD-TBL-05](#md-tbl-05)), but it steps
  the counters.

<a id="md-lst-09"></a>**MD-LST-09 Adjacent distinct lists.** When two lists with a different `numId` or marker kind
follow each other with no block between them, DocSight writes them so that a Markdown parser does not
merge them.
- The marker kind is *bullet* (a plain bullet, or a literal marker, which is a bullet with a label) or
  *ordered* (a native number).
- Two adjacent lists of the same kind with a different `numId` use different marker characters. Bullet
  lists alternate `-` and `*`. Ordered lists alternate `.` and `)`. A blank line separates them.
- A bullet list and an ordered list never merge, so a list of the other kind starts again with `-` or
  `.`.
- The rule holds at every depth. Two lists that follow each other inside one parent item are adjacent.
  A nested list that starts in a new parent item starts again with `-` or `.`.
- A text box ([MD-SPC-01](#md-spc-01)) ends the list around it. The list in the box and the list after
  the box are adjacent lists. The marker alternates on both sides of the box, for
  bullet and ordered lists, with the same or a different `numId`.
- A block between two lists, such as a paragraph of the text box, ends the adjacency.

Why: a Markdown parser merges adjacent lists that use the same marker, and the second list then loses
its start number.

```markdown
1. Two-one

10) Ten-start
```

<a id="md-lst-10"></a>**MD-LST-10 Empty items.** An empty item keeps its marker and its number (`-` alone, `3.` alone).
- An item is empty when its paragraph has no text, only white space, or only text that DocSight drops
  ([MD-DOC-05](#md-doc-05)).
- An empty item is a block ([MD-ORD-02](#md-ord-02)).
- An empty list item in a table cell has no marker ([MD-TBL-05](#md-tbl-05)). This also applies in a
  layout container ([MD-TBL-08](#md-tbl-08)), because its content comes from its cell.
- A numbered paragraph that a text box, a display equation, a chart or a SmartArt diagram splits, and
  that has no text of its own after DocSight writes the block, is not an empty item. It writes no item,
  and it steps its counter ([MD-SPC-01](#md-spc-01)).

<a id="md-lst-11"></a>**MD-LST-11 Large numbers.** An ordered number above 999999999 renders as a literal marker,
`- <number>. text` ([MD-LST-03](#md-lst-03)).
- DocSight escapes the marker like any literal marker, so the output is `- 1000000000\. text`. Without
  the backslash, a parser reads `1000000000. text` as a nested list.
- Every item whose number is above 999999999 takes this form, whatever the number of the item before
  it.

Why: CommonMark limits list numbers to nine digits.

<a id="md-lst-12"></a>**MD-LST-12 Tables in list items.** Removed. A list item never contains a table.
- In a `.docx` file a table is never a numbered paragraph, and any table ends the list
  ([MD-LST-08](#md-lst-08)).
- A table inside a text box in an item is an ordinary block of the container, not a block of the item
  ([MD-LST-06](#md-lst-06)).

<a id="md-lst-13"></a>**MD-LST-13 Numbering from paragraph styles.** A paragraph style can carry `numPr`, and DocSight
applies it as follows:
- A direct `numPr` on the paragraph merges with the `numPr` of the style, property by property.
- The `numId` of the style selects the list. It is the first `numId` along the `basedOn` chain of the
  style. The value 0 switches numbering off. DocSight ignores an `ilvl` in the `numPr` of the style.
- The level is the direct `ilvl` of the paragraph when it has one. Otherwise DocSight uses the level
  whose `w:pStyle` names the paragraph style. If no level names it, DocSight uses the level that names
  the nearest style in its `basedOn` chain. If no level names any of them, the level is 0. This also
  holds when the direct `numPr` gives the `numId`.
- A paragraph whose style has a numbered heading level follows the heading rules
  ([MD-BLK-04](#md-blk-04)).

<a id="md-lst-14"></a>**MD-LST-14 Indirect and overridden definitions.** DocSight resolves `numStyleLink` and
`w:lvlOverride` as Word does.
- A definition that has `numStyleLink` takes its levels from another definition. DocSight follows the
  link from the abstract definition to the numbering style, then to the `numId` in the `numPr` of that
  style, then to the definition of that `w:num`. DocSight follows a chain of such links.
- If the numbering style has no `numId`, the definition whose `w:styleLink` names the style holds the
  levels.
- A link that leads nowhere, and a chain with a cycle, leave the definition with its own levels.
  DocSight never fails on them.
- The counters belong to the definition that holds the levels ([MD-LST-02](#md-lst-02)).
- If several definitions or instances have the same id, the last one wins.
- A `w:lvlOverride` with a nested `w:lvl` replaces the level. In that replacement `lvl`, `start` and
  `lvlRestart` have no effect. Only `startOverride` changes the start
  ([MS-OI29500](https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/8f145055-5422-4df0-933d-e67a81c633cd)
  section 17.9.25).

## 5. Tables

<a id="md-tbl-01"></a>**MD-TBL-01 Format.** Every table renders as a GFM pipe table.
- Each row is `| cell | cell |`, with one space on each side of the cell text.
- An empty cell is `|  |`.

```markdown
| Name | Qty |
| --- | --- |
| Bolt | 4 |
```

<a id="md-tbl-02"></a>**MD-TBL-02 Header row.** DocSight chooses the header row in this order:
1. If the first row has `trPr/tblHeader`, that row is the header. A value of `0`, `false`, `off` or
   `none` switches the marker off. Only the first row can be a header, also when Word marks more rows.
2. If the first row has no marker, DocSight promotes it when all of these conditions are true. The
   checks read the plain text of the cells. A cell with a heading, a list item, a display equation or
   a nested table has no plain text.
   - The table has at least two rows (after [MD-TBL-04](#md-tbl-04)). The first row has no cell with a
     span, and no vertical merge reaches the second row from it.
   - The first row has the most common width of the next 50 rows. Fills and spans count as columns. If
     two widths are equally common, the wider one counts.
   - The last column with text in the 51 rows is not past the last column of the first row. Every label
     in the columns up to it has text, has one line, and differs from the labels before it (compared in
     lower case). The first column can be empty, as in an index column. When no label has plain text,
     the first row is promoted only if all of its cells are empty. A first row whose only content is a
     heading, a list item, a display equation or a nested table is therefore not promoted.
   - The columns decide. A column is *typed* when at least 9 of 10 of its non-empty cells below the
     label have one type. DocSight checks the types in the order number, boolean, date, text. A typed
     column of numbers, booleans or dates under a text label votes for the header. Such a column under
     a label that is not text votes against it. When any column voted, the first row is the header if
     more columns voted for it than against it.
   - When no column voted, a label that recurs among the cells below it in its column makes the first
     row data. Otherwise the first row is the header when every label has at most 64 characters.
3. Otherwise the header is an empty row of `|  |` cells, followed by `| --- |`.

The types are:
- number: an optional sign and `%` suffix, digits with `,`, `_` or space as separators, either decimal
  mark, and an exponent;
- boolean: `true`, `false`, `yes`, `no`, in any case;
- date or time: three numeric parts separated by `-`, `/` or `.`, with an optional time, or a clock
  time alone;
- text: everything else.

If a table is larger than the table buffer, DocSight decides the header on the rows in the buffer
([MD-LIM-03](#md-lim-03)).

<a id="md-tbl-03"></a>**MD-TBL-03 Merged cells.** A merged cell renders its content once, and the cells it covers
render as empty cells.
- A cell with `gridSpan` N renders its content in the first column. The N-1 covered columns render as
  empty cells. DocSight does not repeat spans.
- A `vMerge` continuation cell renders as empty. It covers its cell only when the row above has a cell
  in the same grid column. Otherwise (the first row, or a shorter row above) the cell starts a merge,
  and DocSight keeps its content.
- DocSight matches merges by grid column index, so `gridBefore` and `gridAfter` shift the cells
  correctly.
- A covered cell has no content. DocSight drops its paragraphs and nested tables.
- A legacy `hMerge` continuation cell folds into the cell that starts the merge. DocSight appends its
  content to the origin cell, separated by `<br>`, and renders the covered column as an empty cell.

DocSight lays out at most 1000 grid columns:
- A `gridSpan`, `gridBefore` or `gridAfter` above 1000, or a value that does not fit an integer, counts
  as 1000.
- A value that is not a number counts as 1 for `gridSpan` and 0 for the others.
- In a row with cells past column 1000, DocSight folds their text into the last column, separated by
  `<br>`.

```markdown
| Wide |  | End |
| --- | --- | --- |
| a | b | c |

| legacy start<br>legacy cont |  |  |
```

The first table is the output for a first row that has `tblHeader`. Without the marker, a first row
with a merged cell is not a header ([MD-TBL-02](#md-tbl-02)), so the header is empty.

<a id="md-tbl-04"></a>**MD-TBL-04 Trailing blank rows and columns.** DocSight removes trailing blank rows and columns.
- It removes trailing rows whose cells are all empty, also when a span or a merge covers them.
- It removes trailing columns that are completely empty and that no span covers.
- Blank rows and columns inside the table stay.
- A trailing row or column that holds only text that DocSight drops (such as hidden text) is blank.
- A table that has no content after this removal produces no output.

<a id="md-tbl-05"></a>**MD-TBL-05 Cell flattening.** A cell is one line. DocSight flattens each block in the cell as
follows:

| Block in cell | Output |
|---|---|
| Paragraph | inline content |
| Heading | `**text**` |
| List item | `• text` (bullet), `3. text` (decimal), or the escaped literal marker followed by a space, such as `iv. text` or `1.2 text`; one line per item |
| Nested table | one line per non-empty row, cells joined with ` / `. A cell that is empty, or covered by a span or merge, stays in the line as an empty slot, so that values keep their columns. The blocks of a nested cell are joined with `<br>`. |
| Code block | one code span |
| Math block | inline math ([MD-MTH-02](#md-mth-02)) |
| Block quote | its blocks flattened |
| Rule | nothing |

DocSight joins the flattened lines of a cell with `<br>`:
- It trims white space at both ends of each line and removes empty lines.
- A heading in a cell is bold text, whatever its level.
- The blocks of a cell are one inline container. When DocSight escapes a delimiter, it also looks at
  the earlier blocks of the cell. It escapes every backtick, and it escapes the characters that could
  close an opener of an earlier block ([MD-ESC-03](#md-esc-03)).

Code in a cell becomes code spans:
- The delimiter of a code span is the shortest run of backticks that is longer than every backtick run
  in the content. If the content starts or ends with a backtick, one space pads each side.
- Newlines in code become spaces, and a TAB becomes a space.
- The code of adjacent code paragraphs in a cell is one span. DocSight writes it at the next block of
  another kind, or at the end of the cell. DocSight trims the content at both ends.
- Code that is longer than the paragraph buffer becomes one span for each piece. A piece ends at the
  last line end in the buffer, or at the end of the buffer. Each piece is a further block of the cell,
  so the piece boundaries depend on the buffer size, as in [MD-LIM-03](#md-lim-03).

A paragraph is a list item when the numbering rules make it one ([MD-LST-01](#md-lst-01),
[MD-LST-13](#md-lst-13)). The marker and the counters are the same as for a list item outside a table
([MD-LST-02](#md-lst-02)):
- A bullet level gives `• `.
- A decimal level with the default marker gives its number and a dot (`3. `).
- Every other marker gives its literal marker, escaped as text in a table cell
  ([MD-LST-03](#md-lst-03), [MD-LST-04](#md-lst-04)).
- A cell has no nesting, no indent and no alternating markers.
- An item with no text in a cell writes nothing, not even its marker, but it still steps the counters.

<a id="md-tbl-06"></a>**MD-TBL-06 Line breaks in cells.** A hard break in a cell is `<br>`. A raw newline never appears
in a cell.

<a id="md-tbl-07"></a>**MD-TBL-07 Pipes in cells.** DocSight escapes `|` in a cell so that it does not end the cell.
- In text, `|` is `\|`.
- In code spans, `|` is also `\|`. DocSight doubles a run of backslashes before the pipe so that the
  escape holds.
- Link destinations encode `|` as `%7C` ([MD-LNK-02](#md-lnk-02)).

<a id="md-tbl-08"></a>**MD-TBL-08 Layout tables.** DocSight writes the content of a layout container as normal blocks,
not as a pipe table.
- A layout container is a table with exactly one row, one cell, a grid of at most one column, and no
  span or fill.
- Merge markers (`vMerge` or `hMerge`, start or continuation) on that cell do not make the table a data
  table, because they do not change what the reader sees. The cell is one box with nothing to merge with.
- A table with more than one cell always renders as a data table. So does a table whose grid has two
  or more columns.
- DocSight knows that a table is a layout container only when the table ends. While the table is a
  candidate, DocSight keeps the first cell twice: as the text of a cell, and as normal blocks. If the
  table gets a second cell or a second row, it is a data table, and DocSight drops the normal blocks.
- A nested table inside a layout container is written as paragraphs, one for each non-empty row, in
  the form of [MD-TBL-05](#md-tbl-05). The reason is that DocSight flattens the nested table before it
  knows that its container is a layout container.

If the first cell is larger than the table buffer ([MD-LIM-03](#md-lim-03)):
- If the table grid has one column, DocSight unwraps the table. It writes the cell content as normal
  blocks as it reads them, and it also writes the content of every later cell of the table as normal
  blocks. A nested table that DocSight reads after this point is a normal table.
- If the grid has more than one column, or no grid, DocSight renders a normal pipe table. The cell
  content follows [MD-TBL-05](#md-tbl-05).

Why: a one-cell table frames its content, so the content reads better as normal blocks.

<a id="md-tbl-09"></a>**MD-TBL-09 Blank lines around tables.** DocSight always separates a table from adjacent blocks
with a blank line, because GFM ends a table at the first line without a pipe.

## 6. Special content

<a id="md-spc-01"></a>**MD-SPC-01 Text boxes.** DocSight writes the content of a text box (`w:txbxContent`) as
blocks at the position of its drawing, in document order.

- DocSight reads text boxes in DrawingML and VML, also in a group shape, from `w:drawing`, `w:pict`
  and `w:object`.
- DocSight does not adjust the spaces around the drawing, so a double space can remain where the box
  was.

These rules decide the output:

1. **A text box that writes no block changes nothing.** The paragraph that holds the box is the
   *anchor paragraph*. A box that writes no block does not split it. The anchor paragraph stays one
   paragraph, with the text on both sides of the box. These boxes write no block:
   - a box with no paragraphs, or with only empty paragraphs;
   - a box with only white space;
   - a box with only text that DocSight drops ([MD-DOC-05](#md-doc-05)).

   Two cases are exceptions:
   - A box whose table has no visible content writes a table, so it splits the anchor paragraph. DocSight starts a
     table when the table begins, before it knows whether a cell shows anything. A box that is not shown (rule 6)
     writes no table and does not split the paragraph.
   - DocSight writes an anchor paragraph with more than 4096 bytes of text, 128 items, or 8192 bytes of link
     destinations before the box without waiting to see whether the box has content. This keeps the held anchor text
     bounded. An empty box then still splits such a paragraph. The limits count what the document holds and do not
     depend on buffer sizes ([MD-ORD-03](#md-ord-03)).
2. **A text box that writes a block splits the anchor paragraph.**
   - DocSight first writes the text of the anchor paragraph before the box, as a block of its own.
   - The blocks of the box follow.
   - The text of the anchor paragraph after the box starts a new block.
   - DocSight writes a box in a group shape, and several boxes in one paragraph, in document order.
     The text between two boxes is a block of its own.
3. **The kind of the anchor paragraph goes to its first block.**
   - If the anchor paragraph is a heading ([MD-BLK-03](#md-blk-03)) or a list item
     ([MD-LST-06](#md-lst-06)), the first piece that writes a block gets the heading level or the list
     marker. Every later piece is an ordinary paragraph.
   - A numbered anchor paragraph that a text box splits and that has no text of its own writes no
     item, not even an empty one ([MD-LST-10](#md-lst-10)). It still steps its counter.
4. **A text box belongs to the container of its anchor paragraph.**
   - The blocks go to the body, to a table cell, to an unwrapped layout table
     ([MD-TBL-08](#md-tbl-08)), or to the text box around it.
   - In a table cell the blocks are further blocks of the cell ([MD-TBL-05](#md-tbl-05)). A table
     inside the box is a nested table in the cell.
   - A list in a box is a list of its own. It does not continue a list around the box, and a list
     after the box does not continue it ([MD-LST-08](#md-lst-08)).
   - The list counters are shared ([MD-LST-02](#md-lst-02)). They advance in output order, so the content of a box
     that DocSight writes before its anchor paragraph numbers first.
   - The list of the box and the list around it are adjacent lists with no block between them. So
     [MD-LST-09](#md-lst-09) gives them different markers on the two sides of the box.
5. **A link ends where the paragraph is split.** The text after the box is plain text, not link text
   ([MD-LNK-03](#md-lnk-03)). A box that writes nothing leaves the link whole.
6. **DocSight drops a text box and its content when its anchor is not shown.** This applies when:
   - the run that holds the drawing is hidden ([MD-DOC-05](#md-doc-05));
   - the drawing is in a deleted table row ([MD-SPC-04](#md-spc-04));
   - the drawing is in another box that DocSight drops.

   DocSight does not read a drawing in deleted text ([MD-SPC-04](#md-spc-04)). A field instruction,
   a table of contents, a placeholder, and a check box control do not hide a box.
7. **A text box can nest in another text box,** to a depth of eight. A ninth level causes a
   `LimitExceeded` error ([MD-LIM-05](#md-lim-05)).
8. **A frame is an ordinary paragraph.** DocSight writes a paragraph with `w:framePr` at its position
   in the source, like any other paragraph.

A drawing that contains a text box writes nothing else ([MD-SPC-11](#md-spc-11)). For
`mc:AlternateContent`, [MD-SPC-12](#md-spc-12) selects one branch, so text does not appear twice.
By default, DocSight does not read headers, footers and comments, so it does not read their text boxes
([MD-DOC-05](#md-doc-05)). With `IncludeHeadersAndFooters` or `IncludeComments`, a text box there follows these rules.

```markdown
Before the box

Text in the box

After the box
```

The anchor paragraph above holds "Before the box", a text box with one paragraph, and "After the
box".

<a id="md-spc-02"></a>**MD-SPC-02 Content controls.** A content control (`w:sdt`) is transparent at
block, inline, row and cell level: DocSight writes its content (`sdtContent`) and ignores its
properties (`sdtPr`).

- The only property that DocSight reads is the check box state ([MD-SPC-03](#md-spc-03)).
- A `w:sdt` that wraps `w:tr` elements is also transparent. DocSight writes the rows inside it.
- A table-of-contents content control follows [MD-SPC-07](#md-spc-07).
- A control with `w:showingPlcHdr` shows only its prompt text, such as `Click here to enter text.`.
  A reader sees that text, so DocSight writes it as content: the text with its run formatting, and
  the text boxes, images and note references that it holds.

DocSight marks the placeholder text, so that a reader can tell an unfilled field from content that a
person wrote:

```markdown
Name: <!-- placeholder -->Click here to enter text.<!-- /placeholder -->
```

- **Markers are HTML comments in one block.** A marker pair stays inside one paragraph and one table
  cell. It never crosses a block boundary.
  - A block-level control that holds several paragraphs gets a pair in each paragraph that has
    placeholder text.
  - A text box starts a new block. So a pair also ends where a text box starts, and the text after
    the box opens a new pair ([MD-SPC-01](#md-spc-01)).
- **Marker position.** The start marker goes before the first text that is not white space. The end
  marker goes after the last text of the control in that paragraph.
  - The run formatting of the text stays inside the pair:
    `<!-- placeholder -->**hint**<!-- /placeholder -->`.
  - Like an anchor, a marker is not part of the text for the emphasis and escaping rules
    ([MD-LNK-04](#md-lnk-04)). It does not change the white space around the words
    ([MD-LNK-05](#md-lnk-05)).
  - A marker inside link text goes before the link.
- **A start marker at the start of a line.** When the start marker would begin an output line,
  DocSight writes it on a line of its own, directly before the line with the text, with no blank
  line between.
  - The text line follows the HTML block, so it is a paragraph line of the same paragraph, list item
    or quote.
  - The text line starts with the continuation prefix of the paragraph: the spaces that hold it in its
    list item, and `> ` in a quote.
  - The end marker stays inline.
  - The escaping rules read the marker as absent, so DocSight escapes the text line as the first line
    of a paragraph.
  - A marker that is not at the start of a line stays inline.
  - This applies to the first line of a paragraph, a list item and a quote.

  Why: in CommonMark, a line whose content starts with `<!--` is an HTML block that ends on that
  line, so a renderer shows the rest of the line without reading Markdown in it, and emphasis markers
  and backslash escapes appear as written.

  ```markdown
  <!-- placeholder -->
  Insert Project/Site Name<!-- /placeholder -->

  - <!-- placeholder -->
    Pick one<!-- /placeholder -->

  > <!-- placeholder -->
  > Quoted hint<!-- /placeholder -->

  Name<!-- placeholder -->\
  Enter name<!-- /placeholder -->
  ```

  - **After a hard break.** The line after a hard break cannot start with the comment: an HTML block
    interrupts the paragraph, and the backslash of the break then becomes literal text. So a start
    marker for text that follows a hard break goes before the break, at the end of the previous
    line. The last example shows this.
  - **In a table cell and in a heading** the marker stays inline, because the `| ` or `# ` before it
    keeps the line from starting with the comment. A table with one cell is a paragraph and follows
    the rule above.
- **No marker.** DocSight writes no marker for:
  - a control that has no `w:showingPlcHdr`, or has `w:showingPlcHdr w:val="0"`, because it is
    filled in;
  - a placeholder with no visible text, or with white space only;
  - a placeholder that holds only an image with no alt text, or only a check box;
  - a code block, because its text is literal.
- **Marker limit.** A paragraph holds at most 32 markers. DocSight keeps two places for the pair of a
  placeholder, so a start marker always has its end marker.

<a id="md-spc-03"></a>**MD-SPC-03 Checkboxes.** DocSight writes a check box as `[x] ` when it is
checked and `[ ] ` when it is not checked, followed by the content of the control.

- This applies to a `w14:checkbox` content control and to a legacy form-field check box
  (`w:ffData/w:checkBox`).

The state of a `w14:checkbox` comes from `w14:checked`, with one exception:

- When the visible content of the control is exactly one character, and that character equals the
  symbol of one state, the symbol decides the state.
  - The symbol of a state is the `w14:val` (a hexadecimal code point) of `w14:checkedState` or
    `w14:uncheckedState`.
  - If an element or its `w14:val` is absent, the default of MS-DOCX applies: U+2612 for checked and
    U+2610 for unchecked.
  - DocSight first maps a `w:sym` character in the content to Unicode, as in other text
    ([MD-INL-08](#md-inl-08)).
- If the content is empty, has more than one character, or matches neither symbol, `w14:checked`
  decides.
- DocSight does not write the content of a `w14:checkbox` control, which is its glyph, so the state
  appears once.

Why: Word shows the symbol, so a `w14:checked` value that disagrees with it is stale, and DocSight
must not write a selection that the reader does not see.

The state of a legacy check box comes from `w:checked`, or from `w:default` if `w:checked` is
absent.

```markdown
[x] Terms accepted
[ ] Send me updates
```

<a id="md-spc-04"></a>**MD-SPC-04 Tracked changes.** DocSight writes the accepted view, which is what
Word shows after Accept All.

- DocSight keeps `w:ins` and `w:moveTo` content.
- DocSight ignores `w:del`, `w:moveFrom`, `w:delText`, and all `*Change` property history elements.
- A hyperlink whose text is all deleted writes nothing. DocSight does not write its destination in place of the text
  ([MD-LNK-03](#md-lnk-03)).
- **Deleted paragraph mark.** If a paragraph mark has a tracked deletion (`w:del` in `w:pPr/w:rPr`),
  DocSight merges the paragraph with the next one.
  - The content of the paragraph with the deleted mark joins the following paragraph.
  - The merged paragraph takes the properties of the paragraph whose mark stays (the later one):
    style, heading level, numbering, and so on.
  - A chain of such paragraphs merges into the last paragraph of the chain.
  - A paragraph with a deleted mark and no following paragraph in its container is an ordinary
    paragraph. This is the case for the last paragraph in a cell, text box or note, and for a
    paragraph before a table.
  - DocSight holds the chain in the paragraph buffer. If the chain fills the buffer, DocSight writes
    the content so far as a paragraph, with the properties of the latest paragraph that it has read.
    The chain continues in a new block ([MD-LIM-02](#md-lim-02)).
- **Deleted table row.** If a table row has a tracked deletion (`w:del` in `w:trPr`), DocSight writes
  no row and drops its text. The row does not count for the grid, for the header, or for vertical
  merges. Its numbered paragraphs step no list counter ([MD-LST-02](#md-lst-02)).

<a id="md-spc-05"></a>**MD-SPC-05 Fields.** DocSight writes the cached result of a field (the runs
between `separate` and `end`) and ignores the instruction, for complex fields and `w:fldSimple`
alike.

- `HYPERLINK` produces a link ([MD-LNK-01](#md-lnk-01), [MD-LNK-04](#md-lnk-04),
  [MD-LNK-07](#md-lnk-07)).
- A `PAGEREF` result (a page number) stays as text, also inside a table of contents
  ([MD-SPC-07](#md-spc-07)).
- A field with no `separate` and no result produces nothing. Its instruction text never appears.
- DocSight tracks nested fields on a stack.
- DocSight drops a note reference in the instruction of a field. The note that it names stays, as a
  note that nothing refers to, and DocSight writes its definition ([MD-NOTE-01](#md-note-01),
  [MD-NOTE-02](#md-note-02)). DocSight writes a note reference in the result.

Field state across paragraphs:

- **Result.** The result state continues across paragraphs, as in Word. The result of a `TOC` field
  covers many paragraphs ([MD-SPC-07](#md-spc-07)), and DocSight applies the field to all of them
  until its `end`.
  - A link cannot span blocks. DocSight closes a `HYPERLINK` link at the end of the paragraph where
    its `separate` occurs. Later paragraphs of the same result are plain text.
- **Instruction.** The instruction state ends with its paragraph. DocSight drops the text of an
  instruction and of any field result nested in it.
- **Abandoned field.** A field that is still in the instruction state at the end of its paragraph
  (it has a `begin` and no `separate` in that paragraph) is *abandoned*. DocSight drops it.
  - An abandoned field holds nothing. It does not hide the paragraphs after it, and it does not count
    against the field-stack limit ([MD-LIM-05](#md-lim-05)).
  - DocSight ignores a later `separate` or `end` that belongs to the abandoned field.

Why: a field with a missing `separate` then cannot hide the rest of the document.

<a id="md-spc-06"></a>**MD-SPC-06 Transparent wrappers and ruby text.** `w:smartTag`, `w:customXml`,
`w:bdo`, and `w:dir` are transparent: DocSight writes their content.

- For `w:ruby`, DocSight writes only the base text (`rubyBase`) and drops the guide text.

<a id="md-spc-07"></a>**MD-SPC-07 Table of contents.** DocSight writes a table of contents as plain
paragraphs, or as list items if the paragraph has list numbering.

- This applies to the result of a `TOC` field, and to the content of a `w:sdt` with
  `docPartGallery` = `Table of Contents`.
- Each entry is one paragraph. It is never a heading ([MD-BLK-01](#md-blk-01)).
- DocSight keeps the page number: the result of a `PAGEREF` field inside the table of contents stays
  as text, as it does outside it ([MD-SPC-05](#md-spc-05)).
- The link of an entry is an internal link like any other ([MD-LNK-04](#md-lnk-04)). The fragment is
  the bookmark name, and the link names its bookmark.
- A table of contents comes before its headings. The bookmark of a heading that an entry points at
  still gets its `<a id>` anchor in the same pass.

```markdown
[Privacy notice 4](#_Toc123)

# <a id="_Toc123"></a>Privacy notice
```

The state of a `TOC` field follows [MD-SPC-05](#md-spc-05):

- Its result continues across the paragraphs of the entries.
- A field that has no `separate` is abandoned at the end of its paragraph, so it cannot hide the rest
  of the document.
- A link closes at the end of its entry.

<a id="md-spc-08"></a>**MD-SPC-08 Charts.** DocSight writes a chart (`c:chart`) as two blocks, from
the cached values in the chart part:

1. **Title.** A paragraph with the chart title in bold.
   - The title is the text of the first `c:title` of the part. When the chart has no title of its
     own, this is the title of an axis.
   - The text is the text of each `a:p` that has text, joined by one space. When no `a:p` has text,
     it is all text of the element.
   - DocSight cleans the text as in [MD-INL-06](#md-inl-06). It keeps at most 1 KiB, truncated at a
     code point boundary.
   - DocSight omits the paragraph if the chart has no title.
2. **Table.** A table with one header row.
   - The first header cell holds the title of the first category axis (`c:catAx`), or stays empty.
   - The other header cells hold the series names: the first `c:v` under the `c:tx` of each `c:ser`.
   - Each following row holds one category and the value of each series for it.
   - The header row is marked, so the header rules of [MD-TBL-02](#md-tbl-02) do not run.

Points and rows:

- A point is a `c:pt` with an index (`idx`) and a `c:v` text. A `c:v` outside a `c:pt` is not a
  point. For two points with the same index, the first one counts.
- The rows are the categories (`c:cat`) of the first series that has a point, in the order of their
  index. The table has as many rows as the highest index plus one.
- A value goes in the row of its own index. A series with fewer values leaves empty cells.
- DocSight does not write a row in which every cell is empty.
- If the chart has no series or no categories, DocSight omits the category table. A scatter or bubble
  chart (`c:xVal`) has no categories, so it has no category table. Its points are a table of their own
  ([MD-SPC-13](#md-spc-13)).
- The title of a linked chart is its cached text. The `c:f` formula of the title is not part of it.
- DocSight does not read `c:f` formula references, `cx:chart`, or the layout of the chart.
- DocSight writes a cached number by its format code ([MD-SPC-14](#md-spc-14)).

Limits:

- The table has at most 128 rows and 32 series.
- A cell holds at most 256 bytes, truncated at a code point boundary.
- The cells of one chart hold at most 64 KiB of text.
- DocSight drops what is beyond these limits. The limits keep a chart table inside the table buffer,
  so a chart table never overflows ([MD-LIM-03](#md-lim-03), [MD-LIM-01](#md-lim-01)). A line counts the
  rows that were dropped ([MD-SPC-15](#md-spc-15)).

Reading the part:

- DocSight reads the part when the drawing ends, and writes nothing while it reads.
- A part that is damaged, or that ends inside an element, writes nothing, and the paragraph that holds
  the drawing stays whole. The
  same applies when the budget of [MD-LIM-08](#md-lim-08) is spent, and to a chart that has neither
  title nor table.
- The part is the target of the relationship that `c:chart@r:id` names. DocSight looks it up in the
  relationships of the part that holds the drawing (the main part or a notes part). The relationship
  must be internal and of the kind `chart`. Otherwise the drawing writes nothing.

Position:

- The chart is a drawing of [MD-SPC-11](#md-spc-11). The rule for text boxes
  ([MD-SPC-01](#md-spc-01)) decides whether it is shown. A hidden run or a deleted table row drops
  it, and DocSight does not open the part.
- DocSight writes the blocks where a text box would be. They split the paragraph that holds the
  drawing, and they are not nested in a list item ([MD-LST-06](#md-lst-06)).
- In a table cell, the chart table is flattened as a nested table ([MD-TBL-05](#md-tbl-05)).
- In a note definition, the blocks are indented with the definition.
- A note whose only content is a chart is not blank when the relationship names a part of the
  package ([MD-NOTE-02](#md-note-02)).

```markdown
**Quarterly Widgets**

| Quarter | Widgets |
| --- | --- |
| Q1 | 10 |
| Q2 | 14 |
```

<a id="md-spc-09"></a>**MD-SPC-09 SmartArt.** DocSight writes a SmartArt diagram as a flat bullet
list, with one item for each point (`dgm:pt`) of the diagram data part that has text (`dgm:t`), in
data order.

- The text of a point is all text under its first `dgm:t`, with no separator between its paragraphs.
- DocSight cleans the text as in [MD-INL-06](#md-inl-06). A point whose text is blank has no item.
- DocSight writes no list if no point has text.
- The list holds at most 1,024 items. An item holds at most 1 KiB, truncated at a code point
  boundary.
- DocSight does not write the alt text of the drawing.
- The data part is the target of the relationship that `dgm:relIds@r:dm` names. DocSight looks it up
  in the relationships of the part that holds the drawing (the main part or a notes part). The
  relationship must be internal and of the kind `diagramData`. Otherwise the drawing writes nothing.

Position:

- The rule for text boxes ([MD-SPC-01](#md-spc-01)) decides whether the drawing is shown. A hidden
  run or a deleted table row drops it, and DocSight does not open the part.
- DocSight writes the list where a text box would be. It splits the paragraph that holds the drawing,
  and it is not nested in a list item ([MD-LST-06](#md-lst-06)).
- In a table cell, each item is a line with `•` ([MD-TBL-05](#md-tbl-05)).
- In a note definition, the list is indented with the definition.
- A note whose only content is a diagram is not blank when the relationship names a part of the
  package ([MD-NOTE-02](#md-note-02)).

Damaged and large parts:

- A diagram part that is damaged after some points keeps the points before the damage.
- A part that passes the size limit or the inflate ratio of [MD-LIM-05](#md-lim-05) stops the
  conversion with a `LimitExceeded` error.
- When the budget of [MD-LIM-08](#md-lim-08) is spent in a part, DocSight keeps the points that it has
  written.

```markdown
- Plan
- Build
- Ship
```

<a id="md-spc-10"></a>**MD-SPC-10 Embedded objects.** DocSight writes a drawing or `w:object` that
contains `o:OLEObject` as one line of plain text, and not as its preview image.

- The text is `Embedded object: <ProgID>`, with the `ProgID` attribute of the object, truncated at
  64 bytes.
  - If the attribute is absent, the text is `Embedded object: object`.
  - If the attribute is empty, the text is `Embedded object:`, because DocSight trims the line.
- If `wp:docPr@descr` is not empty, the alt text replaces this line.
- The line is plain text in the line of its paragraph, with the spacing of
  [MD-LNK-05](#md-lnk-05). DocSight writes it where it writes text.

```markdown
Embedded object: Excel.Sheet.12
```

<a id="md-spc-11"></a>**MD-SPC-11 Drawing order.** DocSight checks a drawing in this order, and the
first match decides the output:

1. text boxes ([MD-SPC-01](#md-spc-01));
2. chart ([MD-SPC-08](#md-spc-08));
3. SmartArt ([MD-SPC-09](#md-spc-09));
4. embedded object ([MD-SPC-10](#md-spc-10));
5. image ([MD-LNK-05](#md-lnk-05)).

- Chart, SmartArt, and embedded-object output appear at the position of the drawing, like text
  boxes.
- The rule for text boxes decides whether a SmartArt drawing is shown. DocSight does not write its
  alt text ([MD-SPC-09](#md-spc-09)).
- DocSight decides when the drawing ends, because the chart, object and image elements come after the
  alt text and the text box in the XML.
- Only the outermost `w:drawing`, `w:pict` or `w:object` of a run is a drawing. DocSight reads a
  drawing inside it as part of it.
- A drawing in a text box is a drawing of its own, inside the content of the box.
- The first `wp:docPr` and the first `a:blip` of the drawing are the ones that count.
- A drawing that holds a chart and a SmartArt diagram writes the chart, in whichever order they
  appear, and reads the first chart relationship.

<a id="md-spc-12"></a>**MD-SPC-12 Alternate content.** For `mc:AlternateContent`, DocSight takes the
first `mc:Choice` whose `Requires` prefixes all name understood namespaces.

- A `Choice` without `Requires` is understood.
- If no `Choice` qualifies, DocSight takes `mc:Fallback`.
- If there is no `Fallback`, DocSight writes nothing.
- The understood namespaces are WordprocessingML, DrawingML (main, picture, chart, diagram),
  WordprocessingDrawing, Markup Compatibility, VML, Office VML, WordprocessingShape (`wps`), and
  WordprocessingGroup (`wpg`).
- DocSight applies the rule at block, paragraph, and run level, and in a drawing too, so it reads a
  text box once ([MD-SPC-01](#md-spc-01)).

<a id="md-spc-13"></a>**MD-SPC-13 Scatter and bubble tables.** A series that has `c:xVal` and `c:yVal` (and for a
bubble chart `c:bubbleSize`) is written as a table of its own, after the category table when the chart has one.
It has the same position, header marking and limits as the table of [MD-SPC-08](#md-spc-08).

- The header cells are the English words `Series`, `x` and `y`, and `size` when a series has size points. They are
  not text of the file.
- Each point is a row. The first cell is the name of its series (the first `c:v` under its `c:tx`), or empty. The
  points of x, y and size that have the same `idx` in a series are one row, and a point that is missing leaves its
  cell empty. For two points with the same index in one list, the first one counts.
- The series come in the order of the part. The rows of a series come after the rows of the series before it, and
  the rows that no point of a series reaches are closed up, so a series with a gap in its indexes or a huge index
  does not use the rows of the next series. A row without any text is not written.
- A series that also has categories or values is a category series, whatever the order of its parts, and its
  scatter parts are not read. The name of a series is kept in whatever place its `c:tx` is.
- The row of a point is its `idx`, counted from the first row of its series. The table has at most 128 rows for
  all its series, and 32 series; the cell and text limits of [MD-SPC-08](#md-spc-08) hold for it. A point whose row
  is past the 128th, by its `idx` before the rows of a series are closed up, is dropped and counted by
  [MD-SPC-15](#md-spc-15). A point at idx 0 and one at idx 2,000,000,000 use one row, and the second is counted.
- The points of the first scatter part that a series has in the part (`c:xVal`, `c:yVal` or `c:bubbleSize`) are the
  ones that [MD-SPC-15](#md-spc-15) counts. Points past the cap only in a later part are dropped without a count.
- DocSight does not read category levels (`c:multiLvlStrCache`): a chart with several levels is written as before.

```markdown
| Series | x | y |
| --- | --- | --- |
| Plot A | 1.5 | 10 |
| Plot B | 3 | 30 |
```

<a id="md-spc-14"></a>**MD-SPC-14 Chart number formats.** A number of a cache (`c:numCache`, `c:numLit`) is written by
its format code. This holds for values, and for categories, x, y and size that are numbers. A cache of text
(`c:strCache`) is never changed.

- The code is the `c:formatCode` of the cache. A `formatCode` attribute on a `c:pt` wins for that point. A cache
  without a code has the code `General`.
- `General` is the shortest text that reads back as the same double. An exponent from -10 to 20 is written out in
  digits (`6.98914497899174E-05` is `0.0000698914497899174`), and any other exponent stays as it is.
- Other codes that are applied: `0` and `0.0` with any number of zeros after the point (up to 15), `#,##0` and
  `#,##0.00` with any number of decimals, each with a `%` after the number, and each with quoted text before or
  after (`"$"#,##0.00`, `0.0" kg"`, `0%" of total"`). The code is the text that its entities spell, at most 128 bytes,
  and the text rules leave the code as it is: a code with a control character, a no-break space, a soft hyphen, a
  zero-width character, a byte order mark or invalid UTF-8 is not applied, also when a character reference spells it
  (`&#10;`). This holds for the `c:formatCode` element and for the `formatCode` attribute of a point.
- A value is rounded to 15 significant digits, and then half away from zero to the decimals. A percent format
  multiplies by 100 first. The minus sign comes first, before quoted text before the number. A value that rounds to
  zero has no sign. Groups have a comma and the point is a full stop, whatever the culture of the machine.
- Any other code (dates, exponents, sections, conditions, colours, `_` and `\` forms), a text that is no number, and a
  number past the range of the format keep the text of the file. A point whose own code is over 128 bytes keeps its
  text too, and does not take the code of the series.

<a id="md-spc-15"></a>**MD-SPC-15 Chart rows past the cap.** A chart whose category points or scatter points name more rows
than the 128 that DocSight writes is followed by one line that counts the rows that were left out. The line is a
paragraph in bold, in the form of the notice of a cut output ([MD-DOC-06](#md-doc-06)), with `[` escaped as any text:

```markdown
**\[DocSight: 72 more chart rows not written]**
```

- The count is the number of category points whose index names a row past the 128th, plus the points of the first
  scatter part of each scatter series that have no row ([MD-SPC-13](#md-spc-13)). A point at a huge index counts
  once, not by its distance. An index past 2,147,483,647 names a row past the cap.
- The line follows the tables of the chart, inside the blocks of [MD-SPC-08](#md-spc-08), and is written only when
  the count is not zero. A chart that fits its cap has no line.
- Series past the cap of 32 are dropped without a line.

## 7. Equations

<a id="md-mth-01"></a>**MD-MTH-01 Inline.** DocSight writes an `m:oMath` inside a paragraph as `$latex$` at its position,
also when the paragraph holds nothing else.

- **Where DocSight reads it.** DocSight reads an equation inside a link, an inserted run, a content control, a smart
  tag and a simple field result. It does not read an equation inside `w:r`.
- **LaTeX text.** DocSight trims the LaTeX and changes line ends to spaces. It writes a `$` of the LaTeX as `\$`,
  unless a backslash already escapes it.
- **Final backslash.** If the LaTeX ends in a backslash that escapes nothing, DocSight removes that backslash. Such a
  backslash would escape the closing `$`.
- **Table cell.** In a table cell, `|` is `\|`.
- **Digit next to the span.** DocSight writes one space between a digit and the span when the digit is directly before
  the opening `$` or directly after the closing `$` (`94 $\times$ U0`). Without the space, a renderer does not read the
  span as math.
- **Shown.** DocSight shows an equation where it shows the text of its context, as for a run with no properties. It does
  not show an equation in a text box that is not shown, in a deleted row, in a field instruction, or in the content of a
  check box control ([MD-DOC-05](#md-doc-05), [MD-SPC-04](#md-spc-04)). The run before the equation does not change
  this.
- **Code block.** In a code block, the equation is its LaTeX as text.

<a id="md-mth-02"></a>**MD-MTH-02 Display.** DocSight writes an `m:oMathPara` as a math block. It also writes an `m:oMath`
as a math block when the `m:oMath` is a direct child of the body, of a table cell, or of a block-level content control
(not inside a `w:p`):

```markdown
$$
\sum_{i=1}^{n}{x_{i}}
$$
```

- An `m:oMathPara` with several `m:oMath` children gives one `$$` block for each equation. DocSight does not read the
  runs between them (the `w:r` with `w:br` that Word writes).
- An `m:oMathPara` with no `m:oMath` child writes nothing. An equation with empty LaTeX writes no block.
- The LaTeX line has no Markdown escaping. The only change is that a `$` is `\$`, as in [MD-MTH-01](#md-mth-01).
  Because DocSight always escapes `$`, the LaTeX line never holds two adjacent `$`. A LaTeX that ends in `\$\$`
  therefore cannot close the block early.

The position of the equation changes the output:

- **Between blocks.** DocSight writes a display equation outside a paragraph as a paragraph of its own. It comes after
  the paragraph with a deleted mark that comes before it ([MD-SPC-04](#md-spc-04)). An anchor that waits for the next
  block ([MD-LNK-04](#md-lnk-04)) goes to the next paragraph, not to the math block.
- **In a paragraph.** The text before the equation is a block of its own, and the text after it starts a new block.
  - A heading or list item keeps its kind for the first block only.
  - The list does not continue across the equation ([MD-SPC-01](#md-spc-01)).
  - A paragraph that holds only the equation writes no list item ([MD-LST-10](#md-lst-10)).
  - DocSight does not nest the math block in a list item ([MD-LST-06](#md-lst-06)).
  - In a quote paragraph, the equation is a math block with no `>`, and it ends the quote.
  - In a code paragraph, the equation is its LaTeX as text.
- **In a table cell.** The equation is a block of the cell, written as `$latex$` ([MD-TBL-05](#md-tbl-05)).
- **In a note definition.** DocSight indents the lines of the math block with the definition
  ([MD-NOTE-03](#md-note-03)).
- **In an unwrapped layout table.** The equation is a `$$` block ([MD-TBL-08](#md-tbl-08)).

The rules for whether an equation is shown are the same as for an inline equation ([MD-MTH-01](#md-mth-01)). The state
of the context decides, and the run before the equation does not. An equation that is not shown writes nothing and does
not split its paragraph. An equation whose runs are all hidden writes nothing ([MD-MTH-03](#md-mth-03)).

A display block counts as one block ([MD-ORD-02](#md-ord-02)).

<a id="md-mth-03"></a>**MD-MTH-03 Conversion.** DocSight converts OMML (Office Math Markup Language) to LaTeX with these
mappings:

| OMML | LaTeX |
|---|---|
| `m:f` (bar) | `\frac{num}{den}` |
| `m:f type=lin` | `{num}/{den}` |
| `m:f type=skw` | `{}^{num}/_{den}` |
| `m:f type=noBar` | `{num\atop den}` |
| `m:sSup` | `base^{sup}` |
| `m:sSub` | `base_{sub}` |
| `m:sSubSup` | `base_{sub}^{sup}` |
| `m:sPre` | `{}_{sub}^{sup}{base}` |
| `m:rad` | `\sqrt[deg]{e}`; the degree is omitted if `degHide` or empty |
| `m:nary` | operator from `chr` (`\sum`, `\int`, `\prod`, `\bigcup`, ...), then `_{sub}^{sup}{e}`; `\operatorname*{c}` for unknown characters; hidden limits omitted |
| `m:d` | `\left(` ... `\right)`; `begChr`, `endChr`, `sepChr` map to `\{`, `\langle`, `\lceil`, and so on; separators use `\middle`; an empty character becomes `.` |
| `m:m` | `\begin{matrix} a & b \\ c & d \end{matrix}` |
| `m:func` | function name (`\sin`, `\lim`, or `\operatorname{name}`), then `{e}` |
| `m:acc` | `\hat`, `\tilde`, `\bar`, `\dot`, `\ddot`, `\vec`, ... per `chr` (default `\hat`) |
| `m:bar` | `\overline{e}` (pos top) or `\underline{e}` |
| `m:box` | `{e}` |
| `m:borderBox` | `\boxed{e}` |
| `m:phant` | `{e}`, or `\phantom{e}` if hidden |
| `m:groupChr` | `\overbrace`/`\underbrace` per `chr`, otherwise `\overset{chr}{e}` or `\underset{chr}{e}` |
| `m:limLow` / `m:limUpp` | `\underset{lim}{e}` / `\overset{lim}{e}`; inside `m:fName` they become `e_{lim}` / `e^{lim}` |
| `m:eqArr` | `\begin{aligned}` ... `\end{aligned}` when any row has `&`, else `\begin{gathered}` |

- A structure reads the first child of each name (`m:num`, `m:e`, ...), in any order, and ignores its other children.
- `m:d` reads its property element before its children.
- For `m:nary`, `limLoc` `undOvr` on an integral adds `\limits`, and `subSup` on another operator adds `\nolimits`.
- DocSight writes a script base that is one character or one control word without braces.

<a id="md-mth-04"></a>**MD-MTH-04 Text conversion.** DocSight converts the text of an equation to LaTeX with these
rules:

- Greek letters, operators, and relations map to control words (`α` to `\alpha`).
- Math alphanumerics fold to their base letters inside `\mathbf`, `\mathcal`, `\mathbb`, `\mathfrak`, `\mathsf`,
  `\mathtt`, or `\boldsymbol`.
- A run with `m:nor` is `\text{...}`.
- `m:sty` `p` gives `\mathrm`, `b` gives `\mathbf`, and `bi` gives `\boldsymbol`.
- DocSight escapes TeX special characters (`{ } $ % & # _`) and changes each sequence of spaces to one space.
- `\` is `\backslash`, `~` is `\sim`, and `^` is `\hat{}`.
- DocSight does not clean the text of an equation ([MD-INL-06](#md-inl-06) does not apply). A no-break space is `\ `.
  DocSight drops a zero-width space, a function-application mark and a byte order mark.
- DocSight drops a run with `w:vanish` (hidden text), because Word does not display it.

<a id="md-mth-05"></a>**MD-MTH-05 Unknown or invalid equation markup.** DocSight never throws on unknown OMML.

- An unknown `m:` element, and an element of another namespace, gives the LaTeX of its children at its position in the
  equation or in the argument.
- Property elements (`*Pr`), `w:rPr`, `w:pPr`, `w:del` and `m:moveFrom` give nothing.
- Inside `m:r`, DocSight reads only `m:t` and the run properties.
- A bookmark inside an equation gets no anchor ([MD-LNK-04](#md-lnk-04)).
- An equation that converts to empty LaTeX gives no output.

<a id="md-mth-06"></a>**MD-MTH-06 Equation limits.** DocSight writes an equation as plain text when it passes one of
these limits:

- the conversion of the equation needs more than its buffer of 16 KiB;
- the equation nests elements more than 64 levels deep;
- the LaTeX of the equation is longer than 8 KiB.

The plain text holds the LaTeX fragments that DocSight converted so far, then the text of the remaining runs, in
document order, escaped as text. It is not math. DocSight writes the text in its paragraph, for an inline or a display
equation. A display equation outside a paragraph becomes a paragraph of its own.

The plain text follows the rules of hidden text ([MD-DOC-05](#md-doc-05)). DocSight drops the text of a run with a
`vanish` property, and the text of a deleted element or a property element, also when the run or the element comes
after the limit. The plain text does not follow the structure of the equation. After the limit, DocSight cannot tell
that a structure does not take an element as an argument, or that the element repeats an argument. It writes the visible
text of such an element, which the conversion before the limit would have dropped.

## 8. Block ordinal

<a id="md-ord-01"></a>**MD-ORD-01 Definition.** The *block ordinal* of an output block is its 0-based position in the
sequence of top-level output blocks, in the order that DocSight writes them. The first block has ordinal 0, and
`BlockCount` is the number of blocks written. The ordinals identify blocks within one conversion of one document, for example when a caller counts the blocks of
its own output. No DocSight method accepts an ordinal.

<a id="md-ord-02"></a>**MD-ORD-02 What counts.** Each of these counts as one block:
- a paragraph, a heading, a block quote, and a code block (after the merges in [MD-BLK-11](#md-blk-11) and
  [MD-BLK-12](#md-blk-12));
- a display math block ([MD-MTH-02](#md-mth-02));
- a list item at any depth, in document order. A list is not a block, and a nested item counts as an item of its own.
  The other blocks inside an item ([MD-LST-06](#md-lst-06)) belong to that item;
- a table, including a one-cell layout table ([MD-TBL-08](#md-tbl-08)). The blocks inside a table do not count. The
  blocks that DocSight writes for an unwrapped layout table do not count;
- a block from a text box ([MD-SPC-01](#md-spc-01)), from a chart ([MD-SPC-08](#md-spc-08)) or from a SmartArt diagram
  ([MD-SPC-09](#md-spc-09)), when DocSight writes it at the top level. A text box is not a block itself. When a text box
  splits its anchor paragraph, each part that writes a block counts. The blocks in a cell, in an unwrapped layout table,
  and in a note definition do not count;
- a footnote or endnote definition ([MD-NOTE-03](#md-note-03)), in output order after all body blocks;
- with `IncludeHeadersAndFooters`, a block in a header or footer, counted as in the body ([MD-DOC-10](#md-doc-10));
- with `IncludeComments`, a comment item, also a reply ([MD-NOTE-05](#md-note-05)).

These do not count:
- blocks that produce no output ([MD-DOC-04](#md-doc-04));
- content in headers, footers, and comments, by default ([MD-DOC-05](#md-doc-05));
- the wrapper lines of headers, footers and the comment list, and comment marker lines;
- the truncation notice;
- anchors ([MD-LNK-04](#md-lnk-04)).

<a id="md-ord-03"></a>**MD-ORD-03 Stability.** The ordinal of a block depends only on the document and on the reader
options that change content.

- The ordinal does not depend on the chunk size of the input stream, on the size of the output buffers, or on
  `MaxOutputBytes`.
- A block that DocSight writes before a truncation keeps its ordinal.
- These stay one block each: a table that overflows the table buffer, a paragraph that overflows the paragraph buffer, a
  streamed code block (also when a change of the fence writes it in several parts), and a layout table.
- Whether a text box splits its anchor paragraph depends on the document alone. It depends on whether the box writes a
  block, and on the size of the text before the box (the limits in [MD-SPC-01](#md-spc-01)). It does not depend on a
  buffer size, a read size, or `MaxOutputBytes`.

There is one exception. A chain of paragraphs with deleted marks can fill the paragraph buffer
([MD-SPC-04](#md-spc-04)). DocSight then splits the chain, and each part counts as a block.

## 9. Overflow and limits

DocSight converts a document in one streaming pass. It holds one paragraph at a time and one table at a time. Before
the body, it reads small tables from the styles, numbering, relationships and notes parts, and from the comments part
when `IncludeComments` is set. This section lists what each
limit does to the output. A limit never changes the order of blocks. A limit changes block ordinals only in the case
that [MD-ORD-03](#md-ord-03) names.

<a id="md-lim-01"></a>**MD-LIM-01 Summary.** The table lists each limit, its effect on the output, and the rules that
give the details.

| Limit | Effect on output | Rules |
|---|---|---|
| Paragraph buffer: 64 KiB of one paragraph, one code block, or one chain of paragraphs with deleted marks | DocSight writes a longer paragraph in pieces and escapes more characters in each piece except the last. It streams a longer code block and chooses the fence from the start of the content. It splits a longer chain of paragraphs. | [MD-LIM-02](#md-lim-02), [MD-ESC-03](#md-esc-03), [MD-BLK-12](#md-blk-12), [MD-SPC-04](#md-spc-04) |
| Table buffer: 256 rows and 256 KiB of one table | DocSight writes the rest of a larger table row by row and keeps the header and column decisions that it made on the buffered rows. It writes a row that is larger than the buffer cell by cell. | [MD-LIM-03](#md-lim-03), [MD-TBL-02](#md-tbl-02), [MD-TBL-04](#md-tbl-04), [MD-TBL-08](#md-tbl-08) |
| `MaxOutputBytes`: total output bytes | DocSight truncates the output after the last complete unit that fits, then writes a notice. | [MD-DOC-06](#md-doc-06) |
| Equation: 16 KiB of conversion buffer, 64 levels of nested elements, 8 KiB of LaTeX for one equation | DocSight writes the equation as plain text. | [MD-MTH-06](#md-mth-06) |
| Drawing parts: 64 MiB of inflated chart and diagram parts for one conversion, at least 4 KiB counted for each drawing | DocSight stops reading the open part at the limit. Later charts and diagrams write nothing. | [MD-LIM-08](#md-lim-08) |
| Chart table: 128 rows, 32 series, 256 bytes for a cell, 64 KiB of cell text, 1 KiB for a title | DocSight drops later rows, series and text, and a line counts the rows. | [MD-SPC-08](#md-spc-08), [MD-SPC-15](#md-spc-15) |
| SmartArt list: 1,024 items of 1 KiB | DocSight drops later items. | [MD-SPC-09](#md-spc-09) |
| Notes: 16,384 footnotes and endnotes that are not blank | DocSight drops a note beyond the limit and its references. | [MD-LIM-04](#md-lim-04), [MD-NOTE-02](#md-note-02) |
| Comments: 16,384 comments that are not blank | DocSight drops a comment beyond the limit and its markers. | [MD-LIM-04](#md-lim-04), [MD-NOTE-04](#md-note-04) |
| Headers and footers: 64 MiB of inflated header and footer parts and their relationships parts for one conversion, each header and footer part counted twice | DocSight leaves out the part that reaches the limit and every later header or footer part. | [MD-LIM-09](#md-lim-09) |
| Relationships: 4,096 relationships, 256 KiB of ids and targets | DocSight drops later relationships. A link through a dropped relationship is its text only. A dropped target gives no usable destination. | none |
| Drawing text: 4,096 bytes of alt text and 64 bytes of `ProgID` for one drawing | DocSight truncates the alt text and the `ProgID` at a code point boundary. | [MD-LNK-05](#md-lnk-05), [MD-SPC-10](#md-spc-10) |
| Link targets: 8,192 bookmark names | DocSight does not record a new name after the limit. A link to that name later gives no anchor, and a bookmark with that name gets no anchor. Later links to a bookmark that DocSight did not record stay links. | [MD-LNK-04](#md-lnk-04) |
| Anchors in a paragraph: 64 anchors, 1,024 bytes for a name | DocSight does not write an anchor beyond the limit, or an anchor with a longer name. | [MD-LNK-04](#md-lnk-04) |
| Tabs in code: 256 for a paragraph | A tab after the 256th stays a space in code. | [MD-BLK-12](#md-blk-12) |
| Blank code paragraphs: 4,096 bytes of white space that DocSight holds to find out whether a code paragraph is blank | When the held white space passes 4 KiB, DocSight writes it as it is. Blank paragraphs at the end of the block are then written instead of dropped. | [MD-BLK-12](#md-blk-12) |
| Streamed fence: 64 characters for the fence, and at most 96 bytes kept in reserve to close the block | A backtick run longer than 64 in the start of a streamed block does not make the fence longer. | [MD-BLK-12](#md-blk-12), [MD-DOC-06](#md-doc-06) |
| Styles: 4,096 styles, 256 KiB of style ids | DocSight drops later styles. A paragraph or a run with a dropped style has no style. | none |
| Numbering: 1,024 abstract definitions, 4,096 instances, 4,096 level overrides, 256 KiB of level texts and style ids | The conversion fails with a `LimitExceeded` error before any output. | [MD-LIM-07](#md-lim-07) |
| List marker text: 96 bytes of `lvlText`, 64 bytes of marker | DocSight truncates the text at a character boundary, or stops the expansion of the marker. | [MD-LST-04](#md-lst-04) |
| Nesting: 256 levels of nested elements, 256 namespace prefixes in scope, 8 levels of nested text boxes, 64 open fields | The conversion fails with a `LimitExceeded` error. | [MD-LIM-05](#md-lim-05) |
| Part size and inflate ratio: 128 MiB for the main part, the notes parts and the comments part, 32 MiB for other parts, 512 to 1 above 8 MiB | The conversion fails with a `LimitExceeded` error. | [MD-LIM-05](#md-lim-05) |
| Package shape: 4,096 zip entries, 1 MiB of zip directory, 64 MiB of a copied input stream that cannot seek | DocSight rejects the input with a `LimitExceeded` error before any output. | [MD-LIM-05](#md-lim-05) |

The relationship, style and link-target limits work the same way:
- DocSight keeps the entries before the limit and drops every entry after it. The kept entries are therefore the first
  entries of the part, and they do not depend on the size of the dropped entries.
- The conversion goes on, and no public value reports the dropped entries.

<a id="md-lim-02"></a>**MD-LIM-02 Paragraph buffer.** When one paragraph does not fit the paragraph buffer, DocSight
writes it in pieces with these rules:
- **Pieces.** A piece ends at a run boundary outside link text, with all emphasis markers closed. The pieces form one
  paragraph with no blank line between them. At a piece boundary, white space becomes one space. Emphasis does not
  merge across the boundary, so the pieces never join two words and never share a marker.
- **End of a piece.** The text at the end of a piece cannot see the start of the next piece. DocSight therefore escapes
  a final `<`, a final `&`, and a name that reaches the end of the piece (as in `&amp`). Two pieces then never form a
  tag or a character reference together. DocSight treats a final delimiter as if a partner follows.
- **Large link.** If a single link is larger than the buffer, DocSight writes its link text in pieces. Each piece is a
  complete link, closed with `](destination)`. The next piece opens the same destination again, so one source link
  becomes several adjacent links.
- **Large run.** If a single run is larger than the buffer, DocSight ends a piece at the last white space in the run, or
  at a code point boundary if the run has none. DocSight closes the emphasis markers of the run at the end of each piece
  and opens them again in the next piece.
- **Escaping.** A piece that is not the last cannot see the text after it. DocSight therefore assumes a partner for
  every delimiter in such a piece ([MD-ESC-03](#md-esc-03)). It escapes each of the characters `*`, `_`, `~`,
  `` ` ``, `$` and `]` that a later piece could pair with, not only the delimiters of emphasis. The last piece
  searches its own text. The cell and styled-run rules of [MD-ESC-03](#md-esc-03) still apply to it. DocSight escapes a
  `[` that ends a piece, and a `[` that starts a run in the middle of a line, because the text before or after it may
  supply a `^`. All other escaping rules depend only on nearby text and do not change.
- **Code block.** DocSight streams a code block that overflows, with a fence that no line can close. It may write the
  block in parts ([MD-BLK-12](#md-blk-12)).
- **Deleted marks.** A chain of paragraphs with deleted marks splits at a block boundary ([MD-SPC-04](#md-spc-04)).

<a id="md-lim-03"></a>**MD-LIM-03 Table buffer.** DocSight holds a table in the table buffer until the table ends or
passes the buffer. The table buffer holds at most 256 rows and 256 KiB. The 256 KiB count the text of the cells, 32
bytes for each cell and 24 bytes for each row, so a table of many empty cells also reaches the limit.

DocSight writes a table that overflows the buffer row by row. These rules change:
- **Header.** DocSight decides the header on the buffered rows ([MD-TBL-02](#md-tbl-02)). It does not read the 50-row
  window past the buffer. If the first row overflows the buffer, the header is empty, also when Word marks the row as a
  header. Without this, a truncation inside the row could leave a header row without its delimiter row.
- **Trimming.** DocSight does not trim trailing blank rows or columns ([MD-TBL-04](#md-tbl-04)). It writes the table
  even if the table has no content so far.
- **Columns.** The column count is the width of the table grid, or the widest buffered row if the table has no grid. A
  later row with more cells folds the extra cells into the last column, separated by `<br>`. A row with fewer cells gets
  empty cells.
- **Large row.** DocSight writes a single row that is larger than the table buffer cell by cell. The cells that
  DocSight had buffered are one unit, and each later flattened block of a cell is one unit ([MD-DOC-06](#md-doc-06)).
  DocSight keeps space in reserve to close the cell and the row. This happens, for example, when a whole document is in
  one layout cell.
- **Large text.** DocSight does not split a text that is larger than the whole table buffer, unless the text is the line
  of a nested table. DocSight writes a line of a nested row that does not fit the buffer as several blocks of the cell.
  No part ends after a backslash or inside `<br>`.
- **Layout table.** DocSight unwraps a one-column table whose first cell overflows to blocks
  ([MD-TBL-08](#md-tbl-08)). A table with more than one column that overflows is a normal pipe table.

A full table buffer makes one conversion hold about 2 MiB.

<a id="md-lim-04"></a>**MD-LIM-04 Notes table.** Before the body, DocSight reads the notes parts and records each note
that is not blank. It records at most 16,384 notes, footnotes and endnotes together. Blank notes take no record.

If the notes parts hold more notes than the limit, DocSight keeps the first notes that are not blank. The footnotes come
before the endnotes, and each part is in file order. DocSight drops the notes beyond the limit and their references, as
for a blank note ([MD-NOTE-02](#md-note-02)).

With `IncludeComments`, DocSight reads the comments part in the same way into a separate table, with its own limit of
16,384 comments that are not blank. It keeps the first comments in file order and drops the later ones with their
markers ([MD-NOTE-04](#md-note-04)).

<a id="md-lim-05"></a>**MD-LIM-05 Reading limits.** DocSight stops reading and reports a `LimitExceeded` error (see
[Converting Word documents](docsight-converting.md)) in these cases:
- an element nests deeper than 256 levels;
- more than 256 namespace prefixes are in scope at once;
- more than 64 fields are open at once. The count includes the open fields of the body and of every open text box, so a
  text box cannot add fields beyond the limit;
- text boxes nest deeper than eight levels ([MD-SPC-01](#md-spc-01));
- a part is larger than the part-size limit: 128 MiB for the main part, the notes parts and the comments part, 32 MiB
  for other parts;
- a part inflates by more than 512 to 1 of its compressed size. This check applies only to a part that inflates to more
  than 8 MiB, because a small part can have a high ratio without harm.

**Package shape.** DocSight checks the shape of the package before it reads any part:
- It rejects a zip archive with more than 4,096 entries or a zip directory larger than 1 MiB. A typical Word document
  has fewer than 200 entries, so these limits do not affect a normal file.
- The check reads only the end record of the archive. The memory that a package needs therefore does not depend on its
  number of entries.
- `DocxDocument.OpenAsync(Stream)` rejects a stream that cannot seek and is larger than 64 MiB.

**Notes parts.** A `LimitExceeded` error in a notes part (size, ratio or nesting) does not reject the document at the
start. DocSight first writes the body and the notes before the failing note, and then the error follows
([MD-NOTE-03](#md-note-03)).

**Output before the error.** The output holds every block that was complete before the error.
- It is valid Markdown that ends at a unit ([MD-DOC-06](#md-doc-06)). DocSight first closes every open construct:
  emphasis, link, code fence, table cell and row, as for a truncation.
- DocSight writes no truncation notice in this case.
- DocSight writes no paragraph that is still open. A `LimitExceeded` error inside a text box therefore does not write
  the anchor text that waits for the box, because that text belongs to the open paragraph.
- The caller decides from the error whether to keep that output or discard it.

If the conversion fails because of a defect in DocSight and not because of the document, the caller gets a
`DocSightException` of kind `InternalError`. The output before it is valid Markdown, as for a `LimitExceeded` error.

<a id="md-lim-06"></a>**MD-LIM-06 Rejected input.** DocSight rejects a file before it writes output, with a typed error
(see [Converting Word documents](docsight-converting.md)), in these cases:
- The file is an encrypted Office file (a compound file that holds an encrypted package). DocSight detects this from the
  header and the directory of the compound file: a stream entry named `EncryptedPackage` or `EncryptionInfo`. It reads
  at most 64 KiB of directory and does not scan the rest of the input. The error says that the file is encrypted. It is
  not a general error for a damaged file.
- The main document part has an XML declaration whose `encoding` does not match its bytes. The part must be UTF-8
  with no UTF-16 byte order mark, or UTF-16 with a byte order mark. DocSight transcodes a UTF-16 part to UTF-8 and
  supports no other encoding. A UTF-8 part that declares UTF-16, a UTF-16 part that declares UTF-8, and a declaration
  that names any other encoding are rejected. So is a declaration longer than 512 bytes, because DocSight cannot read
  its encoding. A part without a declaration is UTF-8, or UTF-16 if it has a byte order mark.
- The zip directory declares an entry with a negative size, or with a compressed size that is larger than the file (a zip64
  extra field can state any size). DocSight does not open such an entry. The main part fails the open with `InvalidPackage`,
  and an auxiliary part is treated as damaged, as above.

DocSight reports a typed error so that a caller can tell the cause.

An auxiliary part (styles or numbering) with such an encoding does not reject the file. DocSight treats that part as
absent and converts the document without it:
- Heading styles, run toggles and list numbers that depend on the part are lost. The text stays.
- The same holds for an auxiliary part that is damaged XML.
- A part that passes a reading limit still ends the conversion with a `LimitExceeded` error
  ([MD-LIM-05](#md-lim-05)).

<a id="md-lim-07"></a>**MD-LIM-07 Numbering table.** DocSight reads the numbering part once, before the body, into flat
tables ([MD-LST-14](#md-lst-14)). Four limits apply to these tables:

| Limit | Value |
|---|---|
| Abstract definitions (`w:abstractNum`) | 1024 |
| Numbering instances (`w:num`) | 4096 |
| Level overrides, and replacement levels, each | 4096 |
| Level texts and style ids | 256 KiB |

- A part that passes a limit stops the conversion with a `LimitExceeded` error before DocSight writes any output.
  Missing definitions would give wrong numbers to the items that remain. The style table is different: it drops later
  styles.
- A definition has nine levels, so a part with 100,000 definitions fails at the 1025th.
- A `w:num` keeps one override for each level. A second override of the same level adds to the first, so one instance
  never holds more than nine.

The numbering tables hold at most about 0.8 MiB.

<a id="md-lim-08"></a>**MD-LIM-08 Drawing parts.** DocSight reads a chart or diagram part when its drawing ends, with the
limits of an auxiliary part ([MD-LIM-05](#md-lim-05)).
- One conversion reads at most 64 MiB of such parts. DocSight counts the bytes that it inflates, not the size that the
  zip directory declares.
- Each drawing counts at least 4 KiB, also a drawing whose part cannot be opened or whose target is missing. DocSight
  checks the budget before it looks for the target.
- DocSight reads and counts a part twice when two drawings refer to it.
- The check of a note ([MD-NOTE-02](#md-note-02)) only looks for the part in the zip directory. It reads no part,
  charges no budget, and looks up each part name once.

When the 64 MiB are used up, DocSight stops reading the open part, and the conversion goes on:
- A chart writes nothing.
- A diagram keeps the items it has written.
- Every later chart or diagram drawing writes nothing.

A part that passes the size limit of an auxiliary part, or the inflate ratio, gives a `LimitExceeded` error. This is
different from the end of the 64 MiB. DocSight stops at the nearer of the two: a part that has
more bytes than the rest of the 64 MiB ends there, also when a limit of the part lies further on.

<a id="md-lim-09"></a>**MD-LIM-09 Header and footer parts.** With `IncludeHeadersAndFooters`, DocSight reads each header
and footer part twice: once to compare its content with the parts before it, and once to write it
([MD-DOC-10](#md-doc-10)).
- One conversion reads at most 64 MiB of header and footer parts and of their relationships parts. DocSight counts the
  bytes that it inflates, and counts the bytes of a header or footer part twice.
- When the budget ends in a part, DocSight leaves out that part and every later header and footer part. The conversion
  goes on.
- Each part also has the limits of an auxiliary part ([MD-LIM-05](#md-lim-05)). A part above them fails the conversion
  with a `LimitExceeded` error, before DocSight writes that part.

## See also

- [Converting Word documents](docsight-converting.md) for the API, options such as `MaxOutputBytes`, and errors.
- [DocSight performance](docsight-performance.md) for memory bounds and throughput.

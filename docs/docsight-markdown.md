# DocSight Markdown output specification

This page defines the Markdown that DocSight produces from a `.docx`, `.docm`, or `.dotx` file. Each rule has a stable id (`MD-<area>-<nn>`) that tests reference. The output is GitHub-flavored Markdown (GFM). It also uses two syntaxes that GitHub renders but the GFM specification does not define: `[^n]` footnotes and `$`/`$$` math.

DocSight matches the output of the firecrawl/anydoc Markdown renderer (MIT). A rule differs from anydoc only where it carries a **Deviation from anydoc** note. A deviation follows how Word renders the document, or keeps text that anydoc loses.

Terms:
- A *block* is a heading, paragraph, list, table, quote, code block, or math block.
- A *run* is a span of text with one set of formatting (a `w:r` element).
- A *marker* is the prefix of a list item (`- `, `3. `, or `- iv. `).
- *Link text* is the visible text of a link.
- *Accepted view* means DocSight keeps tracked insertions and drops the content of tracked deletions.

## 1. Document level

<a id="md-doc-01"></a>**MD-DOC-01 Block separation.** DocSight joins top-level blocks with exactly one blank line. The output never contains two consecutive blank lines, except inside a fenced code block, where line content is preserved.

<a id="md-doc-02"></a>**MD-DOC-02 Trailing newline.** A non-empty output ends with exactly one `\n`. An empty document produces an empty string (no newline).

<a id="md-doc-03"></a>**MD-DOC-03 Line endings and encoding.** Output uses `\n` and UTF-8 without a byte order mark.

<a id="md-doc-04"></a>**MD-DOC-04 Empty blocks.** A paragraph, heading, list, or table with no visible content produces no output. A numbered paragraph with no text is the exception: it is a list item, and it keeps its marker ([MD-LST-10](#md-lst-10)).

<a id="md-doc-05"></a>**MD-DOC-05 Excluded parts and hidden text.** DocSight does not render headers, footers, comments, or document properties. DocSight drops text that has `w:vanish` (directly or from a style), because Word does not display it. DocSight still reads field characters and instructions in hidden runs, so the state of a field stays correct. A hidden run inside a field result is dropped like any other hidden run.

**Deviation from anydoc:** anydoc ignores `w:vanish` and writes hidden text. DocSight drops it because Word does not display it, and hidden text can carry instructions that a person never sees but an AI agent reads. anydoc takes field results from the runs between `separate` and `end` and does not need hidden text to recover a visible result, so DocSight makes no exception.

<a id="md-doc-06"></a>**MD-DOC-06 Truncation.** When output reaches `MaxOutputBytes` (see [DocSight reading](docsight-reading.md)), DocSight stops after the last complete *flush unit* that fits. A flush unit is the smallest piece of output that DocSight cannot withdraw once it writes it. The flush units are:
- a top-level block (including a code block and a table that fits the table buffer). A block quote of one paragraph is a top-level block;
- one paragraph of a merged block quote ([MD-BLK-11](#md-blk-11)). DocSight writes the paragraph with its `> ` prefixes and the `>` separator line before it. A cut between two paragraphs leaves a shorter, valid quote;
- one list item, without its nested items (each nested item is a unit of its own);
- the header row and the delimiter row of a table that overflowed the table buffer, as one unit, and then each row of that table ([MD-LIM-03](#md-lim-03));
- the cells that DocSight had buffered when a single row grew larger than the table buffer, as one unit. DocSight writes the start of the row, the buffered cells, and the text that the open cell has so far;
- one flattened block of one cell, when a single row is larger than the table buffer. DocSight writes the block with the bytes that come before it: the start of the row, the closing ` |` of the cell before it, and the opening space of the cell. It joins the block to the previous block of the same cell with `<br>`. The closing ` |` of the cell and the row come with the closing bytes below ([MD-LIM-03](#md-lim-03));
- one unit of a streamed code block ([MD-BLK-12](#md-blk-12)): the content that arrives with a piece of a paragraph, or the opening fence with the content held so far, or the closing fence. A cut leaves the fence closed, inside the note definition when there is one, and the notice follows outside it. A code block that fits the paragraph buffer is one unit;
- one piece of link text, when a single link is larger than the paragraph buffer. DocSight writes the piece as a complete link, `[piece](destination)`. The next piece opens the same destination again ([MD-LIM-02](#md-lim-02));
- one piece of a single run that is larger than the paragraph buffer. DocSight ends the piece at the last whitespace in the run, or at a code point boundary if the run has none ([MD-LIM-02](#md-lim-02));
- one other piece of a paragraph that overflowed the paragraph buffer. DocSight ends such a piece only at a run boundary outside link text, with all emphasis markers closed ([MD-LIM-02](#md-lim-02)).
- one block of a footnote or endnote definition, with the `[^n]: ` prefix or the four-space indent that belongs to its first line, or to each of its later lines ([MD-NOTE-03](#md-note-03)). A cut can therefore fall between two definitions and between two blocks of one definition, and never between a prefix and its text.

Before DocSight writes a unit that another unit follows, it checks that the unit, the closing bytes below, a blank line, and the notice below all fit. The last unit of the document needs to fit only itself, so a document that fits `MaxOutputBytes` is never truncated. DocSight never cuts inside a flush unit. A cut can therefore fall between two items of a list, between two paragraphs of a quote, between two rows or cell blocks of an overflowed table, or between two pieces of an overflowed paragraph.

When DocSight cuts the output, and when it stops on a limit error ([MD-LIM-05](#md-lim-05)), it first writes the closing bytes of every construct that is still open: the closing emphasis markers, the `](destination)` of an open link, the closing fence of a fenced code block, and the closing ` |` of an open cell and row. The output before the cut is therefore valid Markdown. DocSight then writes a blank line and this notice as the final block:

```markdown
> **[DocSight: output truncated at 1048576 bytes]**
```

The total output, notice included, never exceeds `MaxOutputBytes`. DocSight writes the definitions of notes after the body, so a cut in the body leaves out every definition, and the `[^n]` references in the body have no definition ([MD-NOTE-03](#md-note-03)). A cut can also fall between two definitions or between two blocks of one definition. The body then holds references whose definitions were not written, and the definitions that were written are whole units, in the order of the full output. A truncated output with the notice may therefore have a `[^n]` without a definition. An output without the notice has none. DocSight reserves no room for them, because a reserve would cut a body that fits. A document that fits `MaxOutputBytes` with its definitions is never truncated. If even the notice does not fit, the output is empty.

**Deviation from anydoc:** anydoc has no output limit and cannot truncate. The notice, the flush-unit rule, and the closing bytes are DocSight additions.

<a id="md-doc-07"></a>**MD-DOC-07 Strict namespaces.** DocSight reads ISO Strict and Transitional markup alike. The same content produces the same output.

<a id="md-doc-08"></a>**MD-DOC-08 Duplicate part names.** When a package has two zip entries with the same part name, DocSight reads the first entry in the zip directory.

**Deviation from anydoc:** anydoc reads the last entry.

<a id="md-doc-09"></a>**MD-DOC-09 One document body.** The schema allows one `w:body` in a `w:document`. When the main part has more than one, DocSight reads the first `w:body` and ignores the others, with all their content. This matches anydoc.

## 2. Blocks

### Headings

<a id="md-blk-01"></a>**MD-BLK-01 Heading level source.** DocSight takes the level from the paragraph style and walks `basedOn` child-first. The first style that yields a result wins:
1. A style `w:name` equal to `heading N` (case-insensitive, N = 1..9) gives level N. `title` gives level 1.
2. Otherwise the style's `outlineLvl` 0..8 gives level + 1. `outlineLvl` 9 means body text and stops inheritance.

A direct `outlineLvl` on the paragraph overrides the style result. A paragraph in a built-in `heading N` style (step 1) ignores a direct `outlineLvl`. Matching uses the style *name*, not the style id. A paragraph without `w:pStyle` uses the default paragraph style ([MD-BLK-13](#md-blk-13)).

**Table of contents entries.** A paragraph in a built-in table of contents entry style is never a heading, whatever outline level the style inherits or sets, and whatever direct `outlineLvl` the paragraph has. A built-in entry style has the style *name* `toc 1` to `toc 9`, compared case-insensitively. The style id does not matter because ids are localized and renamed. The rule covers only the paragraph's own style: a style that is *based on* `toc 1` and has another name follows the normal chain rules. The paragraph renders as an ordinary paragraph. LibreOffice writes `toc 1` based on a custom `Heading 11` style with `outlineLvl` 0, so without this rule every entry would repeat a real heading. `TOC Heading` is not an entry style and follows the normal chain rules: it is body text when it sets `outlineLvl` 9, which Word's own `TOC Heading` does, and a heading when it only inherits one.

**Deviation from anydoc:** anydoc gives a table of contents entry the heading level of its style chain. In files from LibreOffice that is usually level 6, because the entry style is based on a style named `Heading 11` or `Heading 21`, and anydoc accepts any number after `heading` and clamps it. DocSight writes a paragraph. The deviation sidecar reports `paragraphs +1` and `hN -1` for each entry, with N as the level that anydoc writes.

**Deviation from anydoc:** anydoc lets a direct `outlineLvl` override a built-in `heading N` style. DocSight ignores it, as Word does ([MS-OI29500](https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/d102191b-957b-471a-b062-7af071ec8e52) section 17.3.1.20).

<a id="md-blk-02"></a>**MD-BLK-02 Level clamping.** Levels above 6 render as level 6. DocSight does not renumber levels to close gaps: `Heading 1` followed by `Heading 3` renders `#` then `###`.

<a id="md-blk-03"></a>**MD-BLK-03 Heading text.** A heading renders on one line as `#`×level, one space, and the inline content. A line break inside a heading becomes a space.

DocSight drops the emphasis (bold, italic, strikethrough) that the heading style supplies. It keeps emphasis that a run adds beyond the style. Links and other inline content remain.

```markdown
# Title
# **Notice**          (direct bold on a style that is not bold)
```

If a heading paragraph contains a text box, the heading goes to the first block of the paragraph, as [MD-SPC-01](#md-spc-01) says. If the box comes first, the blocks of the box come first, and the heading follows with the text after the box. Later text becomes ordinary paragraphs, and the drawing blocks keep their source order.

<a id="md-blk-04"></a>**MD-BLK-04 Numbered headings.** If a heading paragraph has automatic numbering with an ordered format, the rendered number label and one space precede the text. The counter advances as for any list ([MD-LST-02](#md-lst-02)). A heading with bullet numbering gets no label. The label is the full number text of the level without control characters: `3.` for the default marker, and `1.2` or `iv)` for a composite or non-decimal level ([MD-LST-04](#md-lst-04)). It is plain text inside the heading, so a heading in a table cell has it inside the bold text ([MD-TBL-05](#md-tbl-05)). A heading with no visible text writes no label, but it still advances the counter. A heading that follows paragraphs with deleted marks ([MD-SPC-04](#md-spc-04)) writes no label, and the same holds for a paragraph with a deleted mark that no paragraph follows; both still advance the counter.

```markdown
## 2.1 Scope
```

<a id="md-blk-05"></a>**MD-BLK-05 Title and subtitle.** The `Title` style renders as `#` ([MD-BLK-01](#md-blk-01)). DocSight does not demote it when `Heading 1` also occurs. `Subtitle` is a normal paragraph. DocSight does not read `docProps/core.xml` for a title.

<a id="md-blk-06"></a>**MD-BLK-06 No heading anchors.** A heading has no anchor of its own, and the GitHub slug of a heading is never a link target. A bookmark inside a heading writes its anchor in the heading text like any other bookmark ([MD-LNK-04](#md-lnk-04)).

### Paragraphs and breaks

<a id="md-blk-07"></a>**MD-BLK-07 Paragraph.** One `w:p` renders as one paragraph block. DocSight removes leading whitespace from each output line. It removes trailing whitespace unless the line ends in a hard break. Leading whitespace never creates an indented code block.

<a id="md-blk-08"></a>**MD-BLK-08 Hard break.** `w:br` without a type, `w:br type="textWrapping"`, and `w:cr` render as a backslash plus `\n`. Line trimming keeps the backslash. DocSight drops a break at the start or end of a paragraph. Consecutive breaks collapse to one, so a paragraph stays one block. In headings the break is a space. In table cells it is `<br>` ([MD-TBL-06](#md-tbl-06)).

```markdown
Line one\
line two
```

**Deviation from anydoc:** anydoc writes a line that holds only a backslash for each extra break. That line is blank after trimming, so it splits the paragraph into two blocks. DocSight writes one break.

<a id="md-blk-09"></a>**MD-BLK-09 Page, column, and section breaks.** `w:br type="page"`, `w:br type="column"`, `w:lastRenderedPageBreak`, and `w:sectPr` produce no output. If a page break sits between two words in one paragraph, a single space separates them. DocSight does not emit `---` for them.

**Deviation from anydoc:** anydoc turns a page or column break into a hard break. DocSight emits nothing because a page break is layout, not a line break.

<a id="md-blk-10"></a>**MD-BLK-10 Horizontal rule.** DocSight does not emit `---` for `.docx` input. A paragraph border does not count as a rule.

<a id="md-blk-11"></a>**MD-BLK-11 Block quote.** A paragraph whose style name, or the name of a style in its `basedOn` chain, is `quote`, `intense quote`, `block text` or `quotations` (case-insensitive, edge white space ignored) is a quote paragraph. The kind of a paragraph is decided in this order: a heading ([MD-BLK-01](#md-blk-01)), then a list item ([MD-LST-01](#md-lst-01)), then a quote or code style. A numbered quote paragraph is therefore a list item, and a quote style that carries a heading level is a heading.

Adjacent quote paragraphs form one block quote, one block in the count of [MD-ORD-02](#md-ord-02). DocSight writes each paragraph as one flush unit. The first paragraph starts the block, after a blank line. Each later paragraph of the same quote starts with the line `>` and has no blank line before it. Each output line starts with `> `, also the lines after a hard break (`\` at the end of the line, then `> `), so the text of a paragraph is escaped as the start of a line ([MD-ESC-03](#md-esc-03)):

```markdown
> first paragraph
>
> second paragraph\
> after a break
```

A quote ends at a paragraph of any other kind, **also one that writes nothing** (an empty paragraph, or one of white space only), at a table, at the start and the end of a text box ([MD-SPC-01](#md-spc-01)), a note ([MD-NOTE-03](#md-note-03)) and a layout container, and at the end of the document. A quote paragraph that writes nothing does not end the quote. A block-level content control (`w:sdt`) and a block-level `w:customXml` are not a container in this sense: a quote continues through their start and their end. A text box in a quote paragraph splits it: the text before the box is a quote paragraph, the quote ends, the blocks of the box follow, and the text after the box starts a quote again. A text box that writes nothing does not end the quote around it.

The prefix of a quote and the prefix of a note definition do not know of each other: the block writer writes `> ` inside the unit, and the output gate adds `[^n]: ` and the four spaces outside it ([MD-NOTE-03](#md-note-03)). A quote in a note is `[^1]: > a`, then `    >` and `    > b`. A table cell flattens a quote to plain text ([MD-TBL-05](#md-tbl-05)). A layout container writes its quotes as the body does ([MD-TBL-08](#md-tbl-08)).

**Deviation from anydoc:** a paragraph with no `w:pStyle` has no block style in anydoc and takes the default paragraph style here ([MD-BLK-13](#md-blk-13)). The deviation sidecar reports `blockquotes` with the rule `MD-BLK-13` for each quote that exists, or is not split, only because of the default style, and `blockquotes +1` with the rule `MD-TBL-08` for each quote that a layout container writes where anydoc flattens it.

<a id="md-blk-12"></a>**MD-BLK-12 Code block.** A paragraph whose style name, or the name of a style in its `basedOn` chain, is `source code`, `preformatted text` or `html preformatted` (case-insensitive) is a code paragraph. The kind of a paragraph is decided as in [MD-BLK-11](#md-blk-11): a heading, then a list item, then a quote or code style. DocSight writes the adjacent code paragraphs as one fenced block, always fenced, with no language tag, and no escaping inside it.

**Content.** The content is the plain text of the runs. Each paragraph is a line (and `w:br` and `w:cr` are line ends inside it). The content is the paragraphs joined with a line end, without the blank paragraphs at the start and at the end (a paragraph that holds only white space is blank), and without line ends at the very end. Blank paragraphs inside stay. The leading spaces of a line stay. Emphasis and link destinations are dropped and link text is kept. An image is its alt text. A check box is `[x]` or `[ ]` with no space after it. An anchor is dropped ([MD-LNK-04](#md-lnk-04)). A note reference is not written, but the note is read, numbered and written as everywhere else, so its definition has no reference in the body ([MD-NOTE-01](#md-note-01)). A `w:tab` or `w:ptab` is a TAB (see [MD-INL-07](#md-inl-07)). The reader stores the tab as a space and marks its position, up to 256 marks for a paragraph, and the writer turns the marks into TABs only when it writes the paragraph as code, so a chain of paragraphs with deleted marks ([MD-SPC-04](#md-spc-04)) gets the rules of the paragraph whose mark survives: TABs and no note references when the last paragraph is code, spaces and note references when it is not. A tab beyond the cap stays a space. The white space that waits to show whether a paragraph is blank is held up to 4,096 bytes, and a longer run of white space is written as it is.

**The fence.** DocSight holds the content up to the size of the paragraph buffer. A block that fits is one flush unit: the fence, the lines, the fence. The fence is a run of backticks that is longer than the longest backtick run in the content and has at least three. A block that does not fit is written as it comes (*streamed*), and it is still one block of [MD-ORD-02](#md-ord-02):
1. The opening fence is backticks. Its length is the length of the longest backtick run in the first held bytes plus one, at least three and at most 64.
2. A line closes a fence of character `c` and length `n` when it has at most three spaces of indent, then a run of `c` of at least `n`, then only spaces and tabs up to the line end (CommonMark, fenced code blocks). Inside a note definition the indent is counted after the four spaces that the definition adds ([MD-NOTE-03](#md-note-03)).
3. DocSight checks the start of every line before it writes one byte of the line. It looks at up to three spaces and then counts a leading run of `c`. When the count reaches `n`, the line could close the fence, whatever follows the run. DocSight then closes the block and opens a new one with the other character (backtick or tilde) and length three, and a blank line between the two. The dangerous line starts with the old character, so it cannot close the new fence, however long its run is. The two parts are one block in the count of [MD-ORD-02](#md-ord-02) and two fenced blocks in a Markdown parser.
4. The start of a line that is not yet decided is held, at most 67 bytes, across the pieces of a paragraph and across paragraphs. A unit therefore never ends inside an undecided line start, and the output depends on the text alone, not on where the pieces end or on how the input was read.
5. An open fence is a construct that a cut closes: the gate keeps the closing fence of the last unit it wrote, with a line end before it when the unit did not end its line, and with the indent of the open note definition. It counts the expanded length when it checks that a unit fits ([MD-DOC-06](#md-doc-06)).

A code block in a table cell is one code span ([MD-TBL-05](#md-tbl-05)). In a layout container ([MD-TBL-08](#md-tbl-08)) and in a text box the block is a block of the body. In a note definition the gate adds `[^n]: ` before the opening fence and the four spaces before each later line that is not blank. A code block after a list needs no separator: the fence is at column 0 after a blank line. A code paragraph with numbering is a list item, with its text as the text of the item. The deviation sidecar reports `code_fenced` with the rule `MD-BLK-12` for each part that a switch of the fence adds.

**Deviation from anydoc:** anydoc holds the whole document, so it always writes one fence, and it writes `w:tab` as a space. DocSight writes a TAB, and it streams a block larger than the paragraph buffer, so a block may be written in two or more parts when a line could close the fence. The fence length of a streamed block depends on the first held bytes. anydoc keeps a note reference in code as an unreferenced note that it numbers after all others, and DocSight numbers the note in the order of reading. DocSight trims the alt text of an image once, where it reads it, and anydoc writes the alt text in code untrimmed.

<a id="md-blk-13"></a>**MD-BLK-13 Default paragraph style.** A paragraph with no `w:pStyle` has the default paragraph style: the `w:style` with `w:type="paragraph"` and `w:default="1"`. If several styles claim to be the default, the first in the file wins. Everything that depends on the paragraph style then uses this style and its `basedOn` chain: heading level ([MD-BLK-01](#md-blk-01)), block quote and code detection ([MD-BLK-11](#md-blk-11), [MD-BLK-12](#md-blk-12)), toggle properties ([MD-INL-01](#md-inl-01)), hidden text ([MD-DOC-05](#md-doc-05)), and numbering from the style ([MD-LST-13](#md-lst-13)). A document with no default paragraph style behaves as if the paragraph had no style.

**Deviation from anydoc:** anydoc applies no default style. A document whose default paragraph style is a quote or code style is written as a quote or as code here, and as plain paragraphs there. The deviation sidecar reports the blocks that this adds or removes ([MD-BLK-11](#md-blk-11), [MD-BLK-12](#md-blk-12)).

In the same way, a run with no `w:rStyle` has the default character style (`w:type="character"` and `w:default="1"`), and its toggle properties apply to the run.

**Deviation from anydoc:** anydoc applies no style to a paragraph without `w:pStyle` or a run without `w:rStyle`. DocSight applies the default styles because Word does, so a document whose default style is, for example, `Quote` or has `w:vanish` reads the same as in Word.

## 3. Inline content

### Run formatting

<a id="md-inl-01"></a>**MD-INL-01 Emphasis markers.** Bold is `**`, italic is `*`, strikethrough is `~~`. Both `w:strike` and `w:dstrike` give strikethrough. A run with several styles nests them in the order strike, bold, italic from the outside. Underline, color, highlight, superscript, subscript, capitalization, and font produce no marker. Complex-script toggles (`w:bCs`, `w:iCs`) are ignored. Toggle properties combine by XOR across the paragraph style chain, the character style chain, and `docDefaults`, as in Word. Direct formatting is absolute.

```markdown
~~**old**~~  ***bold italic***
```

<a id="md-inl-02"></a>**MD-INL-02 Inline code.** Removed. DocSight does not create inline code spans from run formatting, character styles, or fonts. Code appears only as a code block ([MD-BLK-12](#md-blk-12)) or inside a table cell ([MD-TBL-05](#md-tbl-05)).

<a id="md-inl-03"></a>**MD-INL-03 Run merging.** DocSight merges adjacent runs with identical styling into one span before it writes markers. It drops empty runs and removes the styling of a run that contains only whitespace. Styled runs separated only by whitespace re-join: `**a** **b**` becomes `**a b**`.

Two adjacent styled runs that touch and differ in style share their outer markers. The outer markers are the leading markers of the first run in the order of [MD-INL-01](#md-inl-01) that the second run also has. DocSight leaves them open across the join and closes and opens only the others. Bold italic followed by bold is `***A*B**`, not `***A*****B**`, which has a run of five stars that no parser pairs. Runs that share no outer marker close and open again: `**A***B*`.

<a id="md-inl-04"></a>**MD-INL-04 Edge whitespace.** Leading and trailing whitespace of a styled run moves outside the markers, because `**bold **` is not valid emphasis.

```markdown
Word **bold** next      (not: Word **bold **next)
```

<a id="md-inl-05"></a>**MD-INL-05 Heading and link context.** Emphasis rules apply inside link text and table cells. Delimiters never span a link boundary: `[**a**](u)` is valid, and `**[a](u)**` is not produced.

<a id="md-inl-10"></a>**MD-INL-10 Flanking.** A marker only makes emphasis when it flanks (CommonMark, *Emphasis and strong emphasis*). An opening marker needs a character after it that is not white space, and when that character is punctuation, white space or punctuation before the marker. A closing marker needs the same mirrored. DocSight tests this on the bytes that it writes, on both sides of every run of markers, and repairs the runs that fail. No HTML tag is ever written for emphasis.

**The test.** The markers of one character that touch are one delimiter run: the closing markers of one run and the opening markers of the next (`***` in `**a***b*`) are tested together, and `*` next to `~~` are two runs. The character before and after a run is the character that is written there. A character that DocSight writes counts as it is: an anchor ([MD-LNK-04](#md-lnk-04)), `<br>`, a check box `[x]` and a note reference `[^n]` are punctuation, the `\` of a hard break is punctuation, and the start and the end of a line are white space. Where the neighbour is in the previous or the next piece of a long paragraph and DocSight cannot see it, it counts as a letter ([MD-LIM-02](#md-lim-02)), except at the start of a line. After the test, the markers are paired with the delimiter algorithm of CommonMark ("process emphasis", with the rule of three and `openers_bottom`, so the time is linear in the number of runs and the test is exact at any count), and every run must pair into the elements that were written for it. A run that does not pair as written fails its own markers only. When a paragraph is written in pieces ([MD-LIM-02](#md-lim-02)), a run of markers that starts a piece with the character that the last piece ended with touches that marker and makes one longer run, which pairs with neither, so those markers fail too.

**Four readings of punctuation.** Renderers differ on which characters are punctuation. markdown-it and CommonMark 0.31 count ASCII punctuation, the Unicode categories P and the Unicode symbol categories S (definition PS). cmark-gfm, as GitHub runs it, counts ASCII punctuation and P only (definition P): a marker next to `€`, `©` or `→` flanks as next to a letter. Checked with markdown-it-py 4.3 and cmark-gfm 0.29: `x**€**y` is strong in cmark-gfm and plain in markdown-it. cmark-gfm also reads the `~` as an ordinary character in most places (`a *E.*~x` does not close) and as punctuation in others, and as punctuation when a backslash escapes it. A run must therefore pass under every combination: P with `~` ordinary, P with `~` punctuation, PS with `~` punctuation, and PS with `~` ordinary. It must also pair under the two forms of the rule of three that the renderers use (the lengths of the runs as they were scanned, and the lengths that are left). A `~~` run with punctuation on both sides is never used, because cmark-gfm does not pair it next to the markers of other emphasis (`*a~~b.~~*c`). GitHub also pairs a single `~`; DocSight writes none, and escapes a literal `~` that could pair ([MD-ESC-03](#md-esc-03)).

**Repairs.** A run of markers that fails is repaired through the run of text that owns the failing marker. The repairs are taken one at a time, in this order, and the paragraph is written again after each:
1. **Move punctuation out.** The first punctuation character of the run, and the white space after it, goes before the opening markers, and the last one, and the white space before it, goes after the closing markers (MD-INL-04). `x` then bold `(bar)` then `baz` is `x(**bar**)baz`. Bold `Note:` then `Text` is `**Note**:Text`. Bold `Students ... Forms (` then italic `Exhibit K)` is `**Students ... Forms** (*Exhibit K)*`, not `**Students ... Forms (***Exhibit K)*`, where the three stars close nothing. The Arabic `**أولاً:**الوحدة` of a corpus document is `**أولاً**:الوحدة`.
2. **A struck run keeps only the strike.** A run with strike and bold or italic loses the bold and the italic and keeps the strike, which carries the meaning of removed text: `provide~~**s**~~ that` is `provide~~s~~ that`, and `2007,~~**and**~~2008` is `2007,~~and~~2008`.
3. **The run loses all its emphasis.** A run that is only punctuation, and any run that cannot be repaired another way, is plain text: the text `3`, bold `:`, ` 22` is `3: 22`, and `Pr(`, bold `>`, italic `F`, `)` is `Pr(>*F*)`. A run whose characters have all left the markers is plain text too, and it is written as text next to its neighbours.

Each character that leaves the markers is escaped as plain text and as if text follows it, so it cannot start a tag, a reference, an image or a block with its new neighbour ([MD-ESC-01](#md-esc-01), [MD-ESC-04](#md-esc-04), [MD-ESC-07](#md-esc-07)). An anchor at the start or the end of a styled run is written outside the markers: `**bold**<a id="x"></a>word`, not `**bold<a id="x"></a>**word`, which cannot close. An anchor inside a run stays where it is. The paragraph is written again after each repair, at most 32 times. If it still fails, no run of it has emphasis. In the last resort the output is plain text, never a marker that does not pair.

The rule changes the text only by the emphasis of the runs. The words and the order of the characters stay the same.

**Deviation from anydoc:** anydoc writes the markers whatever comes next to them, so `3**:** 22` stays as the literal text `**`, and `Pr(**>***F*)` has three stars that close nothing. DocSight moves punctuation out, keeps only the strike, or drops the emphasis. The text is the same, so the sidecar has no deviation entry. Its `stats` line has the informational field `emphasis_dropped`: the number of runs that lost all their emphasis to a repair (not the runs whose emphasis was moved or reduced to the strike, and not the runs of only punctuation). The parity gate does not compare it with anydoc, and it fails when the corpus total grows. When the markers of a piece cannot be made to pair, the piece is written without emphasis and the runs are counted. The corpus held 455 markers that did not pair after M1 and 55 after the escaping of M2b, and holds none now. A bold-italic run, a bold run and a bold-italic run in a row were written as `***A*B*C***` before this rule. No renderer parses that, and the last run now loses its emphasis (`***A*B**C`).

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

**Deviation from anydoc:** anydoc drops the `w:noBreakHyphen` element, which joins the words on both sides (`well-known` becomes `wellknown`). DocSight writes `-`.

<a id="md-inl-07"></a>**MD-INL-07 Tabs.** `w:tab` and `w:ptab` render as one space. A tab inside a code block renders as a tab.

<a id="md-inl-08"></a>**MD-INL-08 Symbols.** `w:sym` renders the mapped Unicode character for known Symbol and Wingdings codes (for example Symbol `F0B7` to U+2022). DocSight drops an unknown code and never writes U+FFFD.

**Deviation from anydoc:** anydoc drops the content of `w:sym`. DocSight keeps the visible symbol.

<a id="md-inl-09"></a>**MD-INL-09 Whitespace in `w:t`.** DocSight keeps the text of `w:t` as written, including spaces at the start and end, whether or not the element has `xml:space="preserve"`. Some producers omit the attribute and still store the spaces between words at run edges.

### Escaping

<a id="md-esc-01"></a>**MD-ESC-01 Principle.** DocSight escapes a character with a backslash only when it could form Markdown syntax in its context. Plain prose stays unescaped.

<a id="md-esc-02"></a>**MD-ESC-02 Always escaped.** `\` is always escaped.

<a id="md-esc-03"></a>**MD-ESC-03 Pairable delimiters.** The characters `*`, `_`, `~`, `` ` ``, `$` and `[` are escaped only when a partner could pair with them. The partner search covers the whole paragraph, across hard breaks (not only the rendered line): the rest of the text of the run, the later runs, styled runs and links, and, in a table cell, the earlier blocks of the cell.

| Character | Escaped when | Not escaped when |
|---|---|---|
| `*`, `~` | the run is styled; or `*` starts a line; or a non-space follows and a later delimiter run can close | no later run can close: it follows white space, or it follows punctuation and a letter or digit follows it |
| `_` | as for `*` (not at the start of a line) | between two letters or digits (`snake_case`) |
| `$` | a non-space follows and a later `$` can close: it does not follow white space and does not precede a digit (each `$` of a run is tested alone) | `costs $5 or $6` |
| `` ` `` | the run is styled, or a later backtick exists | no later backtick exists |
| `[` | in link text; or a later `]` can pair with it (see below); or it follows `!` or `^`, or precedes `^` (an image, an inline note, a note reference: [MD-ESC-07](#md-esc-07)) | no later `]` can pair with it |

- **A partner is a delimiter run that can close.** A backtick always can. A `]` can when the text goes on with `(`, `[` or `:`, or ends there, so that the next item decides: DocSight writes no link reference definition, so `[a] b` forms nothing. `*`, `_` and `~` can when they do not follow white space, are not after punctuation with a letter or digit after them, and, for `_`, are not between two letters or digits. A neighbour that the text does not show counts as the worst case: the edge of a run, a piece boundary, and the other side of an anchor (below).
- **Punctuation in these tests is the Unicode punctuation categories only** (letters, digits and white space as in the Unicode categories). CommonMark 0.31 and markdown-it also count the symbols (`$ + < = > ^` `` ` `` `|` `~` and every other S category). cmark-gfm counts the ASCII symbols except `~`, and no other symbol. A symbol is therefore an ordinary character here, so that a delimiter next to it is a partner under every definition ([MD-INL-10](#md-inl-10)). The test is the wider one for a character that is only sometimes a symbol, because a partner that is found by mistake costs a backslash, and one that is missed costs a literal.
- **A delimiter run cannot pair with itself.** Only a run after the one that holds the character counts. Once a character of a run is escaped, the rest of the run is escaped too, because the characters behind an escaped one are a delimiter run of their own with other neighbours.
- **Later runs.** A plain run supplies the partners that its text holds. A styled run supplies `*` (bold or italic), `~` (strike), a backtick, a `]` as above, and a `$` after a non-space. A link supplies a backtick or `$` of its text or destination, because a code span and inline math cross a link boundary, and nothing else, because emphasis does not. An image with a source supplies a backtick of its alt text. A math span ([MD-MTH-01](#md-mth-01)) supplies `$`. A break, a check box, a note reference and an anchor supply nothing. A run that a link, an image, an equation, a note reference or a styled run follows assumes every partner.
- **Link text** is searched on its own, with the backtick and `$` of the text after the link. Every `[` and `]` in link text and in alt text is escaped ([MD-ESC-05](#md-esc-05)).
- **Written markup is a neighbour.** An anchor ([MD-LNK-04](#md-lnk-04)), a check box, a note reference and, in a table cell, `<br>` are non-space characters where they are written, so `a *<a id="x"></a> b c*` escapes the first `*`. A literal `*` or `~` directly after a written emphasis marker of the same character is always escaped, because the two would be one delimiter run. A literal `$` directly before or after a math span is always escaped. An anchor between two identical delimiter characters ends the first delimiter run: `~~<a id="x"></a>~~` is two runs, and the first has a partner.
- **Table cell.** The blocks of a cell are one inline container joined with `<br>`, so a delimiter in one block pairs with one in a later block. A block that leaves an opener unescaped (`*`, `_`, `~`, `$` before a non-space, or at the end of the block, where a `<br>` may follow; or `[`) carries it, and every later block of the cell, also in a nested table, escapes each delimiter that could close it (and each `]` that could continue a link) as the table above does. The carry starts again in the next cell. Every backtick of a cell is escaped, so the only code spans of a cell are those that DocSight writes ([MD-TBL-05](#md-tbl-05)). An equation that arrives in a cell whose earlier block left a `$` that can open is written as the plain text of its LaTeX, as in [MD-MTH-06](#md-mth-06), because neither `$` can be escaped any more.
- **Pieces of a long paragraph** ([MD-LIM-02](#md-lim-02)). A piece that is not the last assumes every partner for every delimiter in it. The last piece searches its own text. The output of a document therefore depends on the size of the paragraph buffer only by backslashes, and never on the read size.

Inside emphasis markers, DocSight escapes `*`, `_`, `~` and `` ` `` unconditionally, and `[` and `$` by the rule above. The partner search sees the later runs of the paragraph for those too.

**Deviation from anydoc:** anydoc ports the same search over the paragraph. DocSight differs in the cases that a renderer reads differently from the text: a run of delimiters does not pair with itself; a `]` counts as a partner only where it can continue a link; punctuation is the narrow definition above; an anchor, a check box and `<br>` are neighbours; a styled run sees the later text; the cell carry; a delimiter run is escaped as a whole; a math span is a partner for every earlier run of the paragraph, not only for the run before it; and `$` and backticks follow the cell rules. DocSight writes more backslashes than anydoc in a few places (styled text before a bracket, 710 in one document) and fewer in many (the runs of underscores of a form: 56,365 fewer).

<a id="md-esc-04"></a>**MD-ESC-04 Line-start syntax.** At the start of an output line (including the first line inside a list item), DocSight escapes:
- `#` runs followed by whitespace or end of line,
- `-` or `+` followed by whitespace or end of line, and `-` lines that contain only `-`, spaces, and tabs,
- `*` always,
- `>` always,
- `=` lines that contain only `=`,
- digits followed by `.` or `)` and whitespace or end of line: `1\. text`,
- `|` at the start of a line outside a table (`\| a`): the line could be a table row, with the line before it as the header row,
- `_` when the line holds only three or more `_` and spaces or tabs (a thematic break): the first `_` (`\_____`),
- the first character of a line after a hard break that holds only `-`, `:`, `|`, spaces and tabs, with a `-` and a `|` or `:` (`a | b`, a hard break, `---|---` would be a table; `-:` is a table of one column), as in `\---|---`.

An anchor that starts a line is a non-space character ([MD-LNK-04](#md-lnk-04)), so the text after it does not start the line and none of the rules above apply to it. In a heading, DocSight also escapes the first `#` of a run of `#` that ends the heading and starts the text or follows a space, because CommonMark drops it as a closing sequence (`# Invoice \#`). Table cells have no line start ([MD-TBL-05](#md-tbl-05)).

```markdown
\# not a heading     1\. not a list     \> not a quote
```

<a id="md-esc-05"></a>**MD-ESC-05 Other characters.**
- `<` is escaped only before a letter, `/`, `!`, or `?`.
- `&` is written as `&amp;` only when it starts an entity (`&name;`, `&#...`).
- `!` is escaped only at the end of a run directly before a link or image. A `[` after a `!` is escaped as well.
- In link text and image alt text, `[` and `]` are always escaped.
- In a table cell, `|` is always escaped as `\|`.

<a id="md-esc-06"></a>**MD-ESC-06 Line-start fence markers.** A run of three or more backticks or tildes at the start of a line is escaped, every character of it (`` \`\`\` ``).

**Deviation from anydoc:** anydoc escapes a backtick only when a partner exists, so a line that is exactly ` ``` ` starts a code fence in its output. DocSight escapes line-start fence runs unconditionally.

<a id="md-esc-07"></a>**MD-ESC-07 Note references.** A note reference `[^n]` must stay one reference, and text must never turn into one. GitHub-flavored renderers disagree on some of these cases, so DocSight writes the safe form in every case:

| Case | Problem | Rule |
|---|---|---|
| `[^n]` directly followed by `(` or `[` | `Year[^1](2009)` and `Year[^1][x]` become a link with the text `^1`, and the reference is lost | DocSight writes the first character of the text after a reference as `\(` or `\[`: `Year[^1]\(2009)` |
| `[^n]` first on its output line, directly followed by `:` | `[^1]: text` is a definition | DocSight writes `\:`: `[^1]\: text` |
| `[` before `^` in text, in any context | `[^1]` in text is a reference, and a paragraph that starts with `[^1]:` is read as a definition | `[` before `^` is always escaped, also in a definition and after a hard break in a definition (`\[^1]`), whatever the partner search says ([MD-ESC-03](#md-esc-03)). A `[` after a `^` is escaped too, because `^[` starts an inline note in some renderers |
| A reference in link text | `[see[^1]](url)` keeps the link in one renderer and loses it in another | DocSight writes the reference after the link: `[see](url)[^1]`. A link that is written in pieces ([MD-LIM-02](#md-lim-02)) has the references of each piece after that piece. A link with no text other than references writes its destination as the text ([MD-LNK-03](#md-lnk-03)) and the references after it |
| `!` before a reference | none: `Wow![^1]` is a reference in both renderers | DocSight escapes the `!` as anydoc does (`Wow\![^1]`), because the reference is markup that follows the text ([MD-ESC-05](#md-esc-05)) |

The rule for `(` and `:` also holds when the reference ends one piece of a long paragraph and the text starts the next piece ([MD-LIM-02](#md-lim-02)). Escaping happens before the output gate adds the prefix of a definition, so every rule above holds on the continuation lines of a definition too.

<a id="md-esc-08"></a>**MD-ESC-08 Display math marker.** `$$` at the start of an output line is written `\$\$`. A line that starts with `$$` opens a display math block that runs to the next such line, and DocSight can write such a line itself ([MD-MTH-02](#md-mth-02)). The escape follows the rule that a run of one delimiter is escaped as a whole ([MD-ESC-03](#md-esc-03)). **Deviation from anydoc:** anydoc leaves it.

**Deviation from anydoc:** anydoc writes `Year[^1](2009)`, `[^1]: text` for a reference at the start of a line, and a reference inside link text. Those forms change the parse in at least one renderer. The added backslashes and the position of a reference in link text do not change the words of the output.

### Links and images

<a id="md-lnk-01"></a>**MD-LNK-01 External links.** `w:hyperlink` with an external relationship, and `HYPERLINK "url"` fields, render as `[link text](url)`. The link text is the formatted inline content. DocSight keeps relative targets as written. A target that is not an absolute URI is a relative link. White space at the edge of the link text moves outside the brackets ([MD-INL-04](#md-inl-04) does the same for emphasis): `[link ](url)` is `[link](url) `, and `[ link](url)` is ` [link](url)`. The white space of each edge is written once, as it is; the text that follows the link does not get a second space when it starts with white space. At the start of a line the white space is dropped as usual ([MD-BLK-07](#md-blk-07)). A link whose text is only white space is not changed ([MD-LNK-03](#md-lnk-03)). A link that is written in pieces ([MD-LIM-02](#md-lim-02)) moves the white space at the end of each piece the same way.

**Deviation from anydoc:** anydoc writes `[link ](url)`, which puts the space inside the link text and shows it as part of the link. This happens about 530 times in 99 files of the corpus. The words of the output do not change, and the deviation sidecar does not report it.

<a id="md-lnk-02"></a>**MD-LNK-02 Destination formatting.** In destinations, `<`, `>`, `|`, `\`, and control characters are percent-encoded (`%3C`, `%3E`, `%7C`, `%5C`, `%XX`). A `\` must not stay: a destination that ends in one is no link in a renderer (`[x](http://a/b\)`). An `&` that starts a character reference (`&#58;`, `&colon;`, `&copy;`) is written `&amp;`. A renderer decodes a reference before it reads the scheme, so `javascript&#58;alert(1)` would be a script URL, and `&amp;` is decoded once, to the `&` that the document has, so the URL is unchanged ([MD-LNK-03](#md-lnk-03)). If the destination contains whitespace or parentheses, DocSight wraps it in `<...>`.

**Deviation from anydoc:** anydoc writes `\` and a reference as they are.

<a id="md-lnk-03"></a>**MD-LNK-03 Empty or unusable links.** A link with no destination renders its content as plain inline text. A link with empty link text renders the destination as the link text (`[url](url)`), except for internal links, which render nothing. A destination longer than 4096 bytes is not usable. A destination whose scheme is `javascript`, `vbscript` or `data` is not usable either: the link text stays as text. DocSight reads the scheme as a browser does: ASCII case-insensitive, after leading white space and control characters, with tab and line-end characters inside it ignored. The test comes after [MD-LNK-02](#md-lnk-02), so a destination such as `javascript&#58;x` has no scheme at all. A link inside link text starts no second link: its text stays in the outer link.

**Deviation from anydoc:** anydoc writes a link with any scheme, `javascript:` included, and so can write a link that runs a script when a reader follows it. DocSight keeps the text and drops the destination for `javascript`, `vbscript` and `data`. No file of the corpus has such a destination, so the rule changes no corpus output. A link to a `file:` target stays: it is a link to another document of the author, and it does not fetch anything when a viewer shows the page (an image with a `file:` target is different, [MD-LNK-05](#md-lnk-05)).

<a id="md-lnk-04"></a>**MD-LNK-04 Internal links and anchors.** `w:hyperlink w:anchor`, `HYPERLINK \l "name"` and a URL that starts with `#` render as `[link text](#name)`, where `name` is the bookmark name. DocSight keeps ASCII letters, digits, `-`, `.`, `_`, and `~` in the fragment and percent-encodes every other UTF-8 byte (`%XX`). A link to a name whose bookmark has not been read yet stays a link, because the bookmark may still come.

DocSight writes `<a id="name"></a>` at a `w:bookmarkStart` only when an internal link to that name has already shown text (a **linked** name). It decides in one pass, in the order of reading, and never looks ahead. Every other bookmark that is shown writes no anchor, and its name is **passed**: an internal link to a passed name is not a link, and its text is written as plain text.

1. A name is linked at the end of an internal link (`</w:hyperlink>`, the end of the field result, or the end of the paragraph that closes it) when DocSight accepted visible text for that link: text that is not white space, an image, or a check box. These links name nothing: a link with empty, white-space or hidden text ([MD-LNK-03](#md-lnk-03)), a link inside the text of another link (the outer link counts with its own name), and a link in a code paragraph ([MD-BLK-12](#md-blk-12)), which writes no link.
2. Links in a note count in the order of the second pass, when the definitions are written after the body ([MD-NOTE-03](#md-note-03)). A link in a note to a bookmark of the body is text, because the body has been read. A link in the body to a bookmark in a note gets the anchor in the definition. A bookmark in a text box ([MD-SPC-01](#md-spc-01)) is read at its place in the source, like any other. The notes probe and a note that is read only for the sidecar open no link and pass no name, so nothing they read changes the output.
3. A bookmark that sits inside the text of its own link is passed: the link has not ended yet, so the anchor is not written, and the link has no target in the output.
4. `_GoBack` and the `_Toc`, `_Ref` and `_Hlt` bookmarks that Word writes have no special case. A link to a `_Toc` bookmark, in the body or in a table of contents ([MD-SPC-07](#md-spc-07)), gets its anchor.
5. An anchor inside a word moves to the start of the word. A word is a run of letters, digits and combining marks. The move happens only when the anchor sits between two word characters and the word starts in the text before it that has one style (the text is in one run, or in runs that touch and share their emphasis). A word that goes on in text with another style, and an anchor next to white space or punctuation, stay where they are.
6. The result does not depend on the size of the buffers, the size of the reads, `MaxOutputBytes`, or on whether a recorder is attached.

The anchor itself is written like this:
- A paragraph holds at most 64 anchors, and a name longer than 1024 bytes gets no anchor. In the id, DocSight writes the name as it is, except that `&`, `<`, `>`, and `"` become entities and `|` in a table cell becomes `&#124;`. Duplicate bookmarks with one linked name produce duplicate anchors. An anchor that waits in the paragraph that holds a text box stays with that paragraph. An anchor that waits between blocks when a paragraph of a text box starts goes to that paragraph ([MD-SPC-01](#md-spc-01)).
- The anchor sits in the inline flow at the bookmark position. In a heading it is part of the heading text ([MD-BLK-06](#md-blk-06)). Inside link text, DocSight writes it directly before the link.
- A `bookmarkStart` outside a paragraph (child of the body, a row, or a cell), and an anchor in a paragraph with no other visible content, move to the start of the next paragraph in the same container. If there is none, DocSight drops the anchor.
- DocSight drops an anchor inside a code block or inside text that is not rendered (hidden or deleted text). A bookmark in such text is neither linked nor passed.
- An anchor is not text. It never splits a styled span or run merge ([MD-INL-03](#md-inl-03)). For escaping it counts as a non-space character at its position ([MD-ESC-03](#md-esc-03)): a delimiter next to it is judged as if `<` or `>` stood there, and text after an anchor at the start of a line is not at the start of the line ([MD-ESC-04](#md-esc-04)).

**Limit.** The names live in a table of at most 8,192 names (`MaxLinkTargets`), in at most 16,384 slots (144 KiB), so the table is never more than half full. It grows from 256 slots (the hash arrays are ordinary arrays, not rented ones), and a document with no bookmark and no internal link takes none. A name is 64 bits of hash, so two names with one hash would be one name. When the table is full a new name is not recorded: a link to it writes no anchor later, a bookmark with that name writes no anchor, and later links to a bookmark that was not recorded stay links, as for a missing bookmark ([MD-LIM-01](#md-lim-01)). The links of a table of contents ([MD-SPC-07](#md-spc-07)) add names to the same table and stay inside the same bound. The largest main part of the corpus holds 3,628 bookmarks.

**Edge that stays.** A link that named its bookmark and is then not written has left an anchor that nothing targets. This happens when a chain of paragraphs with deleted marks ([MD-SPC-04](#md-spc-04)) ends in a code paragraph, or when a limit error drops the piece that holds the link. The sidecar names MD-LNK-04 for it (`structure` with `feature: "anchors"`).

**Deviation from anydoc:** anydoc scans the whole document before it writes, so it can write an anchor for a link that comes before and after the bookmark, and it writes no anchor that no link names. It also resolves a link to the slug of a heading. DocSight reads once and cannot look ahead:
- A link that comes after its bookmark is plain text, and the bookmark has no anchor. In the corpus this turns 291 links in 49 files into text (the sidecar has `structure links_internal -1` for each of them); the links before their bookmark, which are 93% of the links, keep their anchors. The exact rule would cost a second pass over the main part of every document with a bookmark.
- The target is the bookmark name, not a heading slug, and a link to a bookmark that is missing stays a link.

Across the corpus the rule takes the anchors from 11,242 in 801 files to 2,159 in 74 files, and every anchor that remains is targeted by a link in its output.

<a id="md-lnk-05"></a>**MD-LNK-05 Images.** A drawing (`w:drawing`, `w:pict`, `w:object`) writes at most one thing, at the position of the drawing, in a paragraph, heading, list item, table cell, link text, text box or note. The image source and alt text decide the output:
- An image whose relationship is external and has a usable target renders `![alt](url)`. The relationship is `r:embed` of the first `a:blip`, else its `r:link`, else `r:id` of the first `v:imagedata`. The target is usable when it is not empty, not longer than 4096 bytes, and its scheme is not `file`, `javascript`, `vbscript` or `data` ([MD-LNK-03](#md-lnk-03)). `http`, `https`, `mailto` and relative targets are kept, and the destination is written as in [MD-LNK-02](#md-lnk-02).
- An embedded image renders its alt text as plain text. The output does not mark the text as an image, and the text has no emphasis, also in a bold run.
- An image whose target is not written (`file:`, a script scheme, a missing relationship) renders its alt text as plain text too.
- An image without alt text, and no usable external target, renders nothing.
- A drawing that holds no picture and no object renders its alt text, if it has any.

Alt text is the `descr` attribute of the first `wp:docPr` of the drawing, when that element comes before any text box. DocSight reads no other attribute: not `title`, not `name`, and not the `alt` and `o:title` attributes of VML. It cleans the text as in [MD-INL-06](#md-inl-06) (a line break is a space), trims it, and keeps at most 4096 bytes, cut at a code point ([MD-LIM-01](#md-lim-01)). It escapes the alt text of `![alt](url)` as in [MD-ESC-05](#md-esc-05); alt text that is written as plain text is escaped as the text it is, in its place in the line. A VML image (`v:imagedata`) has no `wp:docPr`, so it has no alt text unless the same `w:object` carries a drawing that has one. A drawing that holds a text box renders only the text box ([MD-SPC-01](#md-spc-01), [MD-SPC-11](#md-spc-11)). A SmartArt diagram writes its points and no alt text ([MD-SPC-09](#md-spc-09)). A chart writes its title and table, and no alt text ([MD-SPC-08](#md-spc-08)).

An image is shown where text is shown: a hidden run, a deleted table row, a field instruction and the content of a check box control drop it ([MD-DOC-05](#md-doc-05), [MD-SPC-04](#md-spc-04), [MD-SPC-05](#md-spc-05)), and the deviation sidecar reports its alt text as dropped text. DocSight never opens a picture, so the size of the pictures does not change memory use. A `w:object` that holds a `w:drawing` is one drawing: the inner element is read as part of the outer one.

**Spacing.** When the character directly before the alt text is a letter or digit and the alt text starts with one, DocSight writes one space between them. The same holds for the end of the alt text and the character that follows it. "Directly" means with no white space, break, link boundary or other item between, and the next character can be in another run. A space is also written next to an image whose target is not written. The same rule applies to the line of [MD-SPC-10](#md-spc-10).

**Deviation from anydoc:** anydoc writes the alt text of an embedded image with no space on either side, so `Stop outline` before `Post` becomes `Stop outlinePost`. This happens in 359 words in 126 files of the corpus (the deviation sidecar counts them), and the glued word is one word to a reader and to a search. DocSight adds one space. The deviation sidecar reports each glued word as `replaced-text` (`outlinePost` with `outline Post`), also when the word runs through several pieces of alt text and plain text. anydoc writes `file:` targets, which are paths of the author (24 of the 28 linked images of the corpus, 22 of them in one file) and which some viewers fetch over SMB when they show the page. DocSight writes the alt text only, and the sidecar reports the words of the target that anydoc writes, as dropped text. A target with the scheme `javascript`, `vbscript` or `data` is not written for the same reason. anydoc counts an image with no alt text as note content ([MD-NOTE-02](#md-note-02)). anydoc reads every `mc:Choice` and `mc:Fallback` of a drawing, and DocSight reads the branch that [MD-SPC-12](#md-spc-12) selects.

**Alt text is document content.** Word does not show it on the page, so it can hold anything that the author, or the program that made the picture, typed: a file name, a path with a user directory (564 of the `descr` values of the corpus are file names, paths or URLs), or text for a reader that a page hides. DocSight copies it as it copies every other text.

<a id="md-lnk-06"></a>**MD-LNK-06 Hyperlink with relationship and anchor.** A `w:hyperlink` with both `r:id` and `w:anchor` renders the relationship target followed by `#` and the anchor (`[text](file.docx#bookmark)`).

**Deviation from anydoc:** anydoc ignores `w:anchor` when the relationship resolves, so the fragment is lost. DocSight keeps the fragment because Word writes both attributes for a link to a bookmark in another file.

<a id="md-lnk-07"></a>**MD-LNK-07 HYPERLINK field instruction.** DocSight reads the keyword `HYPERLINK` case-insensitively and applies these rules:
- The first word that is not a switch argument is the URL. A quoted URL may contain `\"` and `\\`.
- `\l "frag"` appends `#frag` to the URL. Without a URL, `\l` makes an internal link ([MD-LNK-04](#md-lnk-04)).
- `\o` and `\t` take one argument, which DocSight ignores. A switch followed directly by another switch has no argument.
- A URL that starts with `#` is an internal link.
- A field whose result is empty produces no link.

### Footnotes and endnotes

<a id="md-note-01"></a>**MD-NOTE-01 Reference.** A footnote or endnote reference renders `[^n]` with no surrounding space. Footnotes and endnotes share one numbering sequence. DocSight assigns `n` in order of first reference in the document as it reads it, starting at 1, not the source id. The number does not depend on buffer sizes or on `MaxOutputBytes`. A note that no reference points to gets its number when DocSight writes its definition ([MD-NOTE-03](#md-note-03)). A note keeps the number it first received. A reference in a note gives the note it names a number when DocSight writes the definition that holds the reference.

A reference is dropped, and writes nothing, in these cases:
- The note has no definition that shows something: it is blank, missing, or of a skipped type, or it is above the limit of [MD-LIM-04](#md-lim-04) ([MD-NOTE-02](#md-note-02)). The reference has no `w:id`, or its id is not a 32-bit integer.
- The text that holds the reference is not shown: a hidden run, a deleted table row, a text box that is not shown, as for any other content ([MD-DOC-05](#md-doc-05), [MD-SPC-04](#md-spc-04)). A reference in the instruction of a field is dropped too ([MD-SPC-05](#md-spc-05)), because the instruction is not shown. Unlike the other cases, it does not make the note dropped ([MD-NOTE-02](#md-note-02)).

A reference in a table cell, a heading, a list item, a text box ([MD-SPC-01](#md-spc-01)) or a note counts. A reference in link text is written after the link ([MD-ESC-07](#md-esc-07)). `w:customMarkFollows` is ignored: the custom mark that follows is ordinary text.

**Deviation from anydoc:** anydoc numbers a note in a note at the reference that names it, depth first, and DocSight numbers it when it writes the host definition. anydoc writes a reference in hidden or deleted-row text, and DocSight drops it. anydoc writes a reference inside link text in the label, and DocSight writes it after the link.

<a id="md-note-02"></a>**MD-NOTE-02 Skipped notes.** DocSight ignores notes of type `separator`, `continuationSeparator`, or `continuationNotice`, and notes with no usable `w:id`. A note is blank when it has no visible content: no text that is shown, no check box, no image that writes something ([MD-LNK-05](#md-lnk-05)), no embedded object line ([MD-SPC-10](#md-spc-10)), no chart or SmartArt drawing whose relationship names a part of the package ([MD-SPC-08](#md-spc-08), [MD-SPC-09](#md-spc-09)), and no table cell with such content. A note whose only content is such a drawing is not blank even when the part then writes nothing; its definition is the bare line `[^n]:` ([MD-NOTE-03](#md-note-03)). DocSight drops a blank note and its references. A pre-pass over the notes parts finds the blank notes before the body is read, so DocSight knows at each reference whether to drop it. The pre-pass records only notes that are not blank, so a part of blank notes cannot use up the limit of [MD-LIM-04](#md-lim-04). For a duplicate id, the first definition that is not blank wins.

A note that every reference to it dropped, because its text is not shown, is dropped with its references. It is part of the hidden content ([MD-DOC-05](#md-doc-05)). DocSight decides this when it reaches the note in its part. A reference that a later note shows, to a note that DocSight dropped before, is dropped too, because the definition cannot be written after its turn has passed. A reference in the instruction of a field is not text, and DocSight drops it ([MD-SPC-05](#md-spc-05)), but it does not hide the note: it is not a reference in hidden content. A note that only such references point to is a note that nothing refers to, and it is written like a note that never had a reference in the source ([MD-NOTE-03](#md-note-03)). Its definition then has no reference in the body, so a Markdown renderer lists it as an unreferenced definition.

**Deviation from anydoc:** anydoc treats a note as blank only when every block is an empty paragraph, so it writes a note that holds only hidden text, and the references to it. DocSight drops them. The deviation sidecar reports the words, the references and the definition.

**Deviation from anydoc:** anydoc counts every image as content, also one with no alt text, so it numbers such a note, writes the reference, and skips the definition because its body is empty: a reference with no definition. DocSight counts an image as content only when it writes something: alt text, a linked image, or an object line. A note whose only content is an image with no alt text is blank, and DocSight drops it and its references. The corpus has no such note.

**Known residuals.** These kinds of note differ from anydoc in a way that the sidecar does not report:
- A note whose only content is a reference to another note. The pre-pass counts no visible content, so DocSight drops the outer note and its reference, and a reference inside it does not count toward keeping its target. anydoc counts a note reference as content, so it keeps the outer note. No file of the corpus has this.
- A reference inside text that DocSight drops around it: the content of a check box control. DocSight writes the reference and drops the text next to it, which is the same text rule as for any other content ([MD-SPC-05](#md-spc-05)). anydoc keeps all of it. No file of the corpus has this.
- A note whose only content is a symbol (`w:sym`, for example `tdf121441.docx`). anydoc drops the symbol ([MD-INL-08](#md-inl-08)), so it finds the note blank and drops the note and its reference. DocSight keeps the symbol, so the note shows something and is written: `[^1]♣` with the definition `[^1]: ♣`. The symbol is a deviation of [MD-INL-08](#md-inl-08), and the note follows from it.
- A note whose only content is a chart or a diagram whose part writes nothing: a chart with no title and no table (a scatter chart), a damaged part, or a part that comes after the budget of [MD-LIM-08](#md-lim-08) was spent. anydoc finds the note blank and drops it with its references. DocSight counts the drawing as content without opening the part ([MD-NOTE-02](#md-note-02)), so it writes the reference and the bare definition `[^n]:`, and the corpus tool counts the note in `NotesWithoutOutput`. The corpus has no such note.
- A note whose only content is an embedded image with no alt text. See the second deviation above.

<a id="md-note-03"></a>**MD-NOTE-03 Definitions.** DocSight appends definitions at the end of the document, in the file order of the notes parts (`footnotes.xml`, then `endnotes.xml`). Each definition is its own block and carries the number from [MD-NOTE-01](#md-note-01). The numbers can therefore appear out of order. Here the first note in the file was referenced second:

```markdown
Text[^1] and more[^2].

[^2]: Stored first in the file, referenced second.

[^1]: Stored second in the file, referenced first.

    Second paragraph, indented four spaces.
```

**Deviation from anydoc:** anydoc writes definitions in number order, which needs every note held until the end of the body. DocSight writes them in file order, and GitHub renders both the same.

Between definitions the separator is one blank line, as in [MD-DOC-01](#md-doc-01). The first line of the first block of a definition starts with `[^n]: `, and each later non-empty line of the definition starts with four spaces. A heading is a block like any other, and a heading that comes first is written on the first line: `[^1]: # Head`, as anydoc does. The next block is indented by four spaces. A heading that is not the first block is indented ([MD-BLK-03](#md-blk-03)). Blank lines stay blank. A hard break, a list and a table in the definition continue on indented lines. A note referenced from inside another note takes the next number unless it already has one. DocSight writes a note that no reference points to at its file position, with the next free number, unless the note is blank.

A definition whose blocks write nothing still gets the line `[^n]:`, so that every reference in the output has a definition. This happens when the pre-pass finds visible content that the writer then does not write, for example text in a table cell that a vertical merge covers. The conversion counts these definitions, and the count is 0 for every document in the test corpus.

A list in a note uses the list counters of the body, and goes on counting where the body left them ([MD-LST-02](#md-lst-02)). A note that is written before another one steps the counters first.

Notes referenced inside table cells render `[^n]` in the cell. DocSight still places the definition at the end.

The definitions are written after the body, so the body is complete before the first note is read. A limit error in a notes part ([MD-LIM-05](#md-lim-05)) therefore comes after the body and the notes before it are written, and the output before the error is valid Markdown. When the output is truncated in the body, no definition is written ([MD-DOC-06](#md-doc-06)).

## 4. Lists

<a id="md-lst-01"></a>**MD-LST-01 Bullet or ordered.** The list type comes only from the numbering level's `numFmt`. `bullet` renders `- `. `decimal` renders `N. `. `none` renders no marker and is treated as a paragraph. Unknown formats (ordinal, CJK, and so on) render as decimal. A level that its definition leaves out is a bullet that starts at 1. A paragraph is also an ordinary paragraph when its `numId` names no `w:num`, when the `w:num` names no `w:abstractNum`, or when the document has no numbering part. The numbering part is the target of the `numbering` relationship of the main part. If that relationship is missing, DocSight uses `numbering.xml` next to the main part. A numbering part that DocSight cannot read as XML (for example, because of an unsupported encoding) is the same as no numbering part. A numbering part that passes a limit stops the conversion ([MD-LIM-07](#md-lim-07)).

<a id="md-lst-02"></a>**MD-LST-02 Counters and start numbers.** DocSight numbers list items as Word does:
- Counters belong to the abstract numbering definition (`w:abstractNum`). All `w:num` elements that point to the same definition share one set of counters. A list that continues after an interruption keeps counting.
- Counters are document-wide. The body, text boxes, footnotes, and endnotes all use the same counters, in the order in which DocSight writes the paragraphs. A text box steps the counters at its position in the body. The paragraphs of a note step them when DocSight writes the definition ([MD-NOTE-03](#md-note-03)), after the body. A note that DocSight drops does not step them.
- A `startOverride` in a `w:lvlOverride` applies at the first paragraph that uses that `w:num` at that level. It sets the counter to the override value, also when other instances of the definition have counted already. Later paragraphs continue from it. A level that restarts later ("restart" below) starts at the override value too.
- When a paragraph uses level L, deeper levels restart. `lvlRestart` controls this. If it is absent, a level restarts when any higher level is used. `0` means never restart. A value N restarts the level when level N or any higher level is used. N counts from 1. A level with the format `bullet` or `none` counts and restarts like any other level.
- The first number of a level is its `w:start`, which is 1 when absent, and 0 when negative. The counter stops at 2147483647. Further items then keep that number ([MD-LST-11](#md-lst-11)).
- `numId` 0 suppresses numbering.
- An ordered list starts at its actual number. A Markdown renderer uses only the first number. DocSight writes later items as `start + index`.

```markdown
1. One

Interrupting paragraph.

2. Two continues
```

**Deviation from anydoc:** anydoc keeps one counter per `w:num`. In its `text.docx` fixture, `numId` 5 (with `startOverride` 4) and `numId` 4 share one definition. anydoc writes `- IV. Roman starting at four` and then `- I. Roman five`. DocSight writes `- V. Roman five`, as Word numbers it.

<a id="md-lst-03"></a>**MD-LST-03 Roman and alphabetic levels.** GFM has no roman or alpha lists. These render as bullets with the literal marker: `- iv. text`, `- B. text`, `- aa. text`. Alphabetic markers use bijective base 26 (`z`, then `aa`). A roman number renders as decimal digits when it is 0 or above 3999, and an alphabetic number renders as `0` when it is 0. DocSight escapes the marker like text at line start ([MD-ESC-04](#md-esc-04)).

<a id="md-lst-04"></a>**MD-LST-04 Composite markers.** If `lvlText` produces a marker that differs from `N.` (for example `1.2)` or `(a)`), the item renders as `- <marker> text`. DocSight strips control characters from the marker and escapes it. A marker equal to the default `N.` uses native Markdown numbering. `lvlText` has the placeholders `%1` to `%9`, which stand for the numbers of the levels 1 to 9. A level that has not begun to count shows its start value. A placeholder shows the number in the format of its level, or in decimal when `isLgl` is on. A `lvlText` with no text, or that has only control characters, gives the default marker. DocSight keeps at most 96 bytes of `lvlText` and writes at most 64 bytes of marker: the expansion stops before the first piece that does not fit. A marker therefore never grows with the document, whatever its placeholders.

<a id="md-lst-05"></a>**MD-LST-05 Nesting and indent.** A nested list sits inside its parent item. Continuation lines and nested lists are indented by the width of the Markdown marker of the parent item: 2 for `- `, 3 for `1. `, 4 for `10. `. The indent adds up from parent to child. The literal marker of a roman, alphabetic or composite level ([MD-LST-03](#md-lst-03)) is text of the item and does not count: `- iv. text` also indents its children by 2. An `ilvl` above 8 counts as 8.

The first item of a nested list follows the text of its parent item directly. When that item could not interrupt a paragraph in CommonMark, a blank line comes before it ([MD-LST-07](#md-lst-07)).

Nesting is relative to the first item of a list run. That item is a root item, at indent 0, whatever its `ilvl`. A later item with a higher level than its predecessor nests in the predecessor, one step deeper, also when it skips levels. A later item with a level lower than the first item is written at the level of the first item, and its level then becomes the root level: an item after it with a higher level nests in it.

```markdown
- First item (ilvl 2)
- Later item (ilvl 0), written as a sibling
```

**Deviation from anydoc:** anydoc takes the lowest level of the whole list run as the root level and puts earlier, deeper items in an empty item. That needs the entire run before the first item. DocSight writes each item as it reads it and takes the first item as the root.

**Deviation from anydoc:** anydoc indents the children of an item that has a literal marker by the width of the marker and its label (6 for `- ii) `). CommonMark reads such a line, when it is 4 or more columns inside the item, as text of the item, so a Markdown parser loses the nested items and shows them as text of their parent. DocSight indents by the width of the Markdown marker, so the nested items stay items. The deviation sidecar reports the items that anydoc loses as `structure` entries.

```markdown
1. One
   - Child
     - Grandchild
2. Two
```

<a id="md-lst-06"></a>**MD-LST-06 Further blocks in an item.** A `.docx` paragraph with numbering is one item, and the next numbered paragraph is the next item. An unnumbered paragraph does not continue an item, even if it has an indent: it ends the list ([MD-LST-08](#md-lst-08)). An item has no further blocks. A text box ([MD-SPC-01](#md-spc-01)), a display equation ([MD-MTH-02](#md-mth-02)), a chart ([MD-SPC-08](#md-spc-08)) and a SmartArt diagram ([MD-SPC-09](#md-spc-09)) are not nested in the item. Their blocks are ordinary blocks of the container, and a list that a text box holds is a list of its own. If the item has text before the block, DocSight writes the item, and the blocks and the text after them are ordinary blocks after it, so the list ends there ([MD-LST-08](#md-lst-08)) and its counter goes on. If the blocks come first, they come first, and the item follows with the text after them.

**Deviation from anydoc:** anydoc writes the blocks of a text box, a display equation, a chart and a SmartArt diagram as further blocks of the item. DocSight does not nest them, because the size of the item would then depend on the size of the box, and the text of the box would depend on the marker of the paragraph around it.

<a id="md-lst-07"></a>**MD-LST-07 Tight and loose.** DocSight decides the separator for each pair of neighboring items, not for the whole list. An item has several blocks if its paragraph produced further blocks ([MD-LST-06](#md-lst-06)); a nested list does not count. A blank line separates item k from item k+1 when item k or item k+1 has several blocks or contains a blank line. Otherwise `\n` separates them.

One more blank line is needed for the first item of a nested list. That item directly follows the text of its parent item, so it interrupts a paragraph. CommonMark lets an item interrupt a paragraph only when it is a bullet item with content, or an ordered item whose number is 1. A nested item that is ordered with another number, or empty, would otherwise be text of the parent: `  3. text` is a paragraph line. DocSight writes a blank line before such an item, so it parses as a list item. The parent item then renders as a loose item, and the text does not change:

```markdown
- parent

  3. third
  4. fourth
```

**Deviation from anydoc:** anydoc makes every separator in a list loose as soon as one item has several blocks. DocSight decides per pair of items because it cannot see later items before it writes the separator, and a CommonMark renderer may wrap only some items in paragraphs.

**Deviation from anydoc:** anydoc counts a nested list as a second block, which makes the whole parent list loose. DocSight keeps nested lists tight when the item contains only one paragraph and one list. Only further blocks from the item paragraph make an item count as several blocks.

<a id="md-lst-08"></a>**MD-LST-08 Lists after other blocks.** Any non-list block ends the list. A list that follows resumes the counter ([MD-LST-02](#md-lst-02)) but starts a new Markdown list. A paragraph with no output ([MD-DOC-04](#md-doc-04)) is no block and does not end the list. A table, a heading and a code block do end it. A list item inside a table cell is not a block of the list ([MD-TBL-05](#md-tbl-05)), but it steps the counters.

**Deviation from anydoc:** anydoc ends a list at every paragraph, also at one with no output. DocSight keeps the list open, so the items on both sides of such a paragraph are one Markdown list.

<a id="md-lst-09"></a>**MD-LST-09 Adjacent distinct lists.** When two lists with different `numId` or marker kind are adjacent with no block between them, DocSight writes them so that a Markdown parser does not merge them. The marker kind is *bullet* (a plain bullet, and a literal marker, which is a bullet with a label) or *ordered* (a native number). Two adjacent lists of the same kind with different `numId` differ in the marker character: bullets alternate `-` and `*`, and ordered lists alternate `.` and `)`. A blank line separates them. A bullet list and an ordered list never merge, so a list of the other kind starts again with `-` or `.`. The rule holds at every depth: two lists that follow each other inside one parent item are adjacent. A nested list that starts in a new parent item starts again with `-` or `.`. A text box ([MD-SPC-01](#md-spc-01)) ends the list around it, and the list in the box and the list after the box are adjacent lists in this sense: the marker alternates on both sides of the box, for bullets and for ordered lists, with the same or another `numId`. A block between them, such as a paragraph of the box, ends the adjacency.

**Deviation from anydoc:** anydoc writes `-` and `N.` for every list, so it writes adjacent lists that a parser merges. DocSight chooses separate lists, because the document has separate lists. This holds also for the list in a text box and the list around it, which anydoc nests in one item ([MD-LST-06](#md-lst-06)) and which would be one list in a parser if both used the same marker. The alternation changes no word of the output, and the deviation sidecar does not report it.

```markdown
1. Two-one

10) Ten-start
```

**Deviation from anydoc:** anydoc writes both lists with `N.`. CommonMark merges them into one list, so the second start number is lost.

<a id="md-lst-10"></a>**MD-LST-10 Empty items.** An empty item keeps its marker and its number (`-` alone, `3.` alone). An item is empty when its paragraph has no text, or only white space, or only text that DocSight drops ([MD-DOC-05](#md-doc-05)). It is a block ([MD-ORD-02](#md-ord-02)). A list item in a table cell has no marker when it is empty ([MD-TBL-05](#md-tbl-05)), and so has one in a layout container ([MD-TBL-08](#md-tbl-08)), whose content comes from its cell. A numbered paragraph that a text box, a display equation, a chart or a SmartArt diagram splits and that has no text of its own, once the block is written, is not an empty item: it writes no item and steps its counter ([MD-SPC-01](#md-spc-01)).

**Deviation from anydoc:** anydoc writes an item that holds the blocks of the text box, so its list has one item more.

<a id="md-lst-11"></a>**MD-LST-11 Large numbers.** An ordered number above 999999999 renders as `- <number>. text` ([MD-LST-03](#md-lst-03)) because CommonMark limits list numbers to nine digits. The marker is escaped like any literal marker, so the output is `- 1000000000\. text`: without the backslash, a parser would read `1000000000. text` as a nested list. Every item whose number is above 999999999 takes this form, whatever the number of the item before it.

<a id="md-lst-12"></a>**MD-LST-12 Tables in list items.** Removed. In a `.docx` file a table is never a numbered paragraph, and any table ends the list ([MD-LST-08](#md-lst-08)). A table inside a text box in an item is an ordinary block of the container, not a block of the item ([MD-LST-06](#md-lst-06)).

<a id="md-lst-13"></a>**MD-LST-13 Numbering from paragraph styles.** A paragraph style can carry `numPr`. The rules are:
- A direct `numPr` on the paragraph merges with the style's `numPr` property by property.
- The style's `numId` selects the list. It is the first `numId` along the `basedOn` chain of the style, and the value 0 switches numbering off. DocSight ignores an `ilvl` in the style's `numPr`.
- The level is the direct `ilvl` of the paragraph when it has one. Otherwise it is the level of the list whose `w:pStyle` names the paragraph style, or else the style that is nearest in its `basedOn` chain and that a level names, and 0 when no level names any of them. This also holds when the direct `numPr` gives the `numId`.
- A paragraph with a style that has a numbered heading level keeps the heading rules ([MD-BLK-04](#md-blk-04)).

<a id="md-lst-14"></a>**MD-LST-14 Indirect and overridden definitions.** A definition that has `numStyleLink` takes its levels from another definition. DocSight follows the link from the abstract definition to the numbering style, to the `numId` in the `numPr` of that style, and to the definition of that `w:num`, and it follows a chain of such links. If the numbering style has no `numId`, the definition whose `w:styleLink` names the style holds the levels. A link that leads nowhere, and a chain with a cycle, leave the definition with its own levels; DocSight never fails on them. The counters belong to the definition that holds the levels ([MD-LST-02](#md-lst-02)). If several definitions or instances have the same id, the last one wins. A `w:lvlOverride` with a nested `w:lvl` replaces the level. In that replacement `lvl`, `start` and `lvlRestart` have no effect. Only `startOverride` changes the start.

**Deviation from anydoc:** anydoc honors `start` in a replacement `lvl`. DocSight ignores it, as Word does ([MS-OI29500](https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/8f145055-5422-4df0-933d-e67a81c633cd) section 17.9.25).

**Deviation from anydoc:** anydoc follows `numStyleLink` only through the `numId` of the numbering style, and it fails on a cycle. A definition whose style has no `numPr` keeps its own levels in anydoc, which are usually bullets. DocSight finds the definition through `styleLink` too, as Word does, and keeps the own levels on a cycle.

## 5. Tables

<a id="md-tbl-01"></a>**MD-TBL-01 Format.** Every table renders as a GFM pipe table. Each row is `| cell | cell |`, with one space on each side of cell text. An empty cell is `|  |`.

```markdown
| Name | Qty |
| --- | --- |
| Bolt | 4 |
```

<a id="md-tbl-02"></a>**MD-TBL-02 Header row.** DocSight chooses the header row in this order:
1. If the first row has `trPr/tblHeader`, that row is the header. A value of `0`, `false`, `off` or `none` switches the marker off. Only the first row can be a header, also when Word marks more rows.
2. If the first row has no marker, DocSight promotes it when all of these are true. The checks read the plain text of the cells. A cell with a heading, a list item, a display equation or a nested table has no plain text.
   - The table has at least two rows (after [MD-TBL-04](#md-tbl-04)). The first row has no cell with a span, and no vertical merge reaches the second row from it.
   - The first row has the most common width of the next 50 rows. Fills and spans count as columns. If two widths are equally common, the wider one counts.
   - The last column with text in the 51 rows is not past the last column of the first row. Every label in the columns up to it has text (the first column can be empty, as in an index column), has one line, and differs from the labels before it (compared in lower case).
   - The columns decide. A column is *typed* when at least 9 of 10 of its non-empty cells below the label have one type, checked in the order number, boolean, date, text. A typed column of numbers, booleans or dates under a label of text votes for the header. Such a column under a label that is not text votes against it. When any column voted, the first row is the header if more columns voted for it than against it.
   - When no column voted, a label that recurs among the cells below it in its column makes the first row data. Otherwise the first row is the header when every label has at most 64 characters.
3. Otherwise the header is an empty row of `|  |` cells, followed by `| --- |`.

The types are: a number (an optional sign and `%` suffix, digits with `,`, `_` or space as separators, either decimal mark, an exponent), a boolean (`true`, `false`, `yes`, `no`, in any case), a date or time (three numeric parts split by `-`, `/` or `.`, with an optional time, or a bare clock time), and text for everything else.

**Deviation from anydoc:** none. This is the rule of anydoc (`resolve_header_rows`), which an earlier version of this contract summarized in part. A table that overflows the table buffer decides on the buffered rows ([MD-LIM-03](#md-lim-03)).

<a id="md-tbl-03"></a>**MD-TBL-03 Merged cells.** A cell with `gridSpan` N renders its content in the first column. The N-1 covered columns render as empty cells. A `vMerge` continuation cell renders as empty. DocSight does not repeat spans. A `vMerge` continuation covers its cell only when the row above has a cell in the same grid column. Otherwise (the first row, or a row above that is shorter) the cell starts a merge and DocSight keeps its content. DocSight matches merges by grid column index, so `gridBefore` and `gridAfter` shift correctly. A covered cell has no content: DocSight drops its paragraphs and nested tables.

DocSight lays out at most 1000 grid columns. A `gridSpan`, `gridBefore` or `gridAfter` above that, or a value that does not fit an integer, counts as 1000. A value that is not a number is 1 for `gridSpan` and 0 for the others. A row with cells beyond column 1000 folds their text into the last column, separated by `<br>`.

A legacy `hMerge` continuation cell folds into the cell that starts the merge. DocSight appends its content to the origin cell, separated by `<br>`, and renders the covered column as an empty cell.

```markdown
| Wide |  | End |
| --- | --- | --- |
| a | b | c |

| legacy start<br>legacy cont |  |  |
```

The first table is the output for a first row that has `tblHeader`. Without the marker, a first row with a merged cell is not a header ([MD-TBL-02](#md-tbl-02)), so the header is empty.

<a id="md-tbl-04"></a>**MD-TBL-04 Trailing blank rows and columns.** DocSight removes trailing rows whose cells are all empty, also when a span or a merge covers them. It removes trailing columns that are completely empty and not covered by a span. Interior blank rows and columns stay. A table that has no content after trimming produces no output. Text that DocSight drops (hidden text) is content in anydoc, so a trailing row or column that holds only such text is blank in DocSight and not in anydoc.

**Deviation from anydoc:** the deviation sidecar reports the cells that this difference adds or removes.

<a id="md-tbl-05"></a>**MD-TBL-05 Cell flattening.** A cell is one line. DocSight flattens each block in the cell as follows:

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

The delimiter of a code span is the shortest run of backticks that is longer than every backtick run in the content. If the content starts or ends with a backtick, one space pads each side. Newlines in code become spaces, and a TAB is a space. The code of the adjacent code paragraphs of a cell is one span, written at the next block of another kind or at the end of the cell. The content is trimmed at both edges. A run of code that is larger than the paragraph buffer is written as one span for each part (a part ends at the last line end in the buffer, or at the end of the buffer), and the parts are further blocks of the cell, so their boundaries depend on the buffer, as in [MD-LIM-03](#md-lim-03).

DocSight joins the flattened lines of a cell with `<br>`. It trims whitespace at the edges of each line and removes empty lines. A heading in a cell is bold text, whatever its level. The blocks of a cell are one inline container, so the escaping of a delimiter looks at the earlier blocks too, escapes every backtick, and escapes the characters that could close an opener of an earlier block ([MD-ESC-03](#md-esc-03)).

A paragraph is a list item when the numbering rules make it one ([MD-LST-01](#md-lst-01), [MD-LST-13](#md-lst-13)). The marker is the same as in a block, and the counters are the same ([MD-LST-02](#md-lst-02)): a bullet level gives `• `, a decimal level whose marker is the default gives its number and a dot (`3. `), and every other marker gives its literal marker, escaped as text in a table cell ([MD-LST-03](#md-lst-03), [MD-LST-04](#md-lst-04)). A cell has no nesting, no indent and no alternating markers. An item with no text in a cell writes nothing, not even its marker, but it still advances the counters.

**Deviation from anydoc:** the counters of anydoc belong to the `w:num`, not to the definition ([MD-LST-02](#md-lst-02)), so the number of an item in a cell can differ. The deviation sidecar reports the markers that differ in text.

<a id="md-tbl-06"></a>**MD-TBL-06 Line breaks in cells.** A hard break in a cell is `<br>`. A raw newline never appears in a cell.

<a id="md-tbl-07"></a>**MD-TBL-07 Pipes in cells.** `|` in text is `\|`. In code spans, `\|` is also used, and DocSight doubles a backslash run before the pipe so that the escape holds. Link destinations encode `|` as `%7C` ([MD-LNK-02](#md-lnk-02)).

<a id="md-tbl-08"></a>**MD-TBL-08 Layout tables.** A table with exactly one row, one cell and a grid of at most one column, and no span, merge or fill, is a layout container. DocSight writes its content as normal blocks and no pipe table. Tables with more than one cell always render as data tables, and so does a table whose grid has two or more columns. DocSight cannot tell that a table is a layout container until the table has ended, so it keeps the first cell twice while the table is a candidate: as the text of a cell, and as normal blocks. A table that gets a second cell or a second row is a data table, and DocSight drops the normal blocks.

A nested table inside a layout container is written as paragraphs: one for each non-empty row, in the form of [MD-TBL-05](#md-tbl-05), because DocSight flattens the table before it knows that its container is a layout container. A nested table that DocSight reads after the container has overflowed is a normal table.

If the first cell overflows the table buffer ([MD-LIM-03](#md-lim-03)) and the table grid has one column, DocSight unwraps the table and writes the cell content as normal blocks as it reads them. DocSight then writes the content of every later cell of the table as normal blocks too. If the grid has more than one column, or no grid, DocSight renders a normal pipe table, and the cell content follows [MD-TBL-05](#md-tbl-05).

**Deviation from anydoc:** anydoc declares this behavior but never marks `.docx` tables as layout. A one-cell table stays a one-column table with an empty header. DocSight unwraps it so the content reads as normal blocks. The deviation sidecar reports one `structure` entry each for the loss of a table, of its header row and of its cells (a cell for the empty header and one for each row), and one for each block that DocSight writes ([MD-TBL-08](#md-tbl-08)).

<a id="md-tbl-09"></a>**MD-TBL-09 Blank lines around tables.** DocSight always separates a table from adjacent blocks with a blank line, because GFM ends a table at the first line without a pipe.

## 6. Special content

<a id="md-spc-01"></a>**MD-SPC-01 Text boxes.** The content of `w:txbxContent` (DrawingML and VML, also in a group shape) renders as blocks at the position of its drawing, in document order. DocSight reads a text box from `w:drawing`, `w:pict` and `w:object`. It does not adjust the spaces around the drawing, so a double space can remain where the box sat. These rules decide the output:

1. **A text box that writes no block changes nothing.** A box with no paragraphs, with only empty paragraphs, with only white space, or with only text that DocSight drops ([MD-DOC-05](#md-doc-05)) does not split the paragraph that holds it (the *anchor paragraph*). The anchor paragraph stays one paragraph, with the text on both sides of the box.
2. **A text box that writes a block splits the anchor paragraph.** The text of the anchor paragraph before the box is written first, as a block of its own. The blocks of the box follow. The text of the anchor paragraph after the box starts a new block. A box in a group shape, or several boxes in one paragraph, are written in document order, and the text between two boxes is a block of its own.
3. **The kind of the anchor paragraph goes to its first block.** If the anchor paragraph is a heading ([MD-BLK-03](#md-blk-03)) or a list item ([MD-LST-06](#md-lst-06)), its heading level or list marker goes to the first piece that writes a block. Every later piece is an ordinary paragraph. A numbered anchor paragraph that a text box splits and that has no text of its own writes no item, not even an empty one ([MD-LST-10](#md-lst-10)), but it steps its counter.
4. **A text box belongs to the container of its anchor paragraph.** The blocks go to the body, to a table cell, to an unwrapped layout table ([MD-TBL-08](#md-tbl-08)), or to the text box around it. In a table cell the blocks are further blocks of the cell ([MD-TBL-05](#md-tbl-05)), and a table inside the box is a nested table in the cell. A list in a box is a list of its own. It does not continue a list around the box, and a list after the box does not continue it ([MD-LST-08](#md-lst-08)). The list counters are shared ([MD-LST-02](#md-lst-02)). The list of the box and the list around it are adjacent lists with no block between them, so [MD-LST-09](#md-lst-09) gives them different markers on both sides of the box.
5. **A link ends where the paragraph is split.** The text after the box is plain text, not link text ([MD-LNK-03](#md-lnk-03)). A box that writes nothing leaves the link whole.
6. **A text box is dropped with its content when its anchor is not shown.** This is the case when the run that holds the drawing is hidden ([MD-DOC-05](#md-doc-05)), when it is in a deleted row ([MD-SPC-04](#md-spc-04)), and when it is in another box that is dropped. A drawing in deleted text ([MD-SPC-04](#md-spc-04)) is not read. A field instruction, a table of contents, a placeholder, and a check box control do not hide a box.
7. **A text box can nest in another one,** to a depth of eight. A ninth level is a limit error ([MD-LIM-05](#md-lim-05)).
8. **A frame is an ordinary paragraph.** A paragraph with `w:framePr` is written at its position in the source, like any other paragraph.

A drawing that contains a text box writes nothing else ([MD-SPC-11](#md-spc-11)). For `mc:AlternateContent`, [MD-SPC-12](#md-spc-12) selects one branch, so text does not appear twice. Text boxes in headers, footers and comments are not read ([MD-DOC-05](#md-doc-05)).

```markdown
Before the box

Text in the box

After the box
```

The anchor paragraph above holds "Before the box", a text box with one paragraph, and "After the box".

**Deviation from anydoc:** anydoc follows the same split, so an empty text box does not split a paragraph in either. These differences remain:
- A paragraph with more than 4096 bytes of text, 128 items or 8192 bytes of link destinations before the box is written before DocSight knows whether the box has content, so that DocSight holds no more than a fixed amount of anchor text. An empty box then splits such a paragraph in DocSight and not in anydoc. The limits count what the document holds and do not depend on buffer sizes ([MD-ORD-03](#md-ord-03)).
- anydoc puts the blocks of a text box in a list item inside that item. DocSight writes them as ordinary blocks after the item ([MD-LST-06](#md-lst-06)). The structure counts of such a document then differ: anydoc has a loose list around the item and a list of the box nested in it, so it counts more paragraphs and a deeper list. The sidecar does not report this difference.
- A text box with a table that has no visible content writes a table, so it splits its anchor paragraph. A box that is not shown (rule 6) writes no table and does not split it. DocSight starts a table when the table begins, before it knows whether a cell shows something.
- anydoc writes the blocks of a text box in a link or a field result after the whole link or result. DocSight ends the link at the box, so the words after the box are not link text.
- anydoc writes text in a hidden run and in a text box with a hidden anchor. DocSight drops both ([MD-DOC-05](#md-doc-05)).
- anydoc has no depth limit for nested text boxes. DocSight stops with a limit error at the ninth level.

<a id="md-spc-02"></a>**MD-SPC-02 Content controls.** `w:sdt` is transparent at block, inline, and cell level: DocSight renders `sdtContent` and ignores `sdtPr`, except for the check box state ([MD-SPC-03](#md-spc-03)). A control with `w:showingPlcHdr` shows only its prompt text, such as `Click here to enter text.`, and a reader sees that text, so DocSight writes it as content: text with its run formatting, and the text boxes, images and note references that it holds. A table-of-contents content control follows [MD-SPC-07](#md-spc-07).

DocSight marks the placeholder text, so that a reader can tell an unfilled field from content that a person wrote:

```markdown
Name: <!-- placeholder -->Click here to enter text.<!-- /placeholder -->
```

- The markers are HTML comments. A marker pair stays inside one paragraph and one table cell and never crosses a block boundary. A block-level control that holds several paragraphs gets a pair in each paragraph that has placeholder text. A text box starts a new block, so a pair also ends where a text box starts, and the text after the box opens a new pair ([MD-SPC-01](#md-spc-01)).
- The start marker goes before the first text that is not white space, and the end marker after the last text of the control in that paragraph. The run formatting of the text stays inside the pair: `<!-- placeholder -->**hint**<!-- /placeholder -->`. Like an anchor, a marker is not part of the text for the emphasis and escaping rules ([MD-LNK-04](#md-lnk-04)), and it does not change the white space around the words ([MD-LNK-05](#md-lnk-05)). A marker inside link text goes before the link.
- **A start marker at the start of a line.** In CommonMark a line whose content starts with `<!--` is an HTML block that ends on that line, so a renderer would show the rest of the line without reading Markdown in it: emphasis markers and backslash escapes would appear as written. When the start marker would begin an output line, DocSight writes it on a line of its own, directly before the line with the text, with no blank line between. The text line follows the HTML block, so it is a paragraph line of the same paragraph, list item or quote. The line starts with the continuation prefix of the paragraph: the spaces that hold it in its list item, and `> ` in a quote. The end marker stays inline. The escaping rules read the marker as absent, so the text line is escaped as the first line of a paragraph. A marker that is not at the start of a line stays inline. This applies to the first line of a paragraph, a list item and a quote:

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

  The line after a hard break cannot start with the comment: an HTML block interrupts the paragraph, and the backslash of the break would then be literal text. A start marker for text that follows a hard break goes before the break, at the end of the previous line, as the last example shows.

  In a table cell and in a heading the marker stays inline, because the `| ` or `# ` before it keeps the line from starting with the comment. A table with one cell is a paragraph and follows this rule.
- A control that has no `w:showingPlcHdr`, or has `w:showingPlcHdr w:val="0"`, is filled in and has no marker. A placeholder with no visible text, or with white space only, has no marker. A placeholder that holds only an image with no alt text, or only a check box, has none either.
- A paragraph holds at most 32 markers. Two places are kept for the pair of a placeholder, so a start marker always has its end marker. A code block writes no marker, because its text is literal.

A `w:sdt` that wraps `w:tr` elements is also transparent. DocSight renders the rows inside it.

**Deviation from anydoc:** anydoc reads only direct `w:tr` children of a table, so rows inside a row-level `w:sdt` are lost. DocSight renders them.

<a id="md-spc-03"></a>**MD-SPC-03 Checkboxes.** A `w14:checkbox` content control and a legacy form-field checkbox (`w:ffData/w:checkBox`) render `[x] ` when checked and `[ ] ` when not checked, followed by the content of the control. The state of a `w14:checkbox` comes from `w14:checked`, with one exception: when the visible content of the control is exactly one character, and that character equals the symbol of one state, the symbol decides the state. Word shows that symbol, and a `w14:checked` value that disagrees with it is stale, so DocSight must not write a selection that the reader does not see. The symbol of a state is the `w14:val` (a hexadecimal code point) of `w14:checkedState` or `w14:uncheckedState`. If an element or its `w14:val` is absent, the default of MS-DOCX applies: U+2612 for checked and U+2610 for unchecked. A `w:sym` character in the content is mapped to Unicode first, in the same way as in other text ([MD-INL-08](#md-inl-08)). If the content is empty, has more than one character, or matches neither symbol, `w14:checked` decides. The state of a legacy checkbox comes from `w:checked`, or from `w:default` if `w:checked` is absent. DocSight does not render the content of a `w14:checkbox` control, which is its glyph, so the state appears once.

```markdown
[x] Terms accepted
[ ] Send me updates
```

**Deviation from anydoc:** anydoc writes no checkbox state; it keeps only the glyph text of the control, and a legacy checkbox produces nothing. DocSight writes the state because form state is content that an AI agent needs.

<a id="md-spc-04"></a>**MD-SPC-04 Tracked changes.** DocSight renders the accepted view, which equals what Word shows after Accept All. `w:ins` and `w:moveTo` content is kept. `w:del`, `w:moveFrom`, `w:delText`, and all `*Change` property history elements are ignored. If a paragraph mark has a tracked deletion (`w:del` in `w:pPr/w:rPr`), DocSight merges the paragraph with the next one: the content of the paragraph with the deleted mark joins the following paragraph, and the merged paragraph takes the properties of the paragraph whose mark survives (the later one: style, heading level, numbering, and so on). A chain of such paragraphs merges into the last paragraph of the chain. A paragraph with a deleted mark that has no following paragraph in its container (last in a cell, text box, or note, or before a table) is an ordinary paragraph. DocSight holds the chain in the paragraph buffer. If the chain fills the buffer, DocSight writes the content so far as a paragraph with the properties of the latest paragraph it has read, and the chain continues in a new block ([MD-LIM-02](#md-lim-02)). If a table row has a tracked deletion (`w:del` in `w:trPr`), DocSight writes no row. The row does not count for the grid, for the header, or for vertical merges, and its text is dropped. The deviation sidecar reports the text of the row, and one `structure` entry for the cells that anydoc writes for the row.

**Deviation from anydoc:** anydoc does not read tracked deletions of paragraph marks and table rows, so deleted paragraphs stay separate and deleted rows stay in the table. DocSight applies them so that the output matches the accepted view in Word.

<a id="md-spc-05"></a>**MD-SPC-05 Fields.** DocSight renders the cached result (the runs between `separate` and `end`) and ignores the instruction, for complex fields and `w:fldSimple` alike. These rules apply:
- `HYPERLINK` produces a link ([MD-LNK-01](#md-lnk-01), [MD-LNK-04](#md-lnk-04), [MD-LNK-07](#md-lnk-07)).
- A `PAGEREF` result (a page number) stays as text, also inside a table of contents ([MD-SPC-07](#md-spc-07)).
- A field with no `separate` and no result produces nothing, and its instruction text never appears.
- Nested fields use a stack.
- A note reference in the instruction state of a field is dropped. The note it names stays, as a note that nothing refers to, and DocSight writes its definition ([MD-NOTE-01](#md-note-01), [MD-NOTE-02](#md-note-02)). A reference in the result is written.

Field state across paragraphs:
- The state *result* persists across paragraphs. The result of a `TOC` field covers many paragraphs ([MD-SPC-07](#md-spc-07)), and DocSight keeps applying the field to all of them until its `end`. A link cannot span blocks: DocSight closes a `HYPERLINK` link at the end of the paragraph where its `separate` occurs. Later paragraphs of the same result are plain text.
- The state *instruction* ends with its paragraph. DocSight drops the text of an instruction and of any field result nested in it.
- A field that is still in the instruction state at the end of its paragraph (it has a `begin` and no `separate` in that paragraph) is *abandoned*. DocSight drops it. It holds nothing: it neither hides the paragraphs after it nor counts against the field-stack cap ([MD-LIM-05](#md-lim-05)). A later `separate` or `end` that belongs to the abandoned field is ignored.

**Deviation from anydoc:** anydoc keeps field state per paragraph, so a field result ends at the end of its paragraph and a `TOC` result is split. DocSight lets a result continue across paragraphs, as Word does. It drops an abandoned field so that a missing `separate` cannot hide the rest of the document.

<a id="md-spc-06"></a>**MD-SPC-06 Transparent wrappers and ruby text.** `w:smartTag`, `w:customXml`, `w:bdo`, and `w:dir` are transparent. For `w:ruby`, DocSight renders only the base text (`rubyBase`) and drops the guide text.

**Deviation from anydoc:** anydoc drops the whole run that holds a `w:ruby` element, so the base text is lost. DocSight keeps the base text.

<a id="md-spc-07"></a>**MD-SPC-07 Table of contents.** The result of a `TOC` field, and the content of a `w:sdt` with `docPartGallery` = `Table of Contents`, renders as plain paragraphs, or as list items if the paragraph has list numbering. Each entry is one paragraph, and it is never a heading ([MD-BLK-01](#md-blk-01)). DocSight keeps the page number: the result of a `PAGEREF` field inside the table of contents stays as text, as it does outside it ([MD-SPC-05](#md-spc-05)). A link of an entry is an internal link like any other ([MD-LNK-04](#md-lnk-04)): the fragment is the bookmark name, and the link names its bookmark. A table of contents comes before its headings, so the bookmark of a heading that an entry points at gets its `<a id>` anchor in the same pass.

```markdown
[Privacy notice 4](#_Toc123)

# <a id="_Toc123"></a>Privacy notice
```

The state of a `TOC` field follows [MD-SPC-05](#md-spc-05): its result continues across the paragraphs of the entries, and a field that has no `separate` is abandoned at the end of its paragraph, so it cannot hide the rest of the document. A link closes at the end of its entry.

**Deviation from anydoc:** anydoc keeps field state per paragraph, so it splits the result of a `TOC` field ([MD-SPC-05](#md-spc-05)), and it writes the fragment of a link as the slug of the heading (`[Intro 1](#intro)`). DocSight writes the bookmark name ([MD-LNK-04](#md-lnk-04)).

<a id="md-spc-08"></a>**MD-SPC-08 Charts.** A chart (`c:chart`) renders as two blocks, from the cached values in the chart part:
1. A paragraph with the chart title in bold. The title is the text of the first `c:title` of the part, which is the title of an axis when the chart has no title of its own. It is the text of each `a:p` that has text, joined by one space, or all text of the element when no `a:p` has text. DocSight cleans it as in [MD-INL-06](#md-inl-06) and keeps at most 1 KiB, cut at a code point. DocSight omits the paragraph if the chart has no title.
2. A table with one header row. The first header cell holds the title of the first category axis (`c:catAx`), or stays empty. The other header cells hold the series names: the first `c:v` under the `c:tx` of each `c:ser`. Each following row holds one category and the value of each series for it. The header row is marked, so the header rules of [MD-TBL-02](#md-tbl-02) do not run.

A point is a `c:pt` with an index (`idx`) and a `c:v` text. A `c:v` outside a `c:pt` is not a point, and the first point of an index wins. The rows are the categories (`c:cat`) of the first series that has a point, in the order of their index, and the table has as many rows as the highest index plus one. A value sits in the row of its own index, and a series with fewer values leaves empty cells. A row in which every cell is empty is not written. If the chart has no series or no categories, DocSight omits the table. A scatter or bubble chart (`c:xVal`) has no categories, so it writes its title only. DocSight does not read `c:f` formula references, `cx:chart`, or the layout of the chart, and it writes a cached number as it is stored.

The table has at most 128 rows and 32 series, and a cell has at most 256 bytes, cut at a code point. The cells of one chart hold at most 64 KiB of text. DocSight drops what is beyond these caps and the sidecar reports it as dropped text. The caps keep a chart table inside the table buffer, so a chart never takes the overflow path of [MD-LIM-03](#md-lim-03) ([MD-LIM-01](#md-lim-01)).

DocSight reads the part when the drawing ends and writes nothing while it reads. A part that is damaged, or that the budget of [MD-LIM-08](#md-lim-08) ends, writes nothing, and the paragraph that holds the drawing stays whole. A chart that has neither title nor table writes nothing in the same way.

The chart is a drawing of [MD-SPC-11](#md-spc-11). It is shown by the rule for text boxes ([MD-SPC-01](#md-spc-01)): a hidden run or a deleted table row drops it, and DocSight does not open the part. The part is the target of the relationship that `c:chart@r:id` names, in the relationships of the part that holds the drawing (the main part or a notes part). The relationship must be internal and of the kind `chart`. Otherwise the drawing writes nothing. The blocks are written where a text box would be. They split the paragraph that holds the drawing, they are not nested in a list item ([MD-LST-06](#md-lst-06)), and in a table cell the chart table is flattened as a nested table ([MD-TBL-05](#md-tbl-05)). In a note definition the blocks are indented with the definition. A note whose only content is a chart counts as not blank when the relationship names a part of the package ([MD-NOTE-02](#md-note-02)).

```markdown
**Quarterly Widgets**

| Quarter | Widgets |
| --- | --- |
| Q1 | 10 |
| Q2 | 14 |
```

**Deviation from anydoc:** anydoc appends the values of a series in file order and ignores `idx`, so a series with a missing point shifts its values under the wrong categories. DocSight keeps each value under its own category. anydoc writes every row and series, and it has no caps.

<a id="md-spc-09"></a>**MD-SPC-09 SmartArt.** A SmartArt diagram renders as a bullet list. It has one item for each point (`dgm:pt`) of the diagram data part that has non-empty text (`dgm:t`), in data order. The list is flat. DocSight writes no list if no point has text. The text of a point is all text under its first `dgm:t`, with no separator between its paragraphs. DocSight cleans it as in [MD-INL-06](#md-inl-06), and a point whose text is blank has no item. The data part is the target of the relationship that `dgm:relIds@r:dm` names, in the relationships of the part that holds the drawing (the main part or a notes part). The relationship must be internal and of the kind `diagramData`. Otherwise the drawing writes nothing. The list holds at most 1,024 items, and an item at most 1 KiB, cut at a code point. DocSight does not write the alt text of the drawing.

The drawing is shown by the rule for text boxes ([MD-SPC-01](#md-spc-01)): a hidden run or a deleted table row drops it, and DocSight does not open the part. The list is written where a text box would be. It splits the paragraph that holds the drawing, it is not nested in a list item ([MD-LST-06](#md-lst-06)), and in a table cell each item is a line with `•` ([MD-TBL-05](#md-tbl-05)). In a note definition the list is indented with the definition. A note whose only content is a diagram counts as not blank when the relationship names a part of the package ([MD-NOTE-02](#md-note-02)).

A diagram part that is damaged after some points keeps the points before the damage. The deviation sidecar then reports the items that anydoc does not have. A part that passes the size limit or the inflate ratio of [MD-LIM-05](#md-lim-05) stops the conversion with a limit error. A part that the budget of [MD-LIM-08](#md-lim-08) ends keeps the points that DocSight has written.

```markdown
- Plan
- Build
- Ship
```

**Deviation from anydoc:** anydoc nests the list in the list item of its paragraph, and it writes nothing for a damaged part, because it parses the whole part first.

<a id="md-spc-10"></a>**MD-SPC-10 Embedded objects.** A drawing or `w:object` that contains `o:OLEObject` renders as one line of plain text, and not as its preview image. The text is `Embedded object: <ProgID>`, with the `ProgID` attribute of the object, cut at 64 bytes (`object` if the attribute is absent; an empty attribute gives `Embedded object:`, because the line is trimmed). If `wp:docPr@descr` is not empty, the alt text replaces this line. The line is plain text in the line of its paragraph, with the spacing of [MD-LNK-05](#md-lnk-05), and it is shown where text is shown.

```markdown
Embedded object: Excel.Sheet.12
```

<a id="md-spc-11"></a>**MD-SPC-11 Drawing order.** The checks for a drawing run in this order, and the first match decides the output: text boxes ([MD-SPC-01](#md-spc-01)), chart ([MD-SPC-08](#md-spc-08)), SmartArt ([MD-SPC-09](#md-spc-09)), embedded object ([MD-SPC-10](#md-spc-10)), image ([MD-LNK-05](#md-lnk-05)). Chart, SmartArt, and embedded-object output appear at the position of the drawing, like text boxes. A SmartArt drawing is shown by the rule for text boxes, and its alt text is not written ([MD-SPC-09](#md-spc-09)). DocSight decides when the drawing ends, because the chart, object and image elements come after the alt text and the text box in the stream. Only the outermost `w:drawing`, `w:pict` or `w:object` of a run is a drawing: one inside it is read as part of it. A drawing in a text box is a drawing of its own, in the story of the box. The first `wp:docPr` and the first `a:blip` of the drawing are the ones that count.

<a id="md-spc-12"></a>**MD-SPC-12 Alternate content.** For `mc:AlternateContent`, DocSight takes the first `mc:Choice` whose `Requires` prefixes all name understood namespaces. A `Choice` without `Requires` is understood. If no `Choice` qualifies, DocSight takes `mc:Fallback`. If there is no `Fallback`, DocSight renders nothing. The understood namespaces are WordprocessingML, DrawingML (main, picture, chart, diagram), WordprocessingDrawing, Markup Compatibility, VML, Office VML, WordprocessingShape (`wps`), and WordprocessingGroup (`wpg`). DocSight applies the rule at block, paragraph, and run level, and in a drawing too, so a text box is read once ([MD-SPC-01](#md-spc-01)).

**Deviation from anydoc:** inside a drawing anydoc reads every `mc:Choice` and never an `mc:Fallback`. DocSight reads a `Fallback` when no `Choice` qualifies, for example for a `wpc` canvas, whose `Choice` names a namespace that DocSight does not understand. The `Fallback` of such a drawing holds a VML copy of the text of the `Choice`, so both converters write the same words, and the order of several boxes can differ. The deviation sidecar reports nothing for this case.

## 7. Equations

<a id="md-mth-01"></a>**MD-MTH-01 Inline.** `m:oMath` inside a paragraph renders as `$latex$` at its position, also when the paragraph holds nothing else. It is read inside a link, an inserted run, a content control, a smart tag and a simple field result, and not inside `w:r`. DocSight trims the LaTeX, turns line ends into spaces, and writes a `$` of the LaTeX as `\$` unless a backslash already escapes it. If the LaTeX ends in a backslash that escapes nothing, DocSight removes that backslash, because it would escape the closing `$`. In a table cell, `|` is `\|`. A digit directly before the opening `$` or directly after the closing `$` keeps a renderer from reading the span, so DocSight writes one space between the digit and the span (`94 $\times$ U0`). An equation is shown where the text of its context is shown, as for a run with no properties: not in a text box that is not shown, a deleted row, a field instruction or the content of a check box control ([MD-DOC-05](#md-doc-05), [MD-SPC-04](#md-spc-04)). The run before the equation does not matter. In a code block it is its LaTeX as text. **Deviation from anydoc:** anydoc keeps the final backslash (`$a\$`), it shows an equation in a field instruction, and it writes no space next to a digit.

<a id="md-mth-02"></a>**MD-MTH-02 Display.** `m:oMathPara` renders as a block. An `m:oMath` that is a direct child of the body, a table cell, or a block-level content control (not inside a `w:p`) also renders as a block:

```markdown
$$
\sum_{i=1}^{n}{x_{i}}
$$
```

An `m:oMathPara` with several `m:oMath` children produces one `$$` block per equation. The runs between them (the `w:r` with `w:br` that Word writes) are not read, and an `m:oMathPara` with no `m:oMath` child writes nothing. The LaTeX line has no Markdown escaping: a `$` is `\$` as in [MD-MTH-01](#md-mth-01), and nothing else changes. An equation with empty LaTeX writes no block. A `$` is always escaped, so the LaTeX line never holds two adjacent `$` and a LaTeX that ends in `\$\$` cannot close the block early.

- **Between blocks.** A display equation outside a paragraph is written after the paragraph with a deleted mark that comes before it, as a paragraph of its own ([MD-SPC-04](#md-spc-04)). An anchor that waits for the next block ([MD-LNK-04](#md-lnk-04)) goes to the next paragraph, not to the math block.
- **In a paragraph.** The text before the equation is a block of its own, and the text after it starts a new block. A heading or list item keeps its kind for the first block only, and the list does not continue across the equation ([MD-SPC-01](#md-spc-01)). A paragraph that has only the equation writes no list item ([MD-LST-10](#md-lst-10)). An equation in a quote paragraph is a math block with no `>`, and it ends the quote. In a code paragraph it is its LaTeX as text. The equation is not nested in a list item ([MD-LST-06](#md-lst-06)).
- **In a table cell** it is a block of the cell, written as `$latex$` ([MD-TBL-05](#md-tbl-05)). In a note definition the lines of the block are indented with the definition ([MD-NOTE-03](#md-note-03)). In an unwrapped layout table it is a `$$` block ([MD-TBL-08](#md-tbl-08)).
- **Shown.** As for an inline equation ([MD-MTH-01](#md-mth-01)): the state of the context decides, and the run before the equation does not. An equation that is not shown writes nothing and does not split its paragraph. A hidden-run equation whose runs are all hidden writes nothing ([MD-MTH-03](#md-mth-03)).
- **Count.** A display block is one block ([MD-ORD-02](#md-ord-02)).

**Deviation from anydoc:** anydoc nests the block in a list item, and it shows an equation in a field instruction.

<a id="md-mth-03"></a>**MD-MTH-03 Conversion.** DocSight converts OMML to LaTeX with these mappings:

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

A structure takes the first child of each name (`m:num`, `m:e`, ...), in any order, and ignores its other children. `m:d` reads its property element before its children. For `m:nary`, `limLoc` `undOvr` on an integral adds `\limits`, and `subSup` on another operator adds `\nolimits`. A script base that is one character or one control word is written without braces.

<a id="md-mth-04"></a>**MD-MTH-04 Text conversion.** Greek letters, operators, and relations map to control words (`α` to `\alpha`). Math alphanumerics fold to their base letters inside `\mathbf`, `\mathcal`, `\mathbb`, `\mathfrak`, `\mathsf`, `\mathtt`, or `\boldsymbol`. A run with `m:nor` renders as `\text{...}`. `m:sty` p gives `\mathrm`, b gives `\mathbf`, and bi gives `\boldsymbol`. DocSight escapes TeX specials (`{ } $ % & # _`) and collapses runs of spaces. The text of an equation is not cleaned ([MD-INL-06](#md-inl-06) does not apply): a no-break space is `\ `, and a zero-width space, a function-application mark and a byte order mark are dropped. `\` is `\backslash`, `~` is `\sim`, and `^` is `\hat{}`. A run with `w:vanish` is dropped. **Deviation from anydoc:** anydoc writes `^` as ``\char`^``, whose backtick can pair with a backtick of the text, and it keeps hidden runs.

<a id="md-mth-05"></a>**MD-MTH-05 Unknown or invalid equation markup.** An unknown `m:` element, and an element of another namespace, renders the LaTeX of its children where it stands in an equation or in an argument. Property elements (`*Pr`), `w:rPr`, `w:pPr`, `w:del` and `m:moveFrom` render nothing. Inside `m:r` only `m:t` and the run properties are read. A bookmark inside an equation gets no anchor ([MD-LNK-04](#md-lnk-04)). An equation that converts to empty LaTeX produces no output. DocSight never throws on unknown OMML.

<a id="md-mth-06"></a>**MD-MTH-06 Equation limits.** DocSight converts one equation in a buffer of 16 KiB, with at most 64 open elements, and writes at most 8 KiB of LaTeX for it. An equation that passes a limit is written as plain text in its paragraph (inline or display), or as a paragraph of its own when a display equation stands outside a paragraph: the fragments converted so far, then the text of its remaining runs, in document order, escaped as text. It is not math. The largest equation of the test corpus has 3,667 bytes of LaTeX and 16 levels. **Deviation from anydoc:** anydoc has no limit for one equation.

## 8. Block ordinal

<a id="md-ord-01"></a>**MD-ORD-01 Definition.** The *block ordinal* of an output block is its 0-based position in the count of top-level output blocks, in document order. DocSight assigns ordinals as it writes, and the first block has ordinal 0. Callers use ordinals as stable addresses into one document.

<a id="md-ord-02"></a>**MD-ORD-02 What counts.** These count as one block each:
- a paragraph, a heading, a block quote, and a code block (after the merges in [MD-BLK-11](#md-blk-11) and [MD-BLK-12](#md-blk-12));
- a display math block ([MD-MTH-02](#md-mth-02));
- a list item at any depth, in document order. A list is not a block, and a nested item counts as an item of its own. The further blocks inside an item ([MD-LST-06](#md-lst-06)) belong to that item;
- a table, including a one-cell layout table ([MD-TBL-08](#md-tbl-08)). The blocks inside a table, and the blocks that DocSight writes for an unwrapped layout table, do not count;
- a block from a text box ([MD-SPC-01](#md-spc-01)), from a chart ([MD-SPC-08](#md-spc-08)) or from a SmartArt diagram ([MD-SPC-09](#md-spc-09)), when DocSight writes it at the top level. A text box is not a block itself. The pieces of an anchor paragraph that a text box splits count as blocks when they write one. The blocks in a cell, in an unwrapped layout table, and in a note definition do not count;
- a footnote definition ([MD-NOTE-03](#md-note-03)), in output order after all body blocks.

These do not count: blocks that produce no output ([MD-DOC-04](#md-doc-04)), content in headers, footers, and comments ([MD-DOC-05](#md-doc-05)), the truncation notice, and anchors ([MD-LNK-04](#md-lnk-04)).

<a id="md-ord-03"></a>**MD-ORD-03 Stability.** The ordinal of a block depends only on the document and the reader options that change content. It does not depend on the chunk size of the input stream, on the size of the output buffers, or on `MaxOutputBytes`. A block that DocSight writes before a truncation keeps its ordinal. The only exception is a chain of paragraphs with deleted marks that fills the paragraph buffer ([MD-SPC-04](#md-spc-04)). DocSight then splits the chain, and each part counts as a block. Overflowed tables, overflowed paragraphs, and streamed code blocks (also when a switch of the fence writes them in several parts) stay one block each, as do layout tables. Whether a text box splits its anchor paragraph depends on the document alone: on whether the box writes a block, and on the size of the text before it (the limits in [MD-SPC-01](#md-spc-01)). It does not depend on a buffer size, a read size, or `MaxOutputBytes`.

**Deviation from anydoc:** anydoc has no block addresses. This rule is a DocSight addition.

## 9. Overflow and limits

DocSight converts in one streaming pass. It holds one paragraph at a time and one table at a time, plus small tables read before the body: styles, numbering, relationships, and the notes parts. This section lists what each limit does to the output. A limit never changes the order of blocks, and changes ordinals only in the case named in [MD-ORD-03](#md-ord-03).

<a id="md-lim-01"></a>**MD-LIM-01 Summary.**

| Limit | What it bounds | Effect on output | Rules |
|---|---|---|---|
| Paragraph buffer | Bytes of one paragraph, code block, or paragraph-merge chain | Partner search of the last piece, conservative escaping in the other pieces, pieces, streamed code (the fence is chosen on the first held bytes), split merge chain | [MD-LIM-02](#md-lim-02), [MD-ESC-03](#md-esc-03), [MD-BLK-12](#md-blk-12), [MD-SPC-04](#md-spc-04) |
| Table buffer | 256 rows and 256 KiB of one table | Row streaming with fixed decisions, cell-by-cell streaming of a row that is too large | [MD-LIM-03](#md-lim-03), [MD-TBL-02](#md-tbl-02), [MD-TBL-04](#md-tbl-04), [MD-TBL-08](#md-tbl-08) |
| `MaxOutputBytes` | Total output bytes | Truncation at a flush unit, then a notice | [MD-DOC-06](#md-doc-06) |
| Equation | 16 KiB buffer, 64 open elements, 8 KiB of LaTeX for one equation | The equation is written as plain text | [MD-MTH-06](#md-mth-06) |
| Drawing parts | 64 MiB of inflated chart and diagram parts for one conversion, 4 KiB at least for each drawing | The part that is open ends there, and later drawings write nothing | [MD-LIM-08](#md-lim-08) |
| Chart table | 128 rows, 32 series, 256 bytes for a cell, 64 KiB of cell text, 1 KiB for a title | Later rows, series and text are dropped | [MD-SPC-08](#md-spc-08) |
| SmartArt list | 1,024 items of 1 KiB | Later points are dropped | [MD-SPC-09](#md-spc-09) |
| Notes table | Notes recorded by the notes pre-pass | A note beyond the limit is dropped with its references | [MD-LIM-04](#md-lim-04), [MD-NOTE-02](#md-note-02) |
| Relationship table | 4096 relationships, 256 KiB of ids and targets | Later relationships are dropped: a link through one is its text, and a dropped target is no usable destination | [MD-LIM-01](#md-lim-01) |
| Drawing text | 4096 bytes of alt text and 64 bytes of `ProgID` for the open drawing | Alt text is cut at a code point, and the `ProgID` too | [MD-LNK-05](#md-lnk-05), [MD-SPC-10](#md-spc-10) |
| Link target table | 8192 bookmark names in 16,384 slots (`MaxLinkTargets`) | A new name is not recorded: a link to it gets no anchor later, a bookmark with that name gets none, and later links to an unrecorded bookmark stay links | [MD-LNK-04](#md-lnk-04) |
| Anchors of a paragraph | 64 anchors, 1024 bytes for a name | An anchor beyond the limit, or with a longer name, is not written | [MD-LNK-04](#md-lnk-04) |
| Tab marks in code | 256 for a paragraph | A tab beyond the 256th stays a space in code | [MD-BLK-12](#md-blk-12) |
| Waiting white space in code | 4,096 bytes of white space that wait to show whether a code paragraph is blank | Blank paragraphs of more than 4 KiB in all, inside the block or at its end, are written as they are instead of dropped at the end | [MD-BLK-12](#md-blk-12) |
| Streamed fence | The fence is at most 64 characters, and the closing reserve of the output gate at most 96 bytes | A longer backtick run in the first held bytes does not lengthen the fence | [MD-BLK-12](#md-blk-12), [MD-DOC-06](#md-doc-06) |
| Style table | 4096 styles, 256 KiB of style ids | Later styles are dropped: a paragraph with a dropped style has no style, and a run with a dropped style has none | [MD-LIM-01](#md-lim-01) |
| Numbering table | 1024 abstract definitions, 4096 instances, 4096 level overrides, 256 KiB of level text and style ids | Reading stops with a limit error before any output | [MD-LIM-07](#md-lim-07) |
| Marker text | 96 bytes of `lvlText`, 64 bytes of marker | The text is cut at a character boundary, or the expansion of the marker stops | [MD-LST-04](#md-lst-04) |
| Nesting caps | Depth of the element context, frame, and field stacks | Reading stops with a limit error | [MD-LIM-05](#md-lim-05) |
| Part size and inflate ratio | Size of a part, and its size relative to its compressed size | Reading stops with a limit error | [MD-LIM-05](#md-lim-05) |
| Package shape | 4096 zip entries and 1 MiB of zip directory, and 64 MiB of a copied non-seekable input | The input is rejected with a limit error before any output | [MD-LIM-05](#md-lim-05) |

A table that reaches its cap keeps the entries before the cap and drops every entry after it, so the kept entries are a prefix of the part and do not depend on the size of the dropped ones. The relationship, style and link target caps do not stop the conversion and no public signal reports them. The conversion counts the dropped entries, the corpus tool prints the count, and the deviation sidecar gets one `structure` entry for each table that reached its cap (`relationships`, `styles` or `link_targets`, with the number of dropped entries). The real documents of the corpus stay below both caps (the largest style table holds 4,091 styles).

<a id="md-lim-02"></a>**MD-LIM-02 Paragraph buffer.** When one paragraph does not fit the paragraph buffer, DocSight does this:
- It writes the paragraph in pieces. A piece ends at a run boundary outside link text, with all emphasis markers closed. The pieces form one paragraph with no blank line between them. At a piece boundary, white space becomes one space, and emphasis does not merge across the cut, so the pieces never join two words and never share a marker. The text at the end of a piece cannot see the start of the next piece. DocSight therefore escapes a final `<` and a final `&`, and a name that reaches the end of the piece (as in `&amp`), so that two pieces never form a tag or a character reference together, and it treats a final delimiter as if a partner follows.
- If a single link is larger than the buffer, DocSight writes its link text in pieces. Each piece is a complete link, closed with `](destination)`. The next piece opens the same destination again, so one source link becomes several adjacent links.
- If a single run is larger than the buffer, DocSight ends a piece at the last whitespace in the run, or at a code point boundary if the run has none. DocSight closes the emphasis markers of the run at the end of each piece and opens them again in the next.
- A piece that is not the last cannot see the text after it. The partner search of [MD-ESC-03](#md-esc-03) therefore assumes every partner for every delimiter of that piece, and DocSight escapes each delimiter that could open. The last piece searches its own text. A `[` that ends a piece, and a `[` that starts a run in the middle of a line, are escaped, because the text before or after may supply a `^`. All other escaping rules are local and stay the same.
- A code block that overflows is streamed with a fence that no line can close, and may be written in parts ([MD-BLK-12](#md-blk-12)).
- A chain of paragraphs with deleted marks splits at a block boundary ([MD-SPC-04](#md-spc-04)).

**Deviation from anydoc:** anydoc holds the whole document, so its partner search always reaches the end of the line. DocSight may write a backslash that anydoc omits, in a line longer than the buffer.

<a id="md-lim-03"></a>**MD-LIM-03 Table buffer.** DocSight buffers a table until it ends or exceeds the table buffer. The buffer holds at most 256 rows and 256 KiB. The 256 KiB count the text of the cells, 32 bytes for each cell and 24 bytes for each row, so a table of many empty cells also reaches the limit. An overflowed table continues row by row. These rules change:
- The header is decided on the buffered rows ([MD-TBL-02](#md-tbl-02)). DocSight does not read the 50-row window past the buffer. If the first row is the one that overflows, the header is empty, also when Word marks the row as a header: a cut inside the row would otherwise leave a header row without its delimiter row.
- DocSight does not trim trailing blank rows or columns ([MD-TBL-04](#md-tbl-04)), and it writes the table even if it has no content so far.
- The column count is the width of the table grid, or the widest buffered row if the table has no grid. A later row with more cells folds the extra cells into the last column, separated by `<br>`. A row with fewer cells gets empty cells.
- A single row that is larger than the table buffer is written cell by cell. The cells that DocSight had buffered are one flush unit, and each later flattened block of a cell is a flush unit ([MD-DOC-06](#md-doc-06)). DocSight keeps the closing bytes of the cell and the row in reserve. This happens, for example, when a whole document sits in one layout cell.
- A text that is larger than the whole table buffer is not split, unless it is the line of a nested table. A line of a nested row that does not fit the buffer is written as several blocks of the cell, in parts that never end after a backslash or inside `<br>`.
- A one-column table whose first cell overflows is unwrapped to blocks ([MD-TBL-08](#md-tbl-08)). A table with more than one column that overflows is a normal pipe table.

**Sizing.** A table that fills the buffer makes one conversion rent about 2 MiB at most: the 256 KiB arena, 256 KiB for the cell records (8192 cells of 32 bytes), a unit buffer for the table (up to 512 KiB), the log of the first cell of a layout candidate (up to 256 KiB), and the output gate, which can hold one table unit (up to 512 KiB). The paragraph buffer needs about 0.3 MiB. A conversion with no table rents none of the table memory, and memory does not depend on the number of tables or on the size of one table. The target of 64 concurrent conversions in 256 MB leaves 4 MiB for each conversion, so these sizes keep a margin of 2 to 1.

**Deviation from anydoc:** anydoc sees the whole table before it decides the header and the columns. DocSight decides on the buffered prefix and keeps the decision. The deviation sidecar reports the cells of the trailing blank rows that anydoc trims and DocSight has already written.

<a id="md-lim-04"></a>**MD-LIM-04 Notes table.** The notes pre-pass records the id and the position of each note that is not blank (12 bytes each, at most 16,384 notes, 192 KiB). Blank notes take no record. The limit counts footnotes and endnotes together. If the notes parts hold more notes than the limit, DocSight keeps the first notes that are not blank (the footnotes before the endnotes, each part in file order) and drops the notes beyond the limit and their references, as for a blank note ([MD-NOTE-02](#md-note-02)).

<a id="md-lim-05"></a>**MD-LIM-05 Reading limits.** DocSight stops reading and reports a limit error (see [DocSight reading](docsight-reading.md)) when an element nests deeper than the context-stack cap, the frame-stack cap, or the field-stack cap, or when text boxes nest deeper than eight levels ([MD-SPC-01](#md-spc-01)), or when a part exceeds the part-size or inflate-ratio limit. DocSight checks the shape of the package first, before it reads any part: it rejects a zip archive with more than 4096 entries or a central directory larger than 1 MiB, and `ConvertAsync` rejects a stream that cannot seek and is larger than 64 MiB. A real Word document has fewer than 200 entries, so the limits do not touch a normal file. A limit error in a notes part (a size, a ratio or a nesting limit) does not reject the document when DocSight opens it: the body and the notes before the failing note are written first, and the error follows ([MD-NOTE-03](#md-note-03)). The check reads the end record of the archive and builds no entry, so the memory that a package costs does not depend on its entry count. A limit error inside a text box does not write the anchor text that waits for the box. That text belongs to a paragraph that is still open, and DocSight writes no open paragraph when it stops on an error. The output holds every block that was complete.

The field-stack cap counts the open fields of the body and of every open text box together, so a text box cannot add fields beyond the cap.

If the conversion fails because of a defect in DocSight and not because of the document, the caller gets a `DocSightException` of kind `InternalError`. The output before it is valid Markdown, as for a limit error.

Output that DocSight wrote before the limit error is valid Markdown that ends at a flush unit ([MD-DOC-06](#md-doc-06)). DocSight first writes the closing bytes of every open construct, as for a cut. It writes no truncation notice in this case. The caller decides from the limit error whether to keep that output or discard it.

<a id="md-lim-06"></a>**MD-LIM-06 Rejected input.** DocSight rejects a file before it writes output, with a typed error (see [DocSight reading](docsight-reading.md)), in these cases:
- The file is an encrypted Office file (a compound file that holds an encrypted package). DocSight detects this from the first bytes of the input. The error says that the file is encrypted. It is not a general malformed-file error.
- The main document part has an XML declaration whose `encoding` names anything other than UTF-8, or UTF-16 with a byte order mark. DocSight does not transcode. A part without a declaration is UTF-8.

An auxiliary part (styles or numbering) with such an encoding does not reject the file. DocSight treats that part as absent and converts the document without it. Heading styles, run toggles and list numbers that depend on the part are lost, and the text stays. The same holds for an auxiliary part that is damaged XML. A part that exceeds a reading limit still ends the conversion with a limit error ([MD-LIM-05](#md-lim-05)).

**Deviation from anydoc:** anydoc reports an untyped parse error for these inputs, or reads the bytes as UTF-8. DocSight reports a typed error so that a caller can tell the cause.

<a id="md-lim-07"></a>**MD-LIM-07 Numbering table.** DocSight reads the numbering part once, before the body, into flat tables ([MD-LST-14](#md-lst-14)). Four limits bound them:

| Limit | Value |
|---|---|
| Abstract definitions (`w:abstractNum`) | 1024 |
| Numbering instances (`w:num`) | 4096 |
| Level overrides, and replacement levels, each | 4096 |
| Level texts and style ids (arena) | 256 KiB |

A part that passes a limit stops the conversion with a limit error before DocSight writes any output, because a table with missing definitions would give wrong numbers to the items that remain. This differs from the style table, which drops later styles. A definition has nine levels, so a part with 100,000 definitions fails at the 1025th. A `w:num` keeps one override for each level: a second override of the same level adds to the first, so one instance never holds more than nine.

**Sizing.** The tables hold at most about 0.8 MiB when every limit is full: 221 KiB of levels, 98 KiB of replacement levels, 256 KiB of arena, and the rest for instances, overrides, indexes and counters. The counters take 5 bytes for each level of each definition, and nothing depends on the number of items. The reader needs about twice that while it reads the part, before the body pass rents its buffers. A real document uses a few kilobytes. The target of 64 concurrent conversions in 256 MB leaves 4 MiB for each conversion, and a full table buffer ([MD-LIM-03](#md-lim-03)), the paragraph buffer and the numbering tables together stay under 3.2 MiB. The limits are well above what the test corpus needs: of 2087 files with a numbering part, the largest has 595 definitions, 630 instances and 909 level overrides, and the level texts of any file fit in 14 KiB. If a file from a producer that writes one definition for each list goes past them, the limit error is the cue to raise them.

<a id="md-lim-08"></a>**MD-LIM-08 Drawing parts.** DocSight reads a chart or diagram part when its drawing ends, with the limits of an auxiliary part ([MD-LIM-05](#md-lim-05)). One conversion reads at most 64 MiB of such parts, counted by the bytes that DocSight inflates and not by the size that the zip directory declares, and at least 4 KiB for each drawing, also for a drawing whose part cannot be opened. A part that is referenced twice is read and counted twice. When the budget ends, the part that is open ends there: a chart writes nothing, a diagram keeps the points it has written, and every later chart or diagram drawing writes nothing. The conversion goes on. It counts those drawings, and the deviation sidecar gets one `structure` entry (`drawing_parts`, with the count). A diagram that stops at its limit of 1,024 items is counted too. A part that passes the size limit of an auxiliary part, or the inflate ratio, is a limit error and not a budget end. **Deviation from anydoc:** anydoc reads each part once and has one budget for the whole archive.

## 10. Tests

Each rule id appears in the name of the test that covers it, for example `MD_ESC_04_LineStartDigitDotIsEscaped`.

## See also

- [DocSight reading](docsight-reading.md) for the reading API and options such as `MaxOutputBytes`.

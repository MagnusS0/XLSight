# Golden tests

`GoldenTests` converts each fixture in `Fixtures/` and compares the output with the file of the same name in `Expected/`. A test
fails when the output changes. To accept a deliberate change, copy the new output over the expected file and read it against
`docs/pptsight-markdown.md` before you commit it.

The fixtures come from anydoc 0.2.5 (MIT, see `NOTICE`). `Expected/` holds the Markdown that PptSight writes for each of them.
Every fixture also has the properties of `DeckProperties`: a slide range of one slide is the slice of the full output
(PS-SLD-05), the read size of the lexer does not change the output, and parallel conversions of one handle agree.

Two outputs show content that PptSight does not write yet: the equation of `handmade-math` and the embedded object of
`handmade-order` (PS-OBJ-01). They change when math and objects are written.

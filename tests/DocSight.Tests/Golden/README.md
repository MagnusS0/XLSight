# Golden tests

`GoldenTests` converts each fixture in `Fixtures/` and compares the output with the file of the same
name in `Expected/`. A test fails when the output changes. To accept a deliberate change, copy the new
output over the expected file and review the diff.

The fixtures come from anydoc 0.2.5 (MIT, see `NOTICE`). `Expected/` holds the Markdown that DocSight
writes for each of them.

Every fixture also converts to the same output with lexer read sizes of 1, 16, 64 and 257 bytes
(MD-ORD-03).

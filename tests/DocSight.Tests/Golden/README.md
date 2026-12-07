# Golden tests

`GoldenTests` converts each fixture in `Fixtures/` and compares the output with the file of the same
name in `Expected/`. A test fails when the output changes. To accept a deliberate change, copy the new
output over the expected file and review the diff.

The fixtures come from anydoc 0.2.5 (MIT, see `NOTICE`). `Anydoc/` holds the Markdown that anydoc
writes for each fixture. `Expected/` holds the Markdown that DocSight writes. The tests also check the
table below: a fixture marked "equal" must match its `Anydoc/` file byte for byte, and a fixture that
deviates must differ from it.

Every fixture also converts to the same output with lexer read sizes of 1, 16, 64 and 257 bytes
(MD-ORD-03).

| Fixture | DocSight against anydoc | Rules |
|---|---|---|
| `handmade-manyrefs` | equal | |
| `handmade-outline` | equal | |
| `handmade-strict` | equal | |
| `handmade-tables` | equal | |
| `mismatched--recovers` | equal | |
| `unclosed--recovers` | equal | |
| `handmade-numbering` | deviates | MD-LST-02 (counters per definition: `5)` and `8.` where anydoc writes `1.` and `5.`), MD-LST-05 (nested bullet indent by marker width), MD-LST-07 (tight lists where anydoc writes blank lines), MD-LST-09 (alternating `)` and `*` markers) |

## Not included

These anydoc fixtures need features that DocSight has not yet implemented, so the output differs for
a reason that no rule of the contract describes. They join the set when the feature lands.

| Fixture | Missing feature |
|---|---|
| `handmade-altpath`, `text`, `corrupt-styles--skips`, `missing-styles--skips` | footnotes and endnotes (`text` also: images, code blocks, text boxes) |
| `handmade-blockstyle` | code blocks, block quotes |
| `handmade-math` | math |
| `handmade-ole`, `handmade-rich` | embedded objects, images, charts |

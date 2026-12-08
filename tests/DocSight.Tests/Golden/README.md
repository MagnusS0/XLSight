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
| `handmade-altpath` | equal | |
| `handmade-blockstyle` | equal | |
| `handmade-manyrefs` | equal | |
| `handmade-math` | equal | |
| `handmade-ole` | equal | |
| `handmade-outline` | equal | |
| `handmade-strict` | equal | |
| `handmade-tables` | equal | |
| `mismatched--recovers` | equal | |
| `unclosed--recovers` | equal | |
| `handmade-numbering` | deviates | MD-LST-02 (counters per definition: `5)` and `8.` where anydoc writes `1.` and `5.`), MD-LST-05 (nested bullet indent by marker width), MD-LST-07 (tight lists where anydoc writes blank lines), MD-LST-09 (alternating `)` and `*` markers) |
| `text`, `corrupt-styles--skips`, `missing-styles--skips` | deviates | MD-LST-02 (`V.` where anydoc restarts at `I.`), MD-LST-05 (nested list indent by marker width), MD-LST-07 (tight lists), MD-LST-09 (the adjacent bullet list starts with `*`), MD-ESC-03 (`[bracket]` has no `]` partner and stays unescaped), MD-LNK-04 (a link to a bookmark that comes earlier is plain text, and the bookmark writes no anchor). The two malformed packages are `text` with a damaged or missing styles part, so no heading, bold or italic style applies; DocSight and anydoc agree on that part |

## Not included

These anydoc fixtures need features that DocSight has not yet implemented, so the output differs for
a reason that no rule of the contract describes. They join the set when the feature lands.

| Fixture | Missing feature |
|---|---|
| `handmade-rich` | images, charts |

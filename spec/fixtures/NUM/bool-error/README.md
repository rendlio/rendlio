# NUM/bool-error

**Exercises:** FS-02 §13 — booleans, the error literals and the blank cell.

**Registered under:** `F-NUM-bool-error` (FS-02).

## Cells

The error kinds are FS-01 §4.3's fifteen, in that table's order.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `TRUE` | `0.00` | `TRUE` | — | §18 row 45 — no text section: the word |
| `A2` | `#DIV/0!` | `0.00` | `#DIV/0!` | — | §18 row 46 — an error ignores the format |
| `A3` | `FALSE` | `0.00` | `FALSE` | — | the other boolean |
| `A4` | `TRUE` | `[Red]"x"@` | `xTRUE` in red | — | the text section takes the word, with its literal and its colour |
| `A5` | `FALSE` | `General` | `FALSE` | — | `General` changes nothing |
| `A6` | `#NULL!` | `0.00` | `#NULL!` | — | §4.3's list |
| `A7` | `#VALUE!` | `0.00` | `#VALUE!` | — | §4.3's list |
| `A8` | `#REF!` | `0.00` | `#REF!` | — | §4.3's list |
| `A9` | `#NAME?` | `0.00` | `#NAME?` | — | §4.3's list |
| `A10` | `#NUM!` | `0.00` | `#NUM!` | — | §4.3's list |
| `A11` | `#N/A` | `0.00` | `#N/A` | — | §4.3's list |
| `A12` | `#GETTING_DATA` | `0.00` | `#GETTING_DATA` | — | §4.3's list |
| `A13` | `#SPILL!` | `0.00` | `#SPILL!` | — | §4.3's list; Excel does not load it from a file |
| `A14` | `#CALC!` | `0.00` | `#CALC!` | — | the same |
| `A15` | `#FIELD!` | `0.00` | `#FIELD!` | — | the same |
| `A16` | `#CONNECT!` | `0.00` | `#CONNECT!` | — | the same |
| `A17` | `#BLOCKED!` | `0.00` | `#BLOCKED!` | — | the same |
| `A18` | `#PYTHON!` | `0.00` | `#PYTHON!` | — | the same |
| `A19` | `#WHAT!` | `0.00` | `#WHAT!` | — | the kind `Unknown` prints the text the file holds |
| `A20` | `#WHAT!` | `[Blue]@` | `#WHAT!` | — | an error ignores a text section and its colour |
| `A21` | `(blank)` | `0.00` | *(nothing)* | — | a blank prints nothing |
| `A22` | `(blank)` | `[Red]"n/a"` | *(nothing)* | — | not even a literal |

In a column too narrow for it a boolean or an error is a cell full of `#`, like a number (§17 rule 1).

`Fs01Fs02ErrorLiteralCompositionTests` parses this workbook and formats `A19` and `A20` with nothing but
what the reader gives, so the text of an unknown error is tied to a file and not only to this table.

## Ground truth

FS-01 §4.3's table for the error literals. The booleans were read in Excel 16.0.20625 on 2026-12-29:
`TRUE` under `0.00` and `xTRUE`, red, under `[Red]"x"@`.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: refuses-by-design

Excel refuses seven literals in a `t="e"` cell: `#SPILL!`, `#CALC!`, `#FIELD!`, `#CONNECT!`, `#BLOCKED!`,
`#PYTHON!` and `#WHAT!`, eight cells in all (`A13` to `A20`). Each was tried alone. Everything else in the
file opens. The fixture keeps them, because §13 names them and because `Unknown` cannot be reached
without a literal nobody knows.

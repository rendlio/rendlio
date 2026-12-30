# REC/format-eval-rules

**Exercises:** FS-11 §2.7 (b), how a conditional-formatting rule's formula is read, and FS-04 §5.11,
what a rule makes of its answer. 701 formula rules on twenty-one sheets, each with the cells desktop Excel
paints for it.

**Registered under:** `F-REC-format-eval`.

## The files

- `input.xlsx`: the workbook. Every rule has its cells to itself and one red fill, so a coloured cell is
  that rule's.
- `rules.tsv`: one line per rule, tab-separated: the sheet, the cells it covers, the formula, and the
  cells **Excel paints**, `-` for none. The last column is read, never written by hand.

## The sheets

| sheet | rules |
|---|---|
| `Rules` | one rule per column from `T` on, over rows 1 to 20. An operator over several cells (`SUM($A$1:$A$3*$B$1:$B$3)`); a function of one value over several cells, inside `SUM`, inside `SUMPRODUCT` and on its own; six comparison operators over every pair of a number, a text, a boolean, an empty cell and an error; `&`; every kind of answer a rule can come to; `TEXT` format by format; and names |
| `Other` | the same names read from a second sheet: one spelling declared by the workbook and by a sheet, directly and through another name |
| `Areas` | seven rules over several areas, most of them stated out of order: which cell their references are written for |
| `Numbers` | what is left when numbers cancel: a zero with a minus, the last digits of a sum, `RANK`, `LARGE` and powers |
| `Cells` | a cell that `INDEX`, `IF`, `CHOOSE` or a lookup hands back, with a text, a boolean, an error or nothing in it |
| `Lists` | what `COUNTIF`, `COUNTIFS`, `SUMIF` and `SUMIFS` count: a space at the end, a number and a text that shows it, `<>`, patterns, errors |
| `Texts` | texts where a number is wanted, read the same everywhere (column A) or by the settings of the computer (column B); `SEARCH` for nothing, blanks that are no spaces, an emoji |
| `Days` | an empty cell, the first and the last day, a boolean and a text for `EDATE`, `EOMONTH`, `WORKDAY`, `NETWORKDAYS`, `WEEKDAY` and `TEXT` |
| `Signs` | texts with `%`, `_`, `~`, `?`, `*`, `-` and accents, and one of 256 characters: as a criterion, in a lookup, in `SEARCH` and in order |
| `Ledger` | a column of amounts that balances, by accounts, errors among amounts, `RANK`, and `SUMPRODUCT` over numbers kept as texts |
| `Places` | `MATCH`, `VLOOKUP` and `HLOOKUP` in order over cells that are in none, that fall, or that are of several kinds |
| `Edges` | numbers just below a whole one, half a second before midnight, 29 February 1900, places of `ROUND` in a cell |
| `Columns` | a column looked at whole for every cell (`MAX(IF(…))`, `SUMPRODUCT(--(MONTH(…)=…))`), ranges of different sizes, `MATCH` in a block, `ROW(5:5)`, and the largest number there is as a criterion |
| `Plan 1` to `Plan 8` | seventeen tasks over thirty periods, drawn with cells. The bars are names that read names, with relative rows and columns; the eight rules cover the same cells, so each has a sheet of its own |

`Rules` reads its answers off the row: under `SUM(LEN($D$1:$D$3))=ROW()-1` the painted row is the sum
plus one. So a rule that is evaluated otherwise paints another row, not merely none.

## Expected

Every rule paints exactly the cells of `rules.tsv`, or it is refused and W2502 names the cause. No rule
paints anything else. Today 669 agree and 32 are refused; the test below holds the list.

`native/tests/Rendlio.Recalc.Native.Tests/FormatEvalRulesTests.cs`, in the native lane, because it needs
the formula library:

```bash
pwsh -File tools/recalc-shim/build.ps1
dotnet test native/native.sln
```

## Excel verdict: opens

Read in Excel 16.0.20625 on 2026-12-30. Two shapes are not in the workbook because Excel does not open a
file that holds one: a name with a reference that names no sheet (`$A$1`; `!$A$1` is allowed and is
here), and an array constant in a rule.

## Provenance

```bash
python tools/oracle-probe/fs11-format-eval-rules.py            # writes both files; the last column is `?`
pwsh -File tools/oracle-probe/fs11-format-eval-rules.ps1       # needs desktop Excel: fills it in
dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/REC/format-eval-rules/input.xlsx
```

The package is written part by part and stored rather than deflated, so the same script writes the same
bytes. The formulas are this fixture's own; no part of any other workbook is in it.

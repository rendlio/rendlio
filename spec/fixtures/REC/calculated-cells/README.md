# REC/calculated-cells

**Exercises:** FS-11 §3, the formulas of a workbook calculated as Excel calculates them, and §6 rule 1: every
function of `scopes.strict-v1` in `spec/recalc-profile-v1.yaml` has its row here, but for `NOW` and `TODAY`: theirs
are in `REC/format-eval-certify-date`.

**Registered under:** `F-REC-strict-v1`, `F-REC-closure`, `F-REC-profile-preflight`.

## Contents

`input.xlsx` is a workbook as a program writes it: 3,735 formulas and not one result. `results.tsv` has a line for
each: the sheet, the cell or the cells of an array formula, the formula (`^` is the one above, shared with it), and
what Excel comes to in each cell: `n:` a number with all its digits, `s:` a text, `b:` a truth value, `e:` an error.

| Sheet | What it holds |
|---|---|
| `Functions` | One row for each of 190 functions, one to twelve calls of it over the arguments in the columns A to R: numbers, texts that look like numbers, dates, errors, empty cells. `certifiedBy: REC/calculated-cells#row182` is row 182 |
| `Nested` | Formulas nested at random, loans, powers and angles, and `TEXT` in 44 formats over eleven values |
| `Arrays` | Array formulas over one and several cells |
| `Orders`, `Report` | A table with calculated columns and a total, sums over it by condition, names (a constant, a list, a formula, one relative to its cell, one for each of two sheets), shared formulas, sums over three sheets, and a table that picks out of itself, with references to the total row that it does not have |
| `Filtered` | `SUBTOTAL` and `AGGREGATE` over rows that a filter hides, and over each other |
| `More` | What `IFS`, `SWITCH`, `IFERROR` and `IFNA` hand on when they pick a range, each formula beside the range, below it and as an array formula; `MROUND` at the half; `DATEDIF` with `yd` over the end of February; sums over sheets whose names stand in quotation marks |
| `Jan`, `Feb`, `Mar`, `Jan 2026`, `Feb 2026`, `Mar 2026` | Numbers for the sums over several sheets |
| `Stock` | A table as ClosedXML writes one, whose formulas leave out its name, `SUBTOTAL(109,[Quantity])` in the total row among them, and one as XlsxWriter writes it, `[[#This Row],Quantity]`; the same references beside the table, where Excel has `#REF!`, in the functions that read cells and in a defined name; running totals from a cell to the table, `SUM(B$2:Stock[[#This Row],[Quantity]])`, and from its header; and a table and a column that are not there |

## Expected

Every cell holds Excel's result, by the rule of FS-11 §7: the same fifteen digits, a relative 1e-12 for the functions
that go by powers, logarithms, squares and angles, and 1e-9 for `IRR` and `RATE`. Nothing is refused.
`native/tests/Rendlio.Recalc.Native.Tests/CalculatedCellsTests.cs`, in the native lane, because it needs the formula
library:

```bash
pwsh -File tools/recalc-shim/build.ps1
dotnet test native/native.sln
```

## Excel verdict: opens

Read in Excel 16.0.20625 on 2026-12-30, `More` with it on 2026-12-31 and `Stock` on 2027-01-02.

## Provenance

The formulas were chosen from some 85,000 that were compared with Excel for this module, so that every kind of answer
of every function is there. To add one, add a line with `?` for its result:

```bash
python tools/oracle-probe/fs11-calculated-cells.py             # writes input.xlsx from results.tsv
pwsh -File tools/oracle-probe/fs11-calculated-cells.ps1        # needs desktop Excel: fills the results in
dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/REC/calculated-cells/input.xlsx
```

The package is written part by part, so the same script writes the same bytes. No part of any other workbook is in it.

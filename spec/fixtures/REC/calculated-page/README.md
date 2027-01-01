# REC/calculated-page

**Exercises:** FS-11 §3.1 and §3.6, FS-03 §3.2 and FS-19 §7.3: what a page looks like once its formulas are
calculated. Which workbook is calculated without being asked, how high its rows are, and what the shapes show that are
linked to a cell.

**Registered under:** `F-REC-strict-v1`.

## Contents

`input.xlsx` is a report as a program writes it that calculates nothing. It has no `fileVersion` and no `calcPr`, as
the streaming writers of Apache POI and NPOI leave them out, and its formulas hold nothing, 0, or the text of last year.
`expected.tsv` is what Excel makes of it: `row`, its number on `Rows` and its height in points; `shape`, its number on
`Board` and the text it shows (`\n` ends a line).

| Sheet | What it holds |
|---|---|
| `Rows` | Nineteen rows that state no height. Column A says what each is for: a long wrapped text that is typed, calculated, saved as 0, saved long and saved short; line feeds, large letters and turned text from a formula and typed |
| `Board` | Nineteen cells that a report shows, all saved as 0, and 56 shapes beside them, each linked to one of them in another way: by its place, with and without a sheet, by a name, a range or a whole column, by something that is no place, and with other text before and after the field. The first shape is alone in a group |
| `My data` | A cell that takes its number from `Board`, for a link to a sheet in quotation marks |

## Expected

`auto` calculates it. Every row is as high as in Excel, to a point, and every shape shows what it shows there: the cell
in its number format, or the old text where the link leads to no cell or the text does not begin with its field.
`native/tests/Rendlio.Recalc.Native.Tests/CalculatedPageTests.cs`, in the native lane, because it needs the formula
library:

```bash
pwsh -File tools/recalc-shim/build.ps1
dotnet test native/native.sln
```

## Excel verdict: opens

Read in Excel 16.0.20625 on 2026-12-31.

## Provenance

```bash
python tools/oracle-probe/fs11-calculated-page.py             # writes input.xlsx
pwsh -File tools/oracle-probe/fs11-calculated-page.ps1        # needs desktop Excel: writes expected.tsv
dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/REC/calculated-page/input.xlsx
```

The package is written part by part, so the same script writes the same bytes. No part of any other workbook is in it.

# REC/calculated-page

**Exercises:** FS-11 §3.1 and §3.6, FS-01 §4.6, FS-03 §3.2, FS-05 §4.8 and FS-19 §7.3: what a page looks like once its
formulas are calculated. Which workbook is calculated without being asked, how high its rows are, what the charts show,
their labels and the shapes that are linked to a cell, and how far a print area goes that is a formula.

**Registered under:** `F-REC-strict-v1`.

## Contents

`input.xlsx` is a report as a program writes it that calculates nothing. It has no `fileVersion` and no `calcPr`, as
the streaming writers of Apache POI and NPOI leave them out, and its formulas hold nothing, 0, or the text of last year.
`expected.tsv` is what Excel makes of it: `row`, its number on `Rows` and its height in points; `shape`, its number on
`Board` and the text it shows (`\n` ends a line); `chart`, its number on `Sales`, its values, its categories, the name of
its series and its title; `label`, the number of a chart and the texts of its data labels; `area`, a sheet and what of
it is printed; `list`, a row of `List` and its height in points.

| Sheet | What it holds |
|---|---|
| `Rows` | Nineteen rows that state no height. Column A says what each is for: a long wrapped text that is typed, calculated, saved as 0, saved long and saved short; line feeds, large letters and turned text from a formula and typed |
| `Board` | Nineteen cells that a report shows, all saved as 0, and 65 shapes beside them, each linked to one of them in another way: by its place, with and without a sheet, by a name, also one that is a formula, by a range or a whole column, by something that is no place, and with other text before and after the field. The first shape is alone in a group |
| `My data` | A cell that takes its number from `Board`, for a link to a sheet in quotation marks |
| `Sales` | Six months and their amounts, saved as 0, and the cell that counts them; a table; and fifteen charts, of which the first twelve name the cells in another way each: by their places, by a name of the workbook, of a sheet or of another one, by a name that is an `OFFSET` over the count, by a column of the table, and by names that are not there, have no sheet, lead nowhere or give an error. The labels of the last three take their text from cells: from a column, from a name, and each from a cell of its own. All hold another old copy |
| `Plan`, `Lines` | Lists whose print area is a formula. How long it is says a cell that is saved as 0, and the last number of a column that is saved as nothing but 0 |
| `List` | Sixty rows, more than Excel's window shows, every other one with a long wrapped text from a formula. Its print area ends at `MAX(ROW(…))` |

**Not in the file: `NobodyKnows`.** The eighth chart asks for a name that the workbook does not have, and so does the twelfth for its values. Excel keeps the old copy there.

**Not in the file: `#REF`.** The cells behind the name of the ninth chart are gone. Excel keeps the old copy there too.

## Expected

`auto` calculates it. Every row is as high as in Excel, to a point, and every shape shows what it shows there: the cell
in its number format, or the old text where the link leads to no cell or the text does not begin with its field. Every
chart has the points, the names, the title and the labels it has there, and all lists end in the same row.
`native/tests/Rendlio.Recalc.Native.Tests/CalculatedPageTests.cs`, in the native lane, because it needs the formula
library:

```bash
pwsh -File tools/recalc-shim/build.ps1
dotnet test native/native.sln
```

## Excel verdict: opens

Read in Excel 16.0.20625 on 2026-12-31, and again on 2027-01-01 with the labels and the long list.

## Provenance

```bash
python tools/oracle-probe/fs11-calculated-page.py             # writes input.xlsx
pwsh -File tools/oracle-probe/fs11-calculated-page.ps1        # needs desktop Excel: writes expected.tsv
dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/REC/calculated-page/input.xlsx
```

The package is written part by part, so the same script writes the same bytes. No part of any other workbook is in it.

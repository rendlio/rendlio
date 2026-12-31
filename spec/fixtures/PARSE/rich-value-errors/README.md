# PARSE/rich-value-errors

**Exercises:** FS-01 §4.3: the errors a workbook saves as `#VALUE!` for older programs, with the true kind in
`xl/richData`: `#SPILL!`, `#CALC!`, `#FIELD!` and their like.

**Registered under:** `F-PARSE-rich-values` (FS-01).

## Workbooks

| file | what it holds |
|---|---|
| `input.xlsx` | made by Excel out of formulas: a list with something in its way, a list without a row, a field of something that has none, a function without its values; beside them `#N/A`, `#DIV/0!` and a number, which need no rich value |
| `kinds.xlsx` | a cell for each error number from 0 to 40 but 7, 17 and 21; five more that are saved as another error, a number, a text, `TRUE` and nothing; a `#VALUE!` without a rich value; number 18 with a sub type, which makes it `#PYTHON!` from 1 to 5; number 17, whose cell waits for the linked record; and that record |

With 7 or 21 Excel opens no workbook, nor with a 17 that names no value in front of its own.

`kinds.xlsx` lists its values, its metadata and its cells in different orders, and one of its structures has the
number in second place, so that a reader that skips a step reads another cell's error.

The linked record is no error: Excel shows `A name`, the page shows the saved `#VALUE!`, and the report says so
(`F-PARSE-rich-values`, `unsupported`).

## Ground truth

`excel.json` is what Excel 16.0.20625 with `en-US` settings shows in column B of each, read as `Range.Text` on
2026-12-31. Both were printed too, and the pages say the same.

## Provenance

`tools/oracle-probe/fs01-rich-values.ps1` makes `input.xlsx` and reads both; `fs01_rich_values.py` writes
`kinds.xlsx`, takes the name and the folder of whoever ran Excel out of the first one, and stores them. How to run
them stands at the top of each.

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

# PARSE/tables

**Exercises:** FS-01 §4.11: where the tables and pivot tables of a sheet stand, their header and total rows, and the
style each asks for.

**Registered under:** `F-PARSE-tables` (FS-01). The five tables print with their styles (§6.9) and are one occurrence
`rendered` with five places. The look of the pivot tables is read and not painted yet: the one that names a style is **W1026**
and `unsupported`, so the run ends with exit code 2.

## Sheets

| sheet | table | what it is there for |
|---|---|---|
| `Tables` | `Plain` | what Excel makes of a range by itself: `TableStyleMedium2`, a header row, striped rows |
| | `Totals` | a total row, and every flag the other way round |
| | `NoHeader` | no header row; the range begins one row lower than it did with one |
| | `NoStyle` | no style: `tableStyleInfo` without a name |
| `Own style` | `Own` | a style of the workbook's own, `Ours & theirs` |
| `Pivots` | `Paged` | a pivot table with a page field above it, which its range leaves out |
| | `Unstyled` | a pivot table without a style |

## Ground truth

`expected-tables.json` is Excel's own reading of the workbook, through its object model.
`TableReaderTests.The_fixture_reads_as_Excel_reads_it` compares the model with it.

## Excel verdict: opens

Made and read by desktop Excel 16.0.20625 with `tools/oracle-probe/fs01-table-styles.ps1 -Verb fixture`; probed with
`tools/fixture-verdicts`. `fs01_table_styles.py fixture` then takes out who made it and where, and stores the parts
uncompressed.

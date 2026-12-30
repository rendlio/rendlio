# What Excel prints

Read out of desktop Excel 16.0.20625 with `en-US` regional settings on 2026-12-29, as `Range.Text`. Written
by `tools/oracle-probe/fs02_number_formats.py store`, never edited by hand.

| File | What it holds |
|---|---|
| `number-formats.tsv` | 2,659 format codes, 80 of them in both date systems, and what each prints for a handful of values: 2,739 lines, 16,240 cells. A code with a `*` fill is left out: its length is the column's. 300 more codes were tried and Excel refuses to load them |
| `narrow-columns.tsv` | 52 values in Calibri 11 at 24 column widths: where Excel shortens a number, and where it prints `#` |

`ExcelStringsTests` asks the engine for every cell of the first file. 551 read differently: 520 say so in the
report, and the 31 that do not are listed in the test, code and value, 26 of them times on exactly half of
the last unit shown.

The numbers under `General` in the second file are drawn in columns of those widths by `CellContentLayoutTests`, and
each reads as it does in Excel.

The month, day and AM/PM names of the same sitting stand in
`src/Rendlio.NumberFormats/excel-locale-names.tsv`, because the engine ships them. How to run it again is in
`tools/oracle-probe/fs02-number-formats.ps1`.

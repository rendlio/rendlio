# What Excel prints

Read out of desktop Excel 16.0.20625 with `en-US` regional settings on 2026-12-29, and the eras, calendars and
numerals of other languages on 2026-12-30 and 31, as `Range.Text`. Written
by `tools/oracle-probe/fs02_number_formats.py store`, never edited by hand.

| File | What it holds |
|---|---|
| `number-formats.tsv` | 3,415 format codes, 91 of them in both date systems, and what each prints for a handful of values: 3,506 lines, 24,859 cells. A code with a `*` fill is left out: its length is the column's. 305 more codes were tried and Excel refuses to load them |
| `narrow-columns.tsv` | 52 values in Calibri 11 at 24 column widths: where Excel shortens a number, and where it prints `#` |

`ExcelStringsTests` asks the engine for every cell of the first file. 473 read differently: 443 say so in the
report, and the 30 that do not are listed in the test, code and value, 26 of them times on exactly half of
the last unit shown.

The numbers under `General` in the second file are drawn in columns of those widths by `CellContentLayoutTests`, and
each reads as it does in Excel.

The month, day and AM/PM names of the same sittings stand in `excel-locale-names.tsv` and, for the calendars that
have their own, `excel-calendar-names.tsv` in `src/Rendlio.NumberFormats`, because the engine ships them. How to run it again is in
`tools/oracle-probe/fs02-number-formats.ps1`.

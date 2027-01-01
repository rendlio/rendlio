# STY/pivot-style-breaks

**Exercises:** FS-01 §6.12 and FS-03 §9.3: which of the lines between two rows or two columns of a pivot table stand on
both pages where a page ends between them.

**Registered under:** `F-PARSE-tables` (FS-01).

A page for every row (`Rows…`) and for every column (`Columns…`) of a pivot table, each with the four styles of
`STY/pivot-style-parts`, in which every line has a colour of its own: `Under`, `Between`, `Over` and `All`.

## Ground truth

`excel.json` is Excel's answer: for each of its 96 pages the name of the sheet, every rectangle and line Excel paints on
it, in the order of painting, as x, y, width and height in printer pixels of 0.12 pt from the paper's corner with the
colour, and every text with its place, size, colour, bold and italic. It was read off the PDF that Excel 16.0.20625
exported from this very file on 2026-12-31, through "Microsoft Print to PDF".

`tools/oracle-probe/fs01-pivot-paint.py` lets Excel make the workbook, writes the styles into it, takes out who made it and with which printer and writes the answers.

## Excel verdict

**Desktop Excel opens it**: it made the workbook, opened it again and exported the answers from it.

## Assertions

`tests/Rendlio.Layout.Tests/PivotStyleFixtureTests.cs`: along every rectangle of either page the colour on top of it is
on the other page too, at most six printer pixels away, and so is every text, at most 2 pt away. A colour may differ by
3 of 255 in a channel (FS-01 OPEN-48), and the places where two lines meet are not asked (FS-03 §9.3).

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

# STY/pivot-style-built-in

**Exercises:** FS-01 §6.12: Excel's own pivot table styles, and what a cell and a rule say over them; FS-03 §8.12: the
room before a label that can be folded; FS-04 §5.5 and §5.6: a rule that is worked out for each group of a pivot table.

**Registered under:** `F-PARSE-tables` (FS-01), `F-CF-pivot` (FS-04), `F-LAY-indent` (FS-03).

| sheet | what it holds |
|---|---|
| `Styles1` to `Styles3` | fourteen of the 84 styles, five light, five medium, four dark, with three sets of flags |
| `Buttons` | three fields in the rows and two in the columns, in the compact and in the tabular form |
| `Steps` | the compact form with steps of none, one and three, without buttons, in letters of 18 pt, and with values below |
| `Over` | cells with a fill, a colour, bold and an alignment of their own; a colour scale bound to a pivot table; a number format with a colour in it |
| `Groups` | the top, the bottom and the average of each group of rows and of columns, with two values beside each other and under each other |
| `GroupsEmpty` | the average and the top of groups that have an empty cell, and of some that have none |

## Ground truth

`excel.json` is Excel's answer: for each of its 8 pages the name of the sheet, every rectangle and line Excel paints on
it, in the order of painting, as x, y, width and height in printer pixels of 0.12 pt from the paper's corner with the
colour, and every text with its place, size, colour, bold and italic. It was read off the PDF that Excel 16.0.20625
exported from this very file on 2027-01-01, through "Microsoft Print to PDF".

`tools/oracle-probe/fs01-pivot-paint.py` lets Excel make the workbook, takes out who made it and with which printer and writes the answers.

## Excel verdict

**Desktop Excel opens it**: it made the workbook, opened it again and exported the answers from it.

## Assertions

`tests/Rendlio.Layout.Tests/PivotStyleFixtureTests.cs`: along every rectangle of either page the colour on top of it is
on the other page too, at most six printer pixels away, and so is every text, at most 2 pt away. A colour may differ by
3 of 255 in a channel (FS-01 OPEN-48), and the places where two lines meet are not asked (FS-03 §9.3).

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

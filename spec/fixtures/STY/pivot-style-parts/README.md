# STY/pivot-style-parts

**Exercises:** FS-01 §6.12: which part of a pivot table's style covers which cell, and which of them is on top.

**Registered under:** `F-PARSE-tables` (FS-01).

Every fill, text colour and line of the styles has a colour nobody else has, so a colour on the page names the part and
the property that gave it. Most sheets hold one pivot table three times: with the parts that lie under the others
(`Under`), those between (`Between`) and those over them (`Over`). `All` is all of them together.

| sheet | what it holds |
|---|---|
| `Compact`, `Outline`, `Tabular`, `Merged` | the three forms, and the tabular one with merged labels; `Outline` with subtotals below and empty rows |
| `FourDeep`, `FourWide` | four fields one inside the other, in the rows and in the columns |
| `ValuesBeside`, `ValuesBefore` | two value fields beside each other, innermost and outermost in the columns |
| `ValuesBelow`, `ValuesFirst` | two value fields under each other, innermost and outermost in the rows |
| `Filters`, `FiltersOver` | three filters above the pivot table, under each other; four, three of them side by side and the last in a second row |
| `Hidden`, `HiddenLabels` | hidden rows and columns inside the parts; a hidden column of labels with a part that begins in it |
| `HiddenEnds` | a hidden column where the labels end and one where the grand totals begin |
| `MergedLow` | a merged label in rows too low for the button that folds its item |
| `Switches` | the five flags of `pivotTableStyleInfo`: none, one by one and in twos |
| `Few` | without row fields, column fields or values, without grand totals, without the names of the fields, without values and the headers of the rows |
| `OneRow` | one row of values without a field on the rows: under columns, and with a label beside it in the classic form |
| `Lists` | fields without a value: two and three of them, and two in the classic form |
| `Functions` | two functions that an innermost field was asked for, in the rows and in the columns |
| `ValuesWide` | three fields and two values in the columns |
| `Touching` | two styles whose rectangles of one part touch: in the one the line at the end of the first is the heavier, in the other each one further is lighter |
| `Names` | which style a name stands for: in capitals, one of Excel's in small letters, one of the workbook under a name of Excel's, one of Excel's for tables, one that the workbook keeps for tables, and none |
| `Bands` | stripes of two rows and columns, one and two, three and two |

## Ground truth

`excel.json` is Excel's answer: for each of its 25 pages the name of the sheet, every rectangle and line Excel paints on
it, in the order of painting, as x, y, width and height in printer pixels of 0.12 pt from the paper's corner with the
colour, and every text with its place, size, colour, bold and italic. It was read off the PDF that Excel 16.0.20625
exported from this very file on 2027-01-01, through "Microsoft Print to PDF".

`tools/oracle-probe/fs01-pivot-paint.py` lets Excel make the workbook, writes the styles into it, takes out who made it and with which printer and writes the answers.

## Excel verdict

**Desktop Excel opens it**: it made the workbook, opened it again and exported the answers from it.

The right line of `blankRow`, and every line of it where the values are outermost, are left out of the styles: Excel
draws them otherwise in the first cell, and this engine does not (FS-01 §6.12).

## Assertions

`tests/Rendlio.Layout.Tests/PivotStyleFixtureTests.cs`: along every rectangle of either page the colour on top of it is
on the other page too, at most six printer pixels away, and so is every text, at most 2 pt away. A colour may differ by
3 of 255 in a channel (FS-01 OPEN-48), and the places where two lines meet are not asked (FS-03 §9.3). In `HiddenEnds`
one line of one row is otherwise, and the test says so.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

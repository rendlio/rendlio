# LAY/pivot-pages

**Exercises:** FS-03 §6.7: where the fields of a pivot table end a page, and which of its labels stand once more at the
head of the next one.

**Registered under:** `F-LAY-breaks`, `F-LAY-titles` (FS-03).

One pivot table to a sheet, 63 sheets, 335 pages.

| sheets | what they hold |
|---|---|
| `Tabular`, `Outline`, `Compact`, `Mixed`, `Blank`, `ValuesLast`, `ValuesFirst` | labels of rows after a stated break, in every form, with empty rows, with values in the rows |
| `Repeated`, `Off`, `Buttonless`, `Titles`, `Area`, `Hidden`, `Formats` | the same with labels that stand in every row, switched off, without buttons, under repeated rows, in a print area, below hidden rows, in cells with formats of their own |
| `Columns…` | labels of columns after a break between two columns, alike; those of `ColumnsInner…` and `ColumnsOnRows` of an inner field |
| `Ends…` | a page that ends behind each item: of the outer field, an inner one, both, the innermost one, one of the columns; with a folded item first, and with the values innermost |
| `Left…` | what becomes of such an end where a page was full before it: one row left, two, a subtotal, an empty row |
| `Singles…` | items of one row |
| `Fitted`, `FittedWide` | a sheet that is fitted to pages |

## Ground truth

`excel.json` is Excel's answer: for each of its 335 pages the name of the sheet, every rectangle and line Excel paints on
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

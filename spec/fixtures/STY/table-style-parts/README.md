# STY/table-style-parts

**Exercises:** FS-01 §6.9: which cells each part of a table style covers, and which part wins where several do.

**Registered under:** `F-PARSE-tables` (FS-01).

| sheet | what it holds |
|---|---|
| `All`, `Body` | a style that says something of all thirteen parts, each with a text colour, a fill and lines of its own: with every flag, and without a header row, a total row or one of the flags |
| `Small` | tables of one and two rows and columns |
| `Sizes` | bands of two and three rows and columns |
| `HiddenRows`, `HiddenColumns`, `HiddenHead`, `Filtered` | the bands beside hidden rows and columns, and under a filter |
| `Pages` | a table over four pages, its header row repeated as a print title |
| `Names` | how a table finds its style: capitals, a style of the workbook under the name of one of Excel's, two styles of one name, a style kept for pivot tables |

## Ground truth

`excel.json` is Excel's answer: for each of its 13 pages the name of the sheet, every rectangle and line Excel paints on it, in the
order of painting, as x, y, width and height in printer pixels of 0.12 pt from the paper's corner with the colour, and
every text with its place, size, colour, bold and italic. It was read off the PDF that Excel 16.0.20625 exported from
this very file on 2026-12-31, through "Microsoft Print to PDF". `tools/oracle-probe/fs01-table-paint.py` writes the
workbook, drives Excel and writes the answers.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/TableStyleFixtureTests.cs`: along every rectangle of either page the colour on top of it is
on the other page too, at most six printer pixels away, and so is every text, at most 2 pt away. A colour may differ by
3 of 255 in a channel (FS-01 OPEN-48), and the places where two lines meet are not asked (FS-03 §9.3).

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

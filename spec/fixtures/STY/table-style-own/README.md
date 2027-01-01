# STY/table-style-own

**Exercises:** FS-01 §6.9: what a cell's own format, a conditional-formatting rule and a number format leave of a table style.

**Registered under:** `F-PARSE-tables` (FS-01).

| sheet | what it holds |
|---|---|
| `Loud`, `Quiet` | one cell for each way to state a font or a fill, with and without `apply…`, based on Normal and on other named styles, under a style that switches everything on and under one that switches everything off |
| `Runs` | texts of several runs |
| `Over` | a number format with a colour, a rule, a row's format |
| `Coloured` | number formats that state a colour, over the first font of the file, over the same font in a record of its own, over others |
| `Looks` | the table's own format, `table/@tableBorderDxfId`, with a style and without |
| `Places` | the five other formats a table can name, which paint nothing; a table without a style, with an unknown one, without `tableStyleInfo` |
| `Fills` | the two colours of a pattern stated and left out, `none`, and what a later part makes of them |
| `Face`, `Own` | a style with a typeface, a size and superscript, and cells with their own |
| `Empty`, `EmptyFill`, `EmptyLines`, `EmptyNoStyle`, `EmptyBold`, `OpenArea` | how far a sheet is printed whose last cells are a table's empty ones |
| `Heights` | a bold heading of the style that takes a second line |

## Ground truth

`excel.json` is Excel's answer: for each of its 27 pages the name of the sheet, every rectangle and line Excel paints on it, in the
order of painting, as x, y, width and height in printer pixels of 0.12 pt from the paper's corner with the colour, and
every text with its place, size, colour, bold and italic. It was read off the PDF that Excel 16.0.20625 exported from
this very file on 2027-01-01, through "Microsoft Print to PDF". `tools/oracle-probe/fs01-table-paint.py` writes the
workbook, drives Excel and writes the answers.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/TableStyleFixtureTests.cs`: along every rectangle of either page the colour on top of it is
on the other page too, at most six printer pixels away, and so is every text, at most 2 pt away. A colour may differ by
3 of 255 in a channel (FS-01 OPEN-48), and the places where two lines meet are not asked (FS-03 §9.3).

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

# STY/table-style-normal

**Exercises:** FS-01 §6.9: which font counts as none of a cell's own, where the first font of the file, the font of the Normal style and that of the cell's named style are three.

**Registered under:** `F-PARSE-tables` (FS-01).

| sheet | what it holds |
|---|---|
| `Normal` | a cell in each of the three fonts, based on Normal and on the other named style |
| `Again` | the font, the fill and the border of Normal written a second time, each under a number of its own |
| `Coloured` | the first font and Normal's under number formats that state a colour |

## Ground truth

`excel.json` is Excel's answer: for each of its 3 pages the name of the sheet, every rectangle and line Excel paints on it, in the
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

# STY/table-style-lines

**Exercises:** FS-01 §6.9: the lines of a table style, and what becomes of them beside hidden rows and columns.

**Registered under:** `F-PARSE-tables` (FS-01).

| sheet | what it holds |
|---|---|
| `Lines`, `Meet` | the six lines of every part alone, and two parts that both speak of one edge |
| `Strong`, `Weak` | the lines of a style beside those of cells and of rules, stronger and weaker ones |
| `Touch`, `Touching` | a table beside cells with lines, and two tables side by side |
| `Breaks`, `Beside…` | a table over a page break; tables that end or begin where the page does, beside a break, a hidden row or column, a print area, a repeated title |
| `Every…`, `Edges…` | the first, the last or the middle rows and columns hidden |
| `RimRow`, `RimColumn`, `Row…`, `Column…` | bands of one, two and three with some of their rows or columns hidden |
| `BorderLines` | the table's own format over the lines of the style |
| `Frames`, `FramesTouch` | the lines of the table's own format beside those of its cells, of their neighbours, of rules and of other tables on the same edge |
| `FramesFirst`, `FramesLast`, `FramesCorner` | the same with the first or the last row and column hidden, or the last row and the first column |
| `FramesBreak`, `FramesArea`, `FramesBehind`, `FramesTitles` | the same where a page, the print area or a repeated title ends |

## Ground truth

`excel.json` is Excel's answer: for each of its 65 pages the name of the sheet, every rectangle and line Excel paints on it, in the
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

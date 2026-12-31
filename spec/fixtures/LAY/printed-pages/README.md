# LAY/printed-pages

**Exercises:** FS-03 §3.2, §4.1, §4.2, §5.3, §6.3, §6.4, §6.6 and §8.3: that a sheet has as many pages as Excel prints
of it, and that every page ends at the same cell and on the same printer pixel.

**Registered under:** `F-LAY-fit`, `F-LAY-pagination`, `F-LAY-print-area`, `F-LAY-used-range` and
`F-LAY-row-auto` (FS-03).

## Intent

Seven workbooks, each about one question. A sheet is one case, and its name says which.

| file | what its sheets ask |
|---|---|
| `input.xlsx` | which pages at the end of a sheet are left out: behind a value, a fill, a border, a merged range, a table, a sparkline or a drawing, with a print area, with repeated rows, when the sheet is fitted |
| `input-wide.xlsx` | a column wider than the page and a row higher than it, at several scales, fitted and not, behind repeated columns, with a print area and wide margins |
| `input-fitted.xlsx` | the scale of a sheet that is fitted to three pages and more, both ways, with repeated rows and columns, several print areas, hidden columns and columns of many widths |
| `input-titles.xlsx` | the scale of a fitted sheet whose repeated rows or columns are larger than the page, reach the end of the print area, or lie outside it |
| `input-edge.xlsx` | drawings that end on the edge of a column or row, one unit before it and one behind it, lines without height, hidden columns |
| `input-low.xlsx` | rows lower than their text, and the height an empty, a turned and a merged cell asks for |
| `input-formula.xlsx` | print areas that are formulas |

Every sheet prints its gridlines, on Letter.

## Ground truth

`excel.json` is Excel's answer: per workbook and sheet one entry for each page, the x of its last vertical and the y of
its last horizontal gridline, in printer pixels of 0.12 pt from the paper's corner. It was read off the PDFs that Excel
16.0.20625 exported from these very files through "Microsoft Print to PDF". `tools/oracle-probe/fs03-pages.py` writes the
workbooks (`author <dir> input input-wide ...`) and the answers (`answers <dir>`), `fs03-printed-grid.ps1` drives Excel
between the two.

## Excel verdict

**Desktop Excel opens all seven**: it exported the answers from them. They are written by the script part by part and
hold no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/PrintedPagesFixtureTests.cs`: for each sheet the same number of pages, each with the same
last column and the same last row, to the pixel.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

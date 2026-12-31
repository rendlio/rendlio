# LAY/page-windows

**Exercises:** FS-03 §7, §9.3 and §12 layers 2, 3 and 5: what a page shows of the fills, the borders and the
gridlines at its ends and in the titles it repeats, and which lines a text takes away.

**Registered under:** `F-LAY-titles`, `F-LAY-borders` and `F-LAY-gridlines` (FS-03).

## Intent

One workbook, `input.xlsx`, with a sheet for each rule. Every line and every border has a colour of its own, so a line
on a page says which cell stated it.

| sheet | what it holds |
|---|---|
| `EndRow`, `EndColumn` | a page break between two cells that state a border on their common edge: one of them, the other, both, none |
| `EndArea`, `StartArea` | the same at the end and at the beginning of a print area |
| `EndTitleRow`, `EndTitleColumn` | the same between the repeated titles and the first row or column after them |
| `GridColumn`, `GridRow` | printed gridlines round the repeated titles, with the cells on both sides filled or not in every combination; in `GridColumn` also texts that run on, from the titles into the page and over a page break, and one that is centred across nine cells |
| `Areas` | cells of one colour side by side, with a step, with a hole, and round a merged range |
| `Band` | filled and bordered titles on both axes, with merged ranges that reach out of them |
| `TextOver` | borders that a text runs over, to the right, to the left, to both sides, centred across cells, and stopped by a value |
| `TurnedNoBorder`, `TurnedTitleBare`, `TurnedTitles`, `TurnedArea`, `TurnedSeam` | a text at 45 degrees on a page whose neighbours state borders: at a page break, in a repeated row, in a repeated column, at the end of a print area, before a hidden row and column |
| `TurnedHiddenColumn`, `TurnedHiddenRow` | the same with the text itself in a hidden column or row |
| `SlantBefore`, `SlantAfter`, `SlantAfterTall` | nine pages round such a text, with borders stated before every break, after it, and the text in a merged range |

The turned cells themselves have no left or right border. Excel leans those with the text and this engine draws them
upright (FS-03 §9.3); a test of the border layer holds that the report says so.

## Ground truth

`excel.json` is Excel's answer: for each of the 75 pages the name of its sheet and every rectangle Excel paints on it,
in the order of painting, as x, y, width and height in printer pixels of 0.12 pt from the paper's corner, and the
colour. It was read off the PDF that Excel 16.0.20625 exported from this very file on 2026-12-30, through "Microsoft
Print to PDF". `tools/oracle-probe/fs03-borders.py` writes the workbook (`fixture <dir>`), drives Excel (`export
<dir>`) and writes the answers (`answers <dir>`).

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/PageWindowsFixtureTests.cs`: for each sheet as many pages as in Excel, and along every
rectangle of either page the colour that is on top of it is on the other page too, at most six printer pixels away.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

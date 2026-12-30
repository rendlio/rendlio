# LAY/printed-grid

**Exercises:** FS-03 §2, §3, §6.3, §6.5 and §7: that every column edge and every row edge of a printed page
stands on the same printer pixel as in Excel's own PDF export, on every page.

**Registered under:** `F-LAY-mdw`, `F-LAY-col-width`, `F-LAY-col-default`, `F-LAY-row-height` and
`F-LAY-row-auto` (FS-03).

## Intent

Five workbooks with the same eight sheets. They differ in the grid font, the first font of `styles.xml`:

| file | grid font |
|---|---|
| `input.xlsx` | Calibri 11 |
| `input-arial-10.xlsx` | Arial 10 |
| `input-arial-11.xlsx` | Arial 11 |
| `input-aptos-11.xlsx` | Aptos 11 |
| `input-times-new-roman-12.xlsx` | Times New Roman 12 |

| sheet | what it holds |
|---|---|
| `Columns` | twelve stated widths, from 0.5 to 33.33 characters |
| `Default` | no `cols`, `defaultRowHeight="20"` without `customHeight`: Excel reads no default height |
| `DefaultStated` | the same with `customHeight="1"` and `defaultColWidth="12.5"`: now it does |
| `Base` | `baseColWidth="12"` |
| `Rows` | thirteen stated heights with `customHeight="1"`, from 1 to 100 pt |
| `Viewless` | the same heights, every third row without one, `defaultRowHeight="18" customHeight="1"`, and no `sheetViews`: Excel counts these heights in larger pixels |
| `Fitted` | rows Excel fits: stored heights that are not kept, line feeds with and without wrap, fonts larger and smaller than the grid font, a formatted empty cell, a row format, an over-long word, thick edges, a hidden column |
| `Wrapped` | forty sentences of 3 to 61 words in three column widths, one to a row |

Every sheet prints its gridlines, on Letter.

## Ground truth

`excel.json` is Excel's answer: per workbook the pages of each sheet, and per page the x of every vertical and
the y of every horizontal gridline and the corner of the heavier outline, in printer pixels of 0.12 pt from the
paper's corner. It was read off the PDFs that Excel 16.0.20625 exported from these very files, on a display of
168 dpi, through "Microsoft Print to PDF". `tools/oracle-probe/fs03-printed-grid.py` writes the workbooks
(`author <dir> fixture`) and the answers (`fixture <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

A vertical gridline is missing from `excel.json` where text runs over it. This engine draws it (FS-03 §7), so the
test asks for Excel's lines among ours and for the same first and last one.

## Excel verdict

**Desktop Excel opens all five**: it exported the answers from them. They are written by the script part by part
and hold no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/PrintedGridFixtureTests.cs`: for each workbook the same pages, each with the same
edges, to the pixel.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

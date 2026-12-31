# LAY/stray-cell

**Exercises:** FS-03 §4.1 and §4.2: how many pages Excel prints of a sheet with one stray cell in its last row or
column — with a print area, without one, and with an area that is all rows, all columns or the whole sheet.

**Registered under:** `F-LAY-print-area` and `F-LAY-used-range` (FS-03).

## Intent

Every sheet has the same short texts in `A1:E32`, which fit one A4 page. They differ in what else is there:

| workbook, sheet | stray cell | print area | pages in Excel |
|---|---|---|---|
| `input.xlsx`, `Area` | a text in `XFD1048576` | `$A$1:$E$32` | 1 |
| `TwoAreas` | the same | `$A$1:$E$10,$A$12:$E$32` | 2 |
| `LastColumn` | a text in `XFD5` | `$A$1:$E$32` | 1 |
| `AllRows` | a text in `XFD1048576` | `$A$1:$E$1048576` | 1 |
| `AllColumns` | the same | `$A$1:$XFD$20` | 1 |
| `AllCells` | none | `$A$1:$XFD$1048576` | 1 |
| `Bold` | an empty cell in bold, in `A1048576` | none | 1 |
| `Column` | none, and column `C` filled as a whole | none | 1 |
| `input-last-row.xlsx`, `LastRow` | a text in `A1048576` | none | 20,972 |
| `input-one-row-short.xlsx`, `OneRowShort` | none | `$A$1:$E$1048575` | 20,972 |

The last two are workbooks of their own because this engine refuses them: 20,972 pages are more than
`RENDLIO_MAX_PAGES` allows (FS-12 §5).

## Ground truth

`excel.json` is Excel's answer, read off the PDFs that Excel 16.0.20625 exported from these very files: the footer
of every page names the sheet, the page and the number of pages. Of the two large ones the first twenty pages were
exported. `PageSetup.Pages.Count` is not asked, because it says 1 for `OneRowShort`.
`tools/oracle-probe/fs03-stray-cell.py` writes the workbooks (`author <dir>`) and the answers (`read <dir>`),
`fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens all three**: it exported the answers from them. They are written by the script part by part
and hold no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/StrayCellFixtureTests.cs`: `Every_sheet_has_the_pages_that_Excel_prints_of_it`, and
`Twenty_thousand_pages_are_refused_with_Excels_own_count_and_the_range_that_asks_for_them`: W8113 with the same
20,972 and the range as its place. `tests/Rendlio.Cli.Tests/StrayCellCliTests.cs` holds the same from the command
line: the exit codes, the line that names the range, and that the smaller range it advises prints the page.

**No golden `expected.ir.json`:** what is held is the number of pages, which is Excel's.

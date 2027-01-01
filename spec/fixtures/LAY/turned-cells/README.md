# LAY/turned-cells

**Exercises:** FS-03 §8.2 and §8.6: at which side of its cell turned and stacked content stands, §8.1's hashes of
a turned number, and how the lines of a turned block stand against each other.

**Registered under:** `F-LAY-halign`, `F-LAY-rotation`, `F-LAY-stacked`, `F-LAY-indent`, `F-NUM-hash-fill` and
`F-NUM-fill-skip`.

## Intent

A heading that states no alignment stands at the left. Turned upwards by exactly 90 degrees Excel prints it at the
right, by 75 at the left again, and downwards the other way round. So each row of this workbook holds one value at
several angles side by side, and nothing else differs. Every sheet prints its gridlines on one page of A4, and the
columns are 11 characters wide, some five times the height of a line.

| sheet | what it holds |
|---|---|
| `Kinds` | a text, a number, a date, `TRUE` and `#N/A` that state no alignment, a text and a number with an indent, and a text under `fill`: upright, at 90, 75, 45, -45, -75 and -90 degrees, and stacked |
| `Hashes` | a number that its row is too low for, stated nothing, `left`, and `right` with an indent |
| `Filled` | a number under an accounting format, whose `*` fills the cell, at 90 and -90 degrees |
| `Lines` | a long and a short line under eight alignments, at 90, 75, -75 and -90 degrees |

## Ground truth

`excel.json` holds, for each cell, how far its ink keeps from the left, the right, the upper and the lower side of
the cell, in points; for `Lines` whether the short line stands at the head, in the middle or at the foot of the
long one. It was read off the PDF that Excel 16.0.20625 exported from this very file through "Microsoft Print to
PDF" on 31 December 2026. `tools/oracle-probe/fs03-turned-cells.py` writes the workbook (`author <dir>`) and the
answers (`answers <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds
no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/TurnedCellsTests.cs`: every cell of the first three sheets keeps the same distances to
within 3.25 points (6 for stacked letters, which Excel keeps further from an edge), every short line stands where
Excel sets it, and the report calls nothing approximated but the slanted lines (`F-LAY-wrap`): Excel sets them side by
side along the row, some 3 points from ours at 75 degrees.

**No golden `expected.ir.json`:** the answers are Excel's.

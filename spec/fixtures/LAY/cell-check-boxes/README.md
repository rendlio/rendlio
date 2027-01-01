# LAY/cell-check-boxes

**Exercises:** FS-03 §8.11, which draws the check box of a cell, and FS-01 §6.11, which reads that a cell has one.

**Registered under:** `F-LAY-cell-checkbox` (FS-03).

## Intent

A workbook that Excel made, with 364 check boxes in cells and what changes them.

| sheet | what it holds |
|---|---|
| `Places` | at 100 %: Calibri, Arial, Segoe UI and Times New Roman in 8, 11 and 18 pt, each in eleven alignments, ticked and empty by turns |
| `Values` | a ticked and an empty box for each of: a red bold font, top and middle, a fill, the alignments fill, centre across the columns, justify and distributed, an indent, two turns, wrapping, shrinking, the formats `;;;` and `@`, an underlined and crossed out font, a row that is too low, and a rule that colours the font, with three plain empty boxes beside them; then FALSE, which Excel writes into an empty cell that gets a check box, numbers, a text and `#N/A`, two formulas, a merged cell, and TRUE and FALSE without a check box |
| `Half` | Calibri and Segoe UI as on `Places`, at 50 % |
| `Large` | the same at 120 % |

## Ground truth

`excel.json` is what Excel 16.0.20625 printed of this very file on 31 December 2026, in points from the paper's
corner: per page the left side, the foot and the size of every box and whether it is ticked, and every other text.
Excel prints a box as a letter, so all four are read from the document and none by eye.

`tools/oracle-probe/fs03-form-controls.ps1` makes the workbook and has Excel print it, `fs03-form-controls.py`
reads the answers.

## Excel verdict

**Desktop Excel opens it**: it wrote the workbook and exported the answers from it. The names that Excel puts into a
workbook are taken out.

## Assertions

- `tests/Rendlio.Layout.Tests/CellCheckBoxFixtureTests.cs`: every box within three dots of Excel's printer (0.36 pt),
  as large and in the same state, the colours, every other value printed as ever, and one entry in the report,
  `rendered`, with all 364.
- `tests/Rendlio.Engine.Tests/FormControlConversionTests.cs`: every run writes the same bytes.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

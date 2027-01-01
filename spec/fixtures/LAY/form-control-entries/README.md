# LAY/form-control-entries

**Exercises:** FS-03 §14.4 and FS-01 §4.14: lists and drop-downs whose entries stand in the file and in no cell, and how
much of the cells is seen through the fill and the line of a check box.

**Registered under:** `F-LAY-form-control` (FS-03).

## Intent

A macro fills a list with `AddItem` or `List`, and Excel saves the entries in the part of the control
(`itemLst/item/@val`) and once more in the legacy drawing (`x:ListItem`). No cell holds them. Each control of the one
sheet, `Stored`, is named after what it is there for.

| rows | what they hold |
|---|---|
| 2 to 8 | drop-downs with the second of twelve entries chosen, with one chosen by a number in a cell, and with none; lists with one entry chosen, with two, and scrolled by three |
| 10 to 14 | a list of an empty entry, one with blanks in front, one of two lines, one with `&` and `"`, and one that is too long; a drop-down whose number is past the last entry, and one with the empty entry chosen |
| 16 to 20, blue | check boxes and option buttons with half a fill, half a line, both, a line that was given no weight (`3e-5mm` in the file), one of 0.05 pt, one of a pattern, of which Excel prints nothing, and one of a quarter point |
| 23 to 29 | three lists of one height: one of twelve rows with the last entry chosen, one of five, and one of none, around which Excel prints a bold line |

## Ground truth

`excel.json` is what Excel 16.0.20625 printed of this very file on 31 December 2026, in points from the paper's
corner: the place of the picture that Excel makes of each control, for a check box and an option button its fill and
its line with their opacity and the width of the line, and the left end and the baseline of every line of words. The
entries of the lists and drop-downs are part of Excel's pictures; the test has them as they were read by eye.

`tools/oracle-probe/fs03-form-controls.ps1` makes the workbook and has Excel print it, `fs03-form-controls.py`
reads the answers. How far a list is scrolled is written into the file afterwards, and so are the five rows and the
none: Excel has no property for either. It keeps the number of rows in the legacy drawing alone (`x:Page`), and prints
as many whatever the height of the list is.

## Excel verdict

**Desktop Excel opens it**: it wrote the workbook and exported the answers from it. The names that Excel puts into a
workbook are taken out.

## Assertions

`tests/Rendlio.Layout.Tests/FormControlEntriesFixtureTests.cs`: the same entries as on Excel's page, fills and lines of
Excel's colour, opacity and width in Excel's place, and a report that has all nineteen controls as drawn.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

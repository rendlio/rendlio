# LAY/number-room

**Exercises:** FS-03 §8.1: whether a number fits its column, and what stands in the cell when it does not.

**Registered under:** `F-NUM-hash-fill` (FS-02).

## Intent

Excel prints a number whole or as a row of `#`, and which of the two is a question of one pixel. So the
columns of this workbook are a few pixels wider and narrower than their numbers need. The grid font is
Calibri 11 and every sheet prints its gridlines on one page of A4.

| sheet | what it holds |
|---|---|
| `Codes` | ten number formats, one to a row, in ten columns four display pixels apart: whole numbers, a literal behind the digits, thousands and decimals, brackets for negatives, an accounting format, a currency, a date, a scientific format, a percentage |
| `Scaled` | the same at 60 % |
| `Alignments` | one number under eight alignments: left, centred, right with an indent, left with two, fill, wrapped, shrunk to fit, centred across columns |
| `Fonts` | the same number in six fonts that are not the grid's |
| `Narrow` | columns of 11 to 45 pixels: one, two and five digits under `General` and under `0`, and a date |
| `Merged` | numbers that fit the merged range and not its first column, and one that does not fit |

## Ground truth

`excel.json` holds what Excel's own print shows in each cell, row by row, without spaces. It was read off the
PDF that Excel 16.0.20625 exported from this very file, on a display of 168 dpi, through "Microsoft Print to
PDF". `tools/oracle-probe/fs03-printed-grid.py` writes the workbook (`author <dir> number-room`) and the answers
(`number-room <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds
no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/NumberRoomTests.cs`: every cell of every sheet shows the same characters as in
Excel's print, under an English and a German system culture, and the report has no entry about it.

**No golden `expected.ir.json`:** the answers are Excel's.

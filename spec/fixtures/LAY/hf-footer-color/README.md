# LAY/hf-footer-color

**Exercises:** FS-03 §11.4: when Excel prints the first text of a footer in black though the workbook's first font has
another color, each page beside Excel's own.

**Registered under:** `F-LAY-hf` (FS-03).

## Intent

The first font of the workbook is Calibri 11 in dark red. "Own" below is a cell in that very font record, "twin" one in a
second record that looks the same, and "dark" one in Arial. Every sheet has `Left`, `Middle` and `Right` in its header,
and in its footer unless the table says otherwise. Excel's header is red on every page, and so is every text of a footer
but the first one, whose color the last column gives.

| sheet | page | what it holds | `Left` in Excel's footer |
|---|---|---|---|
| `Own` | 1 | one cell, own | black |
| `Twin` | 2 | one cell, twin | red |
| `Later row` | 3 | own, and dark in the next row | red |
| `Later column` | 4 | dark, and own in the next column | black |
| `Merged` | 5 | own in the merged range `A1:C1`, and dark in the next row | black |
| `Merged other` | 6 | dark in the merged range, and own in the next row | red |
| `Format hides it` | 7 | dark, and own with the number format `;;;` in the next row | black |
| `Empty text` | 8 | dark, and own with the formula `=""` in the next row | black |
| `No value` | 9 | dark, and own without a value in the next row | red |
| `Hidden row` | 10 | dark, and own in a hidden row | red |
| `Number` | 11 | own, with a number format that prints it in blue | black |
| `Rich text` | 12 | own, and its text has a run of another font | black |
| `Rule` | 13 | own, and a conditional format that makes it blue | red |
| `Table` | 14 | own, in a table whose style makes it blue | red |
| `Size` | 15 | the first font in 14 pt; the footer is `&14Left` | black |
| `Bold` | 16 | the first font in bold; `&BLeft` | black |
| `Color code` | 17 | the first font in blue; `&K0000C0Left` | blue: a color that the footer states stays |
| `Font code` | 18 | own; `&"Calibri,Regular"Left` | black |
| `Arial code` | 19 | Arial in the color of the first font; `&"Arial,Regular"Left` | black |
| `Theme code` | 20 | own; `&"-,Regular"Left` | red |
| `Two styles` | 21 | own; a bold word in the left section | red |
| `Two lines` | 22 | own; two lines in the left section | red |
| `Right alone` | 23 | own; the footer has a right section only | that one is black |
| `Blank first` | 24 | own; the left section is a blank | no text is black |
| `Half` | 25 | own, at `scale="50"` | black |
| `Cells alone at half` | 26 | the same with `scaleWithDoc="0"`: the footer in full size | red |
| `Repeated row` | 27, 28 | own in the repeated row and the next one; dark alone on the second page, which begins at row 3 | black, red |
| `Repeated row above` | 29, 30 | own in the merged range `A1:C1` of the repeated row; dark on the second page, which begins at row 2 | black, black |
| `Text to the left` | 31, 32 | a text, own, on the first page; dark one row higher on the second | black, black |
| `Number to the left` | 33, 34 | the same with a number | black, red |
| `Text to the right` | 35, 36 | dark on the first page; a text, own and aligned to the right, one row lower on the second | black, black |
| `Plain to the right` | 37, 38 | the same without the alignment | red, black |
| `Merged below` | 39, 40 | dark on the first page, rows 1 and 2; own in the merged range `A3:C3` on the second | black, black |
| `Merged farther` | 41, 42 | the same with `A4:C4` | red, black |
| `Middle first` | 43 | own; the footer is `&CMiddle&LLeft&RRight` | red, and `Middle` is black |
| `Right first` | 44 | own; `&RRight&LLeft&CMiddle` | red, and `Right` is black |
| `Blank in the middle first` | 45 | own; `&C &LLeft&RRight` | no text is black |
| `Code in the middle first` | 46 | own; `&C&B&LLeft&RRight` | black |
| `Shrunk` | 47 | own with `shrinkToFit`, and the text is longer than its column | red |
| `Shrink that fits` | 48 | the same with a text that fits | black |
| `Shrunk and merged` | 49 | own with `shrinkToFit`, longer than the merged range `A1:C1` | red |
| `Shrink that fits, merged` | 50 | the same with a text that is longer than column A and fits the range | black |
| `Rule without effect` | 51 | own, and a conditional format with `<b val="0"/>` | black |
| `Bold by a rule` | 52 | own, and a conditional format that makes it bold; the footer is `&BLeft` | black |

## Ground truth

`excel.json` is Excel's answer: per page the texts within 54 pt of the top and the bottom edge, each with its left end,
its baseline and its right end in points and its color, and the order in which the header, the sheet and the footer are
painted. It was read off the PDF that Excel 16.0.20625 exported from this very file on 2027-01-01, on a display of 168 dpi,
through "Microsoft Print to PDF". `tools/oracle-probe/fs03-footer-color.py` writes the workbook (`fixtures <dir>`), drives
Excel (`export <dir>`) and writes the answer (`answers <dir>`).

## Excel verdict

**Desktop Excel opens it**: it exported the answer from it. The file is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/HeaderFooterExcelFixtureTests.cs`: 52 pages, and on each the texts of `excel.json` and no
other, 0.3 pt from Excel's baseline and 1.6 pt from its left end at most, in the same color to two steps of 255; and the
header, the sheet and the footer painted in the order of `excel.json`.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

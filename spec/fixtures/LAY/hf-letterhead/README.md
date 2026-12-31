# LAY/hf-letterhead

**Exercises:** FS-03 §11.1 rule 6 and §11.3 to §11.5: the header a page takes by its place in the whole print, the
theme's colors, a line that divides, and the picture of a header, on one print of nine sheets, each page beside
Excel's own.

**Registered under:** `F-LAY-hf`, `F-LAY-hf-variants` and `F-LAY-hf-picture` (FS-03).

## Intent

| sheet | pages | what it holds |
|---|---|---|
| `Letter` | 1, 2 | `differentFirst="1"`: a logo, a title in theme color 4, 24 % darker (`&K04-024`), and a smaller line in color 5, 39 % lighter; from the second page on no title, and the logo in the footer |
| `Offer` | 3, 4, 5 | `firstPageNumber="10"`, `differentFirst="1"` and `differentOddEven="1"`: `odd 10`, `even 11`, `odd 12`, and its own first header on no page |
| `Hidden` | none | a hidden sheet between the two |
| `Nothing` | none | a sheet without content |
| `Long` | 6 | margins that leave 150 pt: a header of three lines, and a footer that divides after a hyphen, after a blank and inside a word that is longer than a line |
| `Codes` | 7 | two codes side by side (`&K04-024&B`), a color whose number the theme does not have (`&K12-050`), a hexadecimal one, two styles in a line, two sizes in two lines |
| `Half` | 8 | `scale="50"`: a picture above a text, and one between two texts |
| `Unaligned` | 9 | `alignWithMargins="0"` over margins of 100 and 250 pt |
| `NoPicture` | 10 | a `&G` between two texts and no picture for it |

The picture is one PNG of 120 by 60 pixels, four quarters in four colors, drawn by the script. A second one lies in the
package and is on no page.

## Ground truth

`excel.json` is Excel's answer: per page the texts within two inches of the top and the bottom edge, each with its left
end, its baseline and its right end in points and its color, and the rectangle of every picture. It was read off the
PDF that Excel 16.0.20625 exported from this very file on 2026-12-30, on a display of 168 dpi, through "Microsoft
Print to PDF". `tools/oracle-probe/fs03-headers.py` writes the workbook (`fixtures <dir>`), drives Excel
(`export <dir>`) and writes the answer (`answers <dir>`).

## Excel verdict

**Desktop Excel opens it**: it exported the answer from it. The file is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/HeaderFooterExcelFixtureTests.cs`: ten pages, and on each the texts of `excel.json` and no
other, 0.3 pt from Excel's baseline and 1.6 pt from its left end at most, in the same color to two steps of 255; and
each picture's rectangle to 0.3 pt. The report counts four pictures as `rendered`, the one that is not there as
`skipped`, and nothing as `unsupported`.

The 1.6 pt are not a rule. Excel rounds the advance of each letter to a printer pixel, so a line of thirty letters ends
a point away from ours, and a centered or right-aligned one begins there.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

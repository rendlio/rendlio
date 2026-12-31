# STY/workbook-themes

**Exercises:** FS-01 §6.7.3, the theme of a workbook that holds none or states the version of one of Excel's own; §6.1
and §6.4, a first font that the file leaves out or states in part; FS-03 §2.1, the height of a row under that font; and
FS-03 §11.1 rule 3 and §11.4, what a header takes from the two. Each page beside Excel's own.

**Registered under:** `F-STY-colors-theme` and `F-STY-fonts` (FS-01), `F-LAY-hf` (FS-03).

## Intent

Six workbooks of one sheet. Five rows of the first font (the fourth with a stated height of 30 pt) give the height of a
row; seven more fonts follow, with and without a scheme, a name and a size; then each of the twelve theme colors as a
text on a fill of the next one. No workbook names a cell style.

| file | `defaultThemeVersion` | theme part | what it asks |
|---|---|---|---|
| `input.xlsx` | none | none | Excel's own theme of today: Aptos Narrow, rows of 127 printer pixels |
| `no-styles.xlsx` | none | none | the same without a style part |
| `version-2007.xlsx` | 124226 | Georgia and Verdana, colors of its own | the theme of Excel 2007, not the part |
| `version-2013.xlsx` | 166925 | none | the theme of Excel 2013: Calibri with the colors of that year |
| `part.xlsx` | 153222 | Georgia and Verdana, colors of its own | a number that is no version of a theme: the part |
| `first-font.xlsx` | none | none | a first font without a name and a size, bold, struck through, with a double line under it and red; its header flips the bold and the line, and ends in a `&K` that is too short |

## Ground truth

`excel.json` is Excel's answer: per workbook each text with its baseline in pixels of the 600 dpi printer (0.12 pt), its
font, its size, its color and the color of the fill under it. It was read off the PDFs that Excel 16.0.20625 exported
from these very files on 2026-12-31. `tools/oracle-probe/fs01-themes.py` writes the workbooks (`fixtures <dir>`), drives
Excel (`export <dir>`) and writes the answer (`answers <dir>`).

## Excel verdict

**Desktop Excel opens all six**: it exported the answers from them. The files are written by the script part by part and
hold no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/WorkbookThemesFixtureTests.cs`: the words of `excel.json` and no other, in Excel's colors on
Excel's fills; the baselines of the five rows as many printer pixels apart as Excel's; and the fonts that the texts ask
for are the fonts of Excel's page. Aptos Narrow, Aptos Display and the others are not bundled, so the report names each.

`tests/Rendlio.Engine.Tests/WorkbookThemesConversionTests.cs`: the same rows out of a whole conversion, the fonts a user is told
of, and the same bytes on every run.

Where a baseline stands in its row is not asserted here. It is FS-03 §8's, and it is up to five pixels off for some fonts.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

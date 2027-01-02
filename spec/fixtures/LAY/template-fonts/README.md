# LAY/template-fonts

**Exercises:** FS-03 §2.1, §3.2 and §8.5: that a sheet in a font of Office's own themes and templates has the columns,
the rows and the lines it has in Excel's own PDF export, and words as wide as there.

**Registered under:** `F-LAY-mdw`, `F-LAY-col-width`, `F-LAY-row-height` and `F-LAY-row-auto` (FS-03).

## Intent

Thirteen workbooks with the same four sheets, each in one font throughout:

| file | font |
|---|---|
| `input.xlsx` | Gill Sans MT 11 |
| `input-franklin-gothic-book.xlsx` | Franklin Gothic Book 11 |
| `input-franklin-gothic-demi.xlsx` | Franklin Gothic Demi 11 |
| `input-tw-cen-mt.xlsx` | Tw Cen MT 11 |
| `input-tw-cen-mt-condensed.xlsx` | Tw Cen MT Condensed 11 |
| `input-posterama.xlsx` | Posterama 9 |
| `input-avenir-next-lt-pro.xlsx` | Avenir Next LT Pro 11 |
| `input-univers.xlsx` | Univers 11 |
| `input-century-schoolbook.xlsx` | Century Schoolbook 11 |
| `input-seaford.xlsx` | Seaford 11 |
| `input-neue-haas-grotesk-text-pro.xlsx` | Neue Haas Grotesk Text Pro 11 |
| `input-arial-nova.xlsx` | Arial Nova 11 |
| `input-arial-nova-light.xlsx` | Arial Nova Light 11 |

| sheet | what it holds |
|---|---|
| `Columns` | nine stated widths, from 0.5 to 20 characters |
| `Rows` | seven stated heights, from 7.5 to 100 pt |
| `Words` | one word twice, in 8, 11 and 16 pt upright, bold, slanted and both, and upright in 7.5, 9, 10, 12, 14, 20 and 24 pt; then six of them in three lines |
| `Wrapped` | 28 sentences in three column widths, one to a row, every fourth in bold |

The rows of the last two are Excel's own: the file states none of them. Every sheet prints its gridlines, on Letter. No
font is in the files, and no machine without Office has one of these: what the page shows comes from
`spec/fonts/excel-line-metrics.txt`, which holds numbers alone.

## Ground truth

`excel.json` is Excel's answer: per workbook the pages of each sheet; per page the x of every vertical and the y of every
horizontal gridline and the corner of the heavier outline, in printer pixels of 0.12 pt from the paper's corner; and in
`words`, for each line of the sheet `Words`, how far the second word begins from the first. It was read off the PDFs that
Excel 16.0.20625 exported from these very files on 2 January 2027, on a display of 168 dpi, through "Microsoft Print to
PDF". `tools/oracle-probe/fs03-printed-grid.py` writes the workbooks (`author <dir> template-fonts`) and the answers
(`template-fonts <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

Office fetches some of these fonts itself when a workbook first asks for one. Excel counts the columns of that first time
in the digit of another font, so let it open the files once before the export that counts.

## Excel verdict

**Desktop Excel opens all thirteen**: it exported the answers from them. They are written by the script part by part and
hold no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/TemplateFontsFixtureTests.cs`: for each workbook the same pages, each with the same edges, to
the pixel, and the second word of each line within two pixels of where Excel begins it. Tw Cen MT Condensed is left out of
the last: its letters are a third narrower than those of the font that is drawn in its place.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

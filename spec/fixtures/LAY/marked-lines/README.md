# LAY/marked-lines

**Exercises:** FS-03 §3.2: how high Excel makes a line that holds raised, lowered or underlined text, and at which
width it divides a text; §8.3: where the accounting underline of a cell lies.

**Registered under:** `F-LAY-row-auto`, `F-LAY-wrap`, `F-TXT-vertalign` and `F-TXT-underline`.

## Intent

Two workbooks. `input.xlsx` has Calibri 11 as its first font; in `input-small.xlsx` that is Calibri 6, so that every row
is as high as its own cell asks for and never as high as an empty one.

| file | sheet | what it holds |
|---|---|---|
| `input.xlsx` | `Places` | accounting underlines in rows of a stated height: single and double at the foot, in the middle and at the top of a high and of a low row, under a number, beside an indent, in the colour of the font, under two lines, under a run with an underline of its own, in rows too low to show them, and five cells that Excel gives none |
| `input.xlsx` | `Divided` | twelve texts, each in six columns of 170 to 175 pixels of the display, whose last word just fits the fourth of them: six fonts, and one of them under six alignments and indents |
| `input-small.xlsx` | `Marks` | five fonts at four sizes: plain, raised, lowered, and with a single and a double accounting underline |
| `input-small.xlsx` | `Mixed` | seven lines of several runs in three fonts, at the foot, at the top, in the middle and wrapped: raised beside lowered text, another font in one of the runs, and cells whose own font is not that of their text |

Every sheet prints its gridlines, on A4.

**What it does not hold:** text that is raised or lowered **and** has an accounting underline. Excel's rule for the two
together is not known to the pixel (FS-03 OPEN-73).

## Ground truth

`excel.json` holds, for each page, the y of every row edge; for `Places` also each accounting line (left, top, right
and foot) and every baseline, all in printer pixels of 0.12 pt from the paper's corner. It was read off the PDFs that
Excel 16.0.20625 exported from these very files through "Microsoft Print to PDF", on a display of 168 dpi, on
1 January 2027. `tools/oracle-probe/fs03-marked-lines.py` writes the workbooks (`author <dir>`) and the answers
(`answers <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens both**: it exported the answers from them. They are written by the script part by part and hold no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/MarkedLinesTests.cs`: every row edge stands on the same pixel; every accounting line of
`Places` is there, as long and as high as Excel's to one pixel and where Excel draws it to two; every baseline stands
within four pixels (half a point); no row has a line that Excel leaves out.

**No golden `expected.ir.json`:** the answers are Excel's.

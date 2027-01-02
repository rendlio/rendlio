# LAY/marked-lines

**Exercises:** FS-03 §3.2: how high Excel makes a line that holds raised, lowered or underlined text, and at which
width it divides a text; §8.3: where the accounting underline of a cell lies.

**Registered under:** `F-LAY-row-auto`, `F-LAY-wrap`, `F-TXT-vertalign` and `F-TXT-underline`.

## Intent

Three workbooks. `input.xlsx` has Calibri 11 as its first font; in `input-small.xlsx` that is Calibri 6, so that every row
is as high as its own cell asks for and never as high as an empty one. `input-statement.xlsx` is a page as an accountant
writes it, with an accounting underline under almost everything.

| file | sheet | what it holds |
|---|---|---|
| `input.xlsx` | `Places` | accounting underlines in rows of a stated height: single and double at the foot, in the middle and at the top of a high and of a low row, under a number, beside an indent, in the colour of the font, under two lines, under a run with an underline of its own, in rows too low to show them, and five cells that Excel gives none |
| `input.xlsx` | `Divided` | twelve texts, each in six columns of 170 to 175 pixels of the display, whose last word just fits the fourth of them: six fonts, and one of them under six alignments and indents |
| `input-small.xlsx` | `Marks` | five fonts at four sizes: plain, raised, lowered, and with a single and a double accounting underline |
| `input-small.xlsx` | `Mixed` | seven lines of several runs in three fonts, at the foot, at the top, in the middle and wrapped: raised beside lowered text, another font in one of the runs, and cells whose own font is not that of their text |
| `input-statement.xlsx` | `Statement` | 21 rows: a heading longer than its column, two centred across two and three columns, one longer than the two it is centred across, a text over both its neighbours, years, amounts in dollars, euros and pounds, negative ones and one in red, `n/a`, a label that wraps and totals, merged over two rows beside a larger sign in the first of them, `#` of a date and of a number in a column without room, and numbers, a fraction, a zero, a date and a text in cells that wrap, most of them beside one that does not, and ranges over one and two rows, some of them wrapping, one beside a larger sign in its last row |

Every sheet but `Statement` prints its gridlines, all on A4.

**What it does not hold:** text that is raised or lowered **and** has an accounting underline. Excel's rule for the two
together is not known to the pixel (FS-03 OPEN-73).

## Ground truth

`excel.json` holds, for each page, the y of every row edge; for `Places` also each accounting line (left, top, right
and foot) and every baseline; for `Statement` each such line with its color, and where each text begins. All are printer
pixels of 0.12 pt from the paper's corner, read off the PDFs that Excel 16.0.20625 exported from these very files through
"Microsoft Print to PDF", on a display of 168 dpi, on 1 January 2027. `tools/oracle-probe/fs03-marked-lines.py` writes
the workbooks (`author <dir>`) and the answers (`answers <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens all three**: it exported the answers from them. They are written by the script part by part and hold no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/MarkedLinesTests.cs`: every row edge stands on the same pixel; every accounting line of
`Places` is there, as long and as high as Excel's to one pixel and where Excel draws it to two; every baseline stands
within two pixels; no row has a line that Excel leaves out. The 70 lines of `Statement` begin, end and lie within two
pixels of Excel's, in its colors, and its 96 texts begin within three and stand within two, all but six within one. One line is left out of that
as long as the heading that is longer than its columns is cut at their edge (FS-03 OPEN-73): the report names that cell,
and no other.

**No golden `expected.ir.json`:** the answers are Excel's.

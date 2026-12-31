# LAY/print-headings

**Exercises:** FS-03 §7's row numbers and column letters, and what they do to §5.3, §6.3, §6.5 and §6.6: they take their
room on every page, so fewer rows and columns fit on it.

**Registered under:** `F-LAY-headings` (FS-03).

## Intent

29 sheets that state `printOptions/@headings="1"`, on Letter, in Calibri 11. A sheet is one case, and its name says
which: with gridlines and without, at 60 % and 150 %, over several pages, with repeated rows and columns, with one and
with two print areas, with hidden rows and columns, centered, read from the right, with narrow columns and with a row
lower than its number, with numbers of three and of four digits, with a drawing, in draft, with nothing on it; and
fitted to one, two and three pages across and down (`w2-21` is two pages wide and 21 columns), with repeated titles and
with a column wider than the page.

## Ground truth

`excel.json` is Excel's answer: for each sheet one entry per page, in printer pixels of 0.12 pt from the paper's corner.

| key | what it is |
|---|---|
| `x`, `y` | the heavy lines, from left to right and from top to bottom: the outline, the line between headings and cells, the lines between two letters and between two numbers |
| `columns`, `rows` | the columns whose letters stand on the page and the rows whose numbers do; `1 9-12` is A and I to L |
| `letter`, `number` | where the first letter and the first number begin, on their baseline |

It was read off the PDF that Excel 16.0.20625 exported from this very file through "Microsoft Print to PDF".
`tools/oracle-probe/fs03-pages.py` writes the workbook (`author <dir> input-headings`) and the answers
(`headings <dir>`), `fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/PrintHeadingsFixtureTests.cs`: every sheet has Excel's pages, every page Excel's lines to
the pixel, Excel's letters and numbers, and the first of each where Excel sets it.

Two things differ, and the test leaves them out:

- `draft`: Excel prints the letters alone, without numbers and lines. `@draft` is not followed yet, and the report says
  so (`W3018`).
- `right-to-left`, `right-to-left-plain`: the numbers stand to the right of the cells, as in Excel, but the columns still
  run from left to right.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

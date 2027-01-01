# LAY/notes-as-displayed

**Exercises:** FS-03 §16.2's boxes, `pageSetup/@cellComments="asDisplayed"`, what they widen (§4.2), where they lie over
the sheet (§12), and FS-01 §4.14, which reads the notes and their boxes.

**Registered under:** `F-LAY-comments-print` (FS-03).

## Intent

Twenty sheets in Calibri 11. A sheet is one case, and its name says which: `sides` holds the corner a line begins at,
on all four sides of a cell; `look` and `look too` the fills, outlines, dashes and shadows of a box, one that is not
printed and one as Excel itself writes it; `corners` a box over its own cell, one under its edge and one beside merged
cells; `text` the fonts, breaks and alignments of the text and one that is too high for its box; `range` a box that
widens the printed range and a hidden one that does not; then a print area, a scale of 170 %, repeated rows, two boxes
over one another, hidden rows, a sheet without cells, and a draft, which prints no box. `margins` holds boxes that state
the margins of their text, all four, some or none of them and in other units, and one whose margins count for nothing;
`at 130` and `at 50` texts whose lines end at other words than at 100 %, in boxes whose edges are those of cells;
`shadows` one without a colour, on white and on Excel's old yellow, and those that are seen through a box or are of its
outline alone; `letters` the words of the alignments in small and in capital letters and with a blank beside them, and
single lines that are justified or distributed upright. `page's edge` holds boxes that end where a page does, begin
there or go over it, at 80 %, where the sums of rows and of columns do not come out even; `hidden edge` two that begin in
the hidden last column and the hidden last row of a page, and two pages whose only column is hidden.

## Ground truth

`excel.json` is Excel's answer: for each sheet one entry per page, in printer pixels of 0.12 pt from the paper's corner.

| key | what it is |
|---|---|
| `words` | each word with the place of its first letter, on its baseline; behind it `bold` and its colour, if it has any |
| `shapes` | what is painted beside the letters, in the order it is painted: `line` with its two ends, `arrow`, `fill`, `angle` (the shadow of a box that lets see through it) and `outline` with their edges; then the colour, and of an outline its width in points and its dashes. The arrow is a picture in Excel's PDF, and has no colour here |

It was read off the PDF that Excel 16.0.20625 exported from this very file through "Microsoft Print to PDF".
`tools/oracle-probe/fs03-notes.py` writes the workbook (`author <dir>`) and the answers (`read <dir>`),
`fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/NotesFixtureTests.cs`: every sheet has Excel's pages, every page Excel's words and no other,
each within 3.5 pixels of its place, and the lines, arrows, shadows, fills and outlines of Excel in its order, within
3.5 pixels, in its colours, widths and dashes. On the sheet `corners`, where a box ends one pixel of the screen inside a
row, it is within 7.5: Excel prints that one pixel as four and we as six. The words of the header are asked for, but
not where they stand.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

# LAY/notes-at-end

**Exercises:** FS-03 §16.1's pages of notes, `pageSetup/@cellComments="atEnd"`, and FS-01 §4.14, which reads the notes.

**Registered under:** `F-LAY-comments-print` (FS-03).

## Intent

Fourteen sheets, whose first font is the one that Excel gives a new workbook, Aptos Narrow 11. A sheet is one case, and
its name says which: `list` holds the order of the notes and what their runs state and do not change, `pages` notes that
go over to the next page and one whose separating line would begin a page; print areas, one of whole columns and one
without a cell; hidden rows and columns; a sheet with notes and no cell; a sheet fitted to one page; one read from the
right; margins that leave a word no room, and margins that leave a text none; `none`, which prints no note; and two
with a page behind their last cell on which nothing stands, `empty page` with a note and `no note` without any: both
print that page.

## Ground truth

`excel.json` is Excel's answer: for each sheet one entry per page, in printer pixels of 0.12 pt from the paper's corner.

| key | what it is |
|---|---|
| `words` | each word with the place of its first letter, on its baseline; behind it `bold` and its colour, if it has any |
| `shapes` | what is painted beside the letters; nothing on these pages |

It was read off the PDF that Excel 16.0.20625 exported from this very file through "Microsoft Print to PDF".
`tools/oracle-probe/fs03-notes.py` writes the workbook (`author <dir>`) and the answers (`read <dir>`),
`fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/NotesFixtureTests.cs`: every sheet has Excel's pages, and every page Excel's words and no
other, each within 3.5 pixels of its place, bold where Excel's is. The words of the header are asked for, but not where
they stand.

**No golden `expected.ir.json`:** the answers are Excel's, and a second file of ours would only repeat them.

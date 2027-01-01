# LAY/spread-text

**Exercises:** FS-03 §8.2 and §8.3: words that are spread over their column, lines that are spread over the height of
their row, and text that is repeated over the empty cells beside it.

**Registered under:** `F-LAY-halign-justify` and `F-LAY-halign-fill`.

## Intent

Each sheet is one page of A4, `Pages` three, whose first row and first column are grey, so that every place can be read
from the corner of the first cell, or of the first row on the later pages. Every word begins with the only `l` it has, so
the places of that letter are the places of the words.

| sheet | what it holds |
|---|---|
| `Justified` | a text of several lines in Calibri 11 and Arial 10, a row for each case: `justify`, also with a line feed after the first words; `distributed`, also with a single word and with an indent; `justify` and `distributed` down the cell, with and without the same across it, and a single word distributed down |
| `Filled` | text under `fill`: before empty cells that state it too, before a value, longer than its cell with and without room behind it, two such texts beside each other, at 45 and at 90 degrees, with a line feed, and with `justify` and `distributed` down the cell |
| `Gaps` | blanks under `distributed`, `justify` and `distributed` with an indent: two beside each other, at the end and at the front of a line, and three over a text of several lines; then the same gaps written by number formats: a literal blank, the room for a sign at two places and in front, and a `*` that fills an accounting format |
| `Pages` | six columns on a page. Text and a number under `fill` over 17 columns, a text under it whose run ends with the first value of the second page and one whose run ends a column before, a text longer than its run; two texts centred across columns, one whose run reaches that value and one whose run does not. The third page holds no value |

## Ground truth

`excel.json` holds, in points from the corner of the first cell, where Excel prints each word. It was read off the PDF
that Excel 16.0.20625 exported from this very file through "Microsoft Print to PDF" on 1 January 2027. The pages of
`Pages` are `Pages`, `Pages 2` and `Pages 3` in it, and the last one has no word.
`tools/oracle-probe/fs03-turned-text.py` writes the workbook (`author <dir>`) and the answers (`answers <dir>`),
`fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds
no document properties.

## Assertions

`tests/Rendlio.Layout.Tests/TurnedTextFixtureTests.cs`: every word stands within 1.1 points of its place in Excel's print,
and no word is there that Excel does not print. The report calls nothing approximated.

**No golden `expected.ir.json`:** the answers are Excel's.

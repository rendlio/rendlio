# LAY/center-across

**Exercises:** FS-03 §8.2's `centerContinuous` row with §3.2, §8.1, §8.5, §8.7 and §8.8: where a text that is centred
across columns is divided, how far it is shrunk, over what it runs, and where an amount and hashes stand; and §8.2's rule
for what a later page shows of a text that begins to the left of it.

**Registered under:** `F-LAY-halign-cc`, `F-LAY-wrap`, `F-LAY-shrink` and `F-LAY-spill`.

## Intent

"Center Across Selection" is how people set a heading over a group of columns without merging them. Excel has the room of
all these columns for it: a heading that wraps stays on one line where they are wide enough together, and an amount in an
accounting format stands at the right end of the last one. So each row of this workbook holds one text over one, two or
three columns, and nothing else differs. The columns of `Wrap` are as wide as it takes for three pixels of the printer,
more or less, to put a word on another line.

| sheet | what it holds |
|---|---|
| `Wrap` | headings that wrap, over one, two and three columns |
| `Shrink` | one that is shrunk to fit |
| `RunsOver` | one that is longer than its columns: beside empty cells, beside a value at either side, beside an empty text |
| `Numbers` | amounts in two accounting formats; numbers and dates that have no room, one of them in a cell that wraps; `TRUE` |
| `Hidden` | a hidden column in the run, with a value and without, and behind it |
| `Rows` | headings that wrap, in rows that state no height |
| `Value`, `Empty`, `Cell` | texts of growing length at the edge of a page, set to the left, in the middle and across two columns; on the next page stands a value, nothing, or an empty cell with a fill behind it |
| `Stopped`, `StoppedToo` | a value in the row of the text stops it on the next page, without and with a value that stands further left |
| `Back` | texts that run over to the page before |
| `Above`, `Below`, `BelowNot` | four rows to a page: a value on the page above or below counts for this one where it hangs together with the values of this one, and does not where a row between them holds none |
| `Wrapped` | headings that wrap, one of them with a line feed, three shrunk as well, one justified downwards, over the edge of a page: the next one shows their lines where the same text on one line would reach the value |
| `Free` | four of them without a print area and without a value on the next page, where they have to reach the column behind the last one that is printed |
| `Between` | a text that ends less than four pixels before a value, and two pages between them |

## Ground truth

`excel.json` holds, for each page of each sheet, its lines from the top: the letters that are seen, where the first of
them begins, where the last one ends, and the baseline, in points. A text of one letter is a mark and is left out. It was
read off the PDF that Excel 16.0.20625 exported from this very file through "Microsoft Print to PDF" on 2 January 2027.
`tools/oracle-probe/fs03-center-across.py` writes the workbook (`author <dir>`) and the answers (`answers <dir>`),
`fs03-printed-grid.ps1` drives Excel between the two.

## Excel verdict

**Desktop Excel opens it**: it exported the answers from it. It is written by the script part by part and holds no
document properties.

## Assertions

`tests/Rendlio.Layout.Tests/CenterAcrossTests.cs`: each page shows the same lines with the same letters, each of them
begins and ends within 1.3 points of Excel's and stands on its baseline to within 0.3, and the report calls nothing
approximated.

**No golden `expected.ir.json`:** the answers are Excel's.

# LAY/slicers

**Exercises:** FS-03 §14.2, the slicer of a table: which buttons it has, in which order, how each looks and where it
stands; FS-01 §4.11's filters, §4.14 and §6.10.

**Registered under:** `F-LAY-slicer` (FS-03 §14.2).

## Intent

The file names a column and nothing else, so everything that is on the buttons follows from the cells and from the
filter of the table. Five slicers of one table ask for it from five sides.

## Provenance

`python -I tools/oracle-probe/fs03-slicers.py spec/fixtures` writes it, packed **stored**: 28 054 bytes, SHA-256
`f055d6357825ad62d98a5523ed0d7b8f23afe0b7f8b8b897ec6d3eab35b1f390`. Its parts have the form in which Excel 16.0.20625
wrote slicers over a table of the same shape. The words and the numbers are ours.

## The workbook

`Table` holds a table of four columns and ten rows, filtered to `North`, `South` and `co-op` in the first one; five rows
are hidden. `Slicers` holds the slicers:

| slicer | what it asks |
|---|---|
| `Place` | the filtered column: what is selected, `coop` before `co-op`, every item with data |
| `Kind of goods` | items without data behind the others, `(blank)` at the end, a scroll bar, a style of Excel's own |
| `Size` | numbers by their value, three columns, buttons with a gradient |
| (without a header) | days in their own order and not from A to Z, two columns, `@startItem` |
| `A caption that i...` | a style of the workbook's own, `descending`, low buttons, a caption that is too long |

## What is drawn

The cells of `Table` and the five slicers. The report has no `F-LAY-slicer` entry, because all of them are as in Excel.
The tables of texts and places are in `tests/Rendlio.Engine.Tests/SlicerConversionTests.cs`.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt on 31 December 2026 and exported them. All 34 texts of the
page with the slicers stand within half a point of ours, and none is missing.

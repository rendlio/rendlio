# LAY/timelines

**Exercises:** FS-03 §14.2, the slicer of a pivot table and the timeline; FS-01 §4.14 and §6.10.

**Registered under:** `F-LAY-slicer` (FS-03 §14.2).

## Intent

A pivot table's slicer lists its items as numbers into the pivot cache, in an order of its own, and the names come from
two places. A timeline has an axis, a selection and a first day in view, and each of the three timelines here has them
in another level.

## Provenance

`python -I tools/oracle-probe/fs03-slicers.py spec/fixtures` writes it, packed **stored**: 27 073 bytes, SHA-256
`a969f6c31698a6ca316031256ff71f51be223f8aaeca4b666317271aa84fee9e`. Its parts have the form in which Excel 16.0.20625
wrote a slicer and timelines over a pivot table of the same shape. The words and the numbers are ours.

## The workbook

`Data` holds six rows, `Pivot` a pivot table over them, filtered to the first half of 2026, and `Board`:

| slicer or timeline | what it asks |
|---|---|
| `Region` | a field that the slicer cache writes `REGION`, an item that the pivot table names `Up north`, an empty one without data |
| `Months` | the months, the selection inside the view, a scroll bar with its thumb |
| (without a header) | the days, the selection cut by the view, no scroll bar, a selection made in quarters |
| `A caption that …` | the years in a narrow box: two texts that are too long, labels cut at both edges |

## What is drawn

All of it, and the report has no `F-LAY-slicer` entry. The tables of texts and places are in
`tests/Rendlio.Engine.Tests/SlicerConversionTests.cs`. The texts of a timeline are Aptos Narrow in Excel, which is not
among the bundled fonts; ours are drawn in Carlito, and the report says so.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt on 31 December 2026 and exported them. Of the 44 texts of
`Board` 41 stand within half a point of ours. The names of the three levels, which end at the right edge, begin up to
1.4 points beside theirs, because the letters of the two fonts are not equally wide.

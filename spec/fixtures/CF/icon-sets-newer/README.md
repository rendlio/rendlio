# CF/icon-sets-newer

**Exercises:** FS-04 §1's icon sets of the x14 half and FS-04 §5.10's sets put together from icons of
others. Excel writes such a rule into the sheet's `extLst` and nothing of it beside the classic rules.

**Registered under:** `F-CF-icon-set` and `F-CF-icon-custom`.

**Assertions:** `tests/Rendlio.Layout.Tests/IconSetsNewerFixtureTests.cs`.

## The rows

One sheet, `Newer`. Every rule covers `A:E` of its row. The cells hold 0, 25, 50, 75 and 100, but for rows
14 and 15, and the thresholds are 33 and 67 percent, but for rows 3 and 15.

| row | the rule | what is on the page |
|---|---|---|
| 1 | `3Stars` | an empty, a half and a full star |
| 2 | `3Triangles` | a red triangle, a yellow dash, a green triangle |
| 3 | `5Boxes`, thresholds 20, 40, 60, 80 | none to four boxes filled |
| 4 | `custom`: `3Symbols` 0, `NoIcons`, `5Boxes` 4 | a red cross, an empty place, four boxes |
| 5 | `custom` and `reverse`: `3Stars` 0, `3Flags` 1, `3Arrows` 2 | the icons in the order the file names them |
| 6 | `3Stars`, `reverse`, `showValue="0"` | the stars turned over, without the numbers |
| 7 | `3Stars` with priority 7, classic `3Arrows` with 107 | the stars |
| 8 | `3Stars` with 108, classic `3Arrows` with 8 | the arrows |
| 9 | both with priority 9 | the arrows |
| 10 | `3Stars` without a priority | nothing, and W2514 |
| 11 | `custom` with one icon, a red flag | the flag, then the set's own half and full star |
| 12 | three flags named, but not `custom` | the stars |
| 13 | `custom`, all three places `NoIcons`; classic `3Arrows` with priority 113 | nothing: the first rule has the cells |
| 14 | `3Stars` over 0, 100, a text, `TRUE` and `#N/A` | two stars |
| 15 | `3Stars`, `num` thresholds 33 and 67 with `gte="0"`, over 0, 33, 50, 67, 100 | 33 has the empty star and 67 the half one |

**`expected.ir.json`** is the canonical IR of this workbook's page, written by `CfPageTests` and compared
with it in three cultures.

## Excel verdict

**opens.** Excel 16.0.20625 opened these bytes and printed them on 31 December 2026.

## Against Excel's page

Compared on 31 December 2026 with Excel's own export of these bytes: the same icon in every cell, in the
same place. The outlines are drawn for this project (`spec/icons/README.md`), so an edge can lie a dot
beside Excel's. With the system's own fonts the numbers are Calibri's as in Excel; the stored page has the
bundled Carlito.

# LAY/grouped-chart

**Exercises:** FS-19 §9.3 — a chart that is a member of a group stands in the box §9.1 maps its `xdr:xfrm`
to, and is never turned or mirrored: neither by the group around it nor by a turn of its own.

**Registered under:** `F-LAY-group-shape` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-shapes.py spec <dir>` writes it, packed **stored**: 19 415 bytes, SHA-256
`0539276aabd22161f26492d81f8778c5f386ba310800602e4805853fbc7357a7`. Four chart parts of one column series
each, 1, 2 and 3 high, so that a turned or a mirrored chart would show.

## The workbook

One sheet, `Groups`, margins 36 pt. Every group is 150 × 100 pt in its child space and holds a chart, 110 pt
wide, and a green box, 30 pt wide, 10 pt to the right of it.

| group | what it states |
|---|---|
| `Stretched` | half as wide again as its child space |
| `Quarter turn` | `rot="5400000"` on the group |
| `Mirrored` | `flipH="1"` on the group |
| `Own turn` | `rot="5400000"` on the chart's own `xdr:xfrm` |

## What Excel prints, and ours

Read off Excel's own PDF, in points on the page (left, top, right, bottom); ours are the same numbers.

| group | the chart | the box |
|---|---|---|
| `Stretched` | 56, 66, 221, 166 | 236, 66, 281, 166 |
| `Quarter turn` | 316, 46, 426, 146: its centre moves with the turn, its sides do not change | 321, 161, 421, 191: turned |
| `Mirrored` | 96, 236, 206, 336: right of the box, its columns still rise from left to right | 56, 236, 86, 336 |
| `Own turn` | 296, 236, 406, 336: the turn does nothing | 416, 236, 446, 336 |

## Assertions

`tests/Rendlio.Engine.Tests/GroupedChartConversionTests.cs` holds the eight rectangles, the direction of the
columns and a report without a chart that is not drawn. There is no golden: what is inside the four frames is
FS-05's, and would move this directory whenever a chart does.

## Both verbs

`rendlio sheets convert` draws the four charts and answers **exit 0**. `rendlio sheets diagnose` lays nothing
out, so it offers no chart to its painter and keeps FS-05 §12's sentence for each: **exit 2**. The row that
holds the difference is `DiagnoseConvertRungTests`' `Stated`.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed one page, the one read above.

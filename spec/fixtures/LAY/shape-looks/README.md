# LAY/shape-looks

**Exercises:** FS-19 §6, shadows, glows, soft edges, inner shadows and reflections of shapes; §2.3 rule 4, what the angles of an
arc count from; §5 rule 4, the presets whose lines have pointed corners; §3, a mirror and a turn together.

**Registered under:** `F-LAY-shape`, `F-LAY-connector` and `F-LAY-group-shape` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-looks.py author <dir>` writes the workbook: 14 816 bytes, SHA-256
`441bacf863ad1a7c5ae84bf1375651c4f0833995ebf0db6b71026772f487fcd2`. Excel did not save it.

`excel-1.png` to `excel-6.png` are Excel's own pages of it, one to a sheet, a pixel to a point: Excel 16.0.20625 exported the
workbook on 2026-12-31, and `fs19-looks.py pages <dir>` made the pictures out of the PDF. `excel.json`, by the same command,
says where each frame stands, in points from the first cell; the page's margin is 36 pt.

## The workbook

| sheet | frames | what they ask |
|---|---|---|
| `Shadows` | sharp, blurred, grown, leaning, flattened and mirrored shadows; of a line alone, of a half transparent fill, of a turned and of a mirrored shape with the shadow turning along or not, in a turned group, of a connector, of the style | the shadow is of what is printed, moved in the shape's own directions unless `rotWithShape="0"` |
| `Glows` | glows, soft edges and inner shadows of two sizes, alone and together | how far each reaches, and which is made first |
| `Reflections` | whole, half, between two strengths, away, blurred, pressed, turned, of a line, with a shadow, a glow and a soft edge | what is mirrored about which edge, and how it fades |
| `Arcs` | freeforms with one arc or two, in a square, a flat and a tall grid and in EMU, forwards, backwards and more than once round | the angles are seen from the centre, in the path's own grid |
| `Joins` | six presets, each with the six ways to state a corner | four of them are pointed where the line does not say `a:bevel`; `rect` and `triangle` are round |
| `Turns` | arrows mirrored and turned by 33°, 100° and 300°, at the four angles where the box a frame is kept by changes, in groups, and a gradient that turns along | flip, then rotate; a frame mirrored once changes its box just past 45°, not at it |

## Assertions

`tests/Rendlio.Engine.Tests/LooksConversionTests.cs` converts the workbook to pictures of its pages and compares every one of the 136 frames,
with what stands around it, with Excel's page: the mean difference of the colours stays below a bound for each sheet. There is no
golden: an effect is a picture of its own, and what it shows is what the test compares.

## Expectation

Everything `rendered` but `ramp flipH 33`, a gradient, which is `approximated` with **W4202** (§4). Exit **1**.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed six pages.

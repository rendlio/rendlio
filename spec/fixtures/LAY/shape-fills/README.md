# LAY/shape-fills

**Exercises:** FS-19 §4 and §4.1, what patterns and gradients look like in a shape; §5, the same along a line; §9.1, a fill that a
whole group shares.

**Registered under:** `F-LAY-shape` and `F-LAY-group-shape` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-looks.py author <dir>` writes the workbook: 138 988 bytes, SHA-256
`3aae781823c5bbb0468ebede5ea340dbf3bb210cf85912db76f67202d8ad10dd`. Excel did not save it.

`excel-1.png` to `excel-5.png` are Excel's own pages of it, one to a sheet, a pixel to a point: Excel 16.0.20625 exported the
workbook on 2026-12-31, and `fs19-looks.py pages <dir>` made the pictures out of the PDF. `excel.json`, by the same command,
says where each frame stands, in points from the first cell; the page's margin is 36 pt.

## The workbook

| sheet | frames | what they ask |
|---|---|---|
| `Patterns` | the fifty-four patterns, red on pale yellow; then `lgCheck` without a name, a foreground or a background, and with each of them half or wholly clear | the pixels of each pattern, and what stands for what is missing |
| `Smaller` | patterns on a sheet printed at 60 %: turned, mirrored, in a star, over the faces of a can, in a pressed group, along lines with and without ends, around a picture, and seen through a shadow | the size of a pixel, and that it stays upright |
| `Contours` | gradients about a point, in circles and along the shape, from the middle, from a corner with and without a tile, beside the middle, in half a tile, still in a turned shape; in an ellipse, a star, a hexagon, a sun, a can and a callout with a tail | where the first colour stands, what the gradient spans and how a tile is laid again |
| `Clear` | gradients whose first, middle, last or outer colours are translucent, straight, aslant, about a point, in circles and along a line; opaque ones along lines | when an alpha counts, and what a line's gradient spans |
| `Shared` | gradients along the shape in presets where Excel takes another way; line callouts, whose line is no part of what is spanned; and groups whose members share a gradient, a pattern or a picture, one of them in a nested group and turned | what a fill of a whole group spans |

## Assertions

`tests/Rendlio.Engine.Tests/LooksConversionTests.cs` converts the workbook to pictures of its pages and compares every one of the
157 frames, with what stands around it, with Excel's page: the mean difference of the colours stays below 2.8 to 5.2 of 255 by
sheet, and a few frames that the test names have bounds of their own. There is no golden.

## Expectation

Patterns, circles, contours and every gradient with a clear colour are `rendered`. The other gradients are cut into bands and are
`approximated` with **W4202** (§4), as is the can along the shape, for its lid. The two lines with ends are `approximated` with
**W4207** (§5.2). Exit **1**.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed five pages.

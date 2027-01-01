# IMG/picture-looks

**Exercises:** FS-03 §14.2, what a picture's own frame makes of it: a turn, a cut, a line, a fill, effects, tiles. FS-19 §4.2, a
shape filled with a picture, and §6, the effects, on pictures.

**Registered under:** `F-IMG-picture` (FS-01) and `F-LAY-shape` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-looks.py author <dir>` writes the workbook: 74 448 bytes, SHA-256
`eb7e38c7559ce3686ad33ad397d86bcad38181fd129f358b6f65c6caa2632a28`. Excel did not save it. The pictures in it are made by that
script: six PNG of 160 × 100 pixels and less in hard colours, one that fades from nothing to full, and one in three densities.

`excel-1.png` to `excel-4.png` are Excel's own pages of it, one to a sheet, a pixel to a point: Excel 16.0.20625 exported the
workbook on 2026-12-31, and `fs19-looks.py pages <dir>` made the pictures out of the PDF. `excel.json`, by the same command,
says where each frame stands, in points from the first cell; the page's margin is 36 pt.

## The workbook

| sheet | frames | what they ask |
|---|---|---|
| `Turned` | pictures turned by six angles, mirrored, both, cropped, with a line, half transparent, in groups that are turned, mirrored or pressed | a turn is of the pixels, about the middle of the frame; mirrors come first; what the picture leaves free shows the page |
| `Cut` | pictures in eight presets and in freeforms, open and closed, with and without a line, cropped past the raster over a fill, set in, tiled, with a style | the outline cuts the picture, which is spread over the outline's bounds; the line lies outside of it, whole; the fill is behind |
| `Effects` | lines of three kinds, shadows, glows, soft edges, inner shadows and reflections, on an upright, a cut, a turned and a half transparent picture | every pixel throws its own shadow; the line counts with the picture |
| `Fills` | shapes filled with a picture: stretched, set in and out, cropped, recoloured, tiled at three densities, scaled, moved, aligned, mirrored, turned with the shape and standing still | FS-19 §4.2 |

## Assertions

`tests/Rendlio.Engine.Tests/LooksConversionTests.cs` converts the workbook to pictures of its pages and compares every one of the 97 frames,
with what stands around it, with Excel's page: the mean difference of the colours stays below a bound for each sheet. There is
no golden: the payloads are pictures of 200 pixels to the inch, and what they show is what the test compares.

## Expectation

Every frame `rendered`, exit **0**; the one entry beside them is W5002's stand-in for Arial.

## Excel verdict

`opens`. Excel 16.0.20625 opened these bytes without a prompt and printed four pages.

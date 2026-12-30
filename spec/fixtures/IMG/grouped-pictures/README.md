# IMG/grouped-pictures

**Exercises:** FS-19 §9.1's child space and §9.3's pictures over markup **desktop Excel wrote**, drawn by
FS-03 §14.1's picture arm: a picture in a group that is stretched, turned, mirrored, nested, tilted or cut
by a page break; a cropped, a hidden and an SVG picture in a group; and the order a group's members
paint in.

**Registered under:** `F-IMG-picture` and `F-IMG-svg` (FS-01).

## Provenance

A **desktop-Excel save**, because the markup is the evidence: which box Excel writes for a turned group
and for a member of a stretched one. `tools/oracle-probe/fs03-grouped-pictures.ps1 -Verb author` drove
Excel 16.0.20625 through its object model on 2026-12-29. Excel stamps the user's name and the folder of the
save into a workbook; the driver put `Rendlio` in the place of the names and emptied the folder before it
copied the file here, so `docProps/core.xml` and `xl/workbook.xml` differ from Excel's in those values and
every other part is Excel's. Re-authoring changes the hash below, the golden, the row in
`spec/excel-verdicts.json` and the censuses that count desktop saves.

`input.xlsx`: 11 608 bytes, SHA-256 `0930517c5c3233276eaf7077d3c2b3f799b7353b8927e6f8f6ea5997baa45c83`.
Two pictures of our own: `quad.png`, the 64 × 32 raster of `IMG/picture-crop` — red and green over blue and
yellow, with a black notch in the top left corner, so every flip and turn can be read off the page — and
`mark.svg`, a green field whose left third is magenta, with the PNG Excel made of it.

## The workbook

One sheet, `Groups`, with no cell and a manual break above row 40. Every group holds a 120 × 60 pt picture
and a grey 20 × 60 pt box 10 pt to its right; `<name> picture` and `<name> box` are their names.

| group | what was asked of Excel | what the markup says |
|---|---|---|
| `Stretched` | half as wide again | `a:ext` 225 pt over `a:chExt` 150 pt |
| `Upside down` | turned by 180° | `rot="10800000"` |
| `Mirrored` | flipped left to right | `flipH="1"` |
| `Quarter turn` | turned by 90° | `rot="5400000"`, anchored by the box on its side |
| `Cropped member` | 12, 3, 24 and 9 pt cropped off the picture | `a:srcRect l="25000" t="12500" r="50000" b="37500"` on the member |
| `Nested` | a group `Inner`, flipped top to bottom, and one more box | `flipV="1"` on the inner `xdr:grpSp` |
| `Vector` | the SVG picture | `asvg:svgBlip` beside the PNG |
| `Tilted` | turned by 30° | `rot="1800000"` |
| `Half hidden` | the picture hidden | `hidden="1"` on the member |
| `Across the break` | placed over the break | — |

## What is drawn

The printed rectangle is `A1:I42`: `A1:I39` on page 1 and `A40:I42` on page 2, A4 portrait. Every group
draws its picture and then its box, inside the page's clip. In points on page 1:

| group | the picture | its payload |
|---|---|---|
| `Stretched` | (70.4, 74.6686, 182.0846, 62.6743) | the part |
| `Upside down` | (364.048, 74.6686, 121.5634, 62.6743), right of its box | turned by 180° |
| `Mirrored` | (100.7909, 168.68, 121.5634, 62.6743), right of its box | left and right exchanged |
| `Quarter turn` | (348.6572, 163.68, 60.6514, 125.3486), above its box | turned by 90° |
| `Cropped member` | (100.4, 270.5257, 30.4886, 31.3372) | columns 16–31, rows 4–19 |
| `Nested` | (70.4, 356.7028, 121.3028, 63.3429) | top and bottom exchanged |
| `Vector` | (303.0057, 356.7028, 121.5634, 63.3429) | two paths, filling the frame |
| `Tilted` | (92.4358, 464.4537, 121.5634, 62.6743), **not turned**; its box is | the part |
| `Half hidden` | nothing; its box is drawn | — |
| `Across the break` | (111.0514, 622.0228, 121.5635, 62.6743), cut at y 648.36, and on page 2 the same rectangle 594.36 pt higher | the part |

Excel's own export of this workbook has every one of them the same way round and in the same place in its
group, `Tilted` alone excepted: the display list has no operator that turns a raster by 30°
(`docs/ir-rfc/002-image-transform.md`). The sizes differ from those asked for on
Excel's screen by the printed grid, as `IMG/picture-crop` explains.

## Report

A conversion reports `F-IMG-picture` `approximated` once with one **W3023**, for `Tilted picture`, and
`skipped` once, for `Half hidden picture`; one **W4212** for the group the break cuts; and W5001 for the
font. It exits **1**. A diagnose adds what is drawn exactly: seven pictures, one SVG picture and eleven
groups.

## Excel verdict

**`opens`** — observed 2026-12-29 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20625**, recorded in [`spec/excel-verdicts.json`](../../../excel-verdicts.json).

## Assertions

- `tests/Rendlio.Engine.Tests/ImgGoldenTests` — `expected.ir.json` is the canonical IR of a product
  conversion of these bytes.
- `tests/Rendlio.Engine.Tests/GroupedPicturesConversionTests` — the colours each picture shows on the PNG
  pages, the payloads the PDF holds of them, and the limit on edited pixels.
- `tests/Rendlio.Engine.Tests/WorkbookInspectionTests` — both verbs report the pictures alike.
- `tests/Rendlio.Layout.Tests/DrawingLayerClassifyTests` — so do the layer and the diagnose, row for row.
- `tests/Rendlio.Layout.Tests/GroupedPictureTests` — twelve compositions of a group's placement and a
  member's, each held to the place and the way round Excel drew it.

# IMG/picture-crop

**Exercises:** FS-03 §14.1's crop arm (RE-1298) over markup **desktop Excel wrote**: an `a:srcRect`
drawn as `clipRect(frameRect)` + one `image` op over the rectangle §14.1's inverse recovers — larger
than the frame for an inset, smaller for an outset — inside each page's own clip; a crop beside a
construct layer 7 does not reproduce, still drawn; and a cropped picture straddling a manual row
break, cut by its page and by its own window on both pages.

**Registered under:** `F-IMG-picture` (FS-01 — "anchored JPEG/PNG picture (`xdr:pic`) drawn at its
FS-03 §14 frame"), beside `IMG/anchored-pictures`, which pins the rest of the picture arm over a
generated workbook.

## Provenance

This is a **desktop-Excel save**, and that is the point of it: an in-tree workbook is not Excel
evidence whatever it contains, and what the crop arm consumes is the markup Excel's own writer emits
for a crop. `tools/oracle-probe/fs03-picture-crop.ps1 -Verb author` drove Excel 16.0.20430 through
its object model — `PictureFormat.CropLeft/Top/Right/Bottom`, `Shape.Flip`, `Rows.PageBreak` — saved
the workbook to a neutral directory, so its `x15ac:absPath` names `C:\rendlio-oracle\FS-03-picture-crop\`
rather than a checkout, and copied it here. Nothing in this repository re-packs it: the bytes are
Excel's, deflate, `docProps/` and theme included, and like every desktop save in the tree they carry
the authoring identity in `docProps/core.xml`. Re-authoring is not idempotent — it moves this
README's hash, the golden's `sourceSha256`, the `spec/excel-verdicts.json` row and the four censuses
that count desktop saves — so it is done only to change what the fixture is.

`input.xlsx`: 11 773 bytes, SHA-256 `1f263ea2d2756ec34ba9f5a3270aa0e831b6f9f6c77e17c37945b7fab7fbf1f1`.
`xl/media/image1.png` is `quad.png` of the unpublished oracle-probe record FS-03-pictures
§2.1, byte for byte — 158 bytes, SHA-256 `27aa4901803bf54a8f2d490e464c87fc01fe99514ae9904234eda17ef764b20d`,
64 × 32 pixels in four quadrants (top-left `dc1e1e`, top-right `1ea01e`, bottom-left `1e3cdc`,
bottom-right `f0dc14`) with an 8 × 4 black notch in the top-left corner.

## The workbook

One sheet, `Crop`: `A1` holds the shared string `Cropped pictures`, the Normal font is Aptos Narrow
11, `sheetFormatPr defaultRowHeight="14.6"` — what Excel stores for that font on the 168-dpi display it
was authored on — and `rowBreaks` states one manual break, `brk id="19"`, so page 1 ends with row 19.
No column is sized, so every column takes FS-03 §2.3's default: **48 pt** in this engine. Five
pictures of the one part, each asked for at 120 × 60 pt before its crop:

| `cNvPr/@name` | asked of the object model | Excel's `a:srcRect` | other markup |
|---|---|---|---|
| `Control` | nothing | none | `a:stretch/a:fillRect`, empty |
| `Inset crop` | `Crop*` = 12 / 3 / 24 / 9 pt | `l="25000" t="12500" r="50000" b="37500"` | — |
| `Outset crop` | `CropLeft` = −12, `CropTop` = −6 | `l="-25000" t="-25000"` | — |
| `Flipped crop` | the inset crop, then a horizontal flip | `l="25000" t="12500" r="50000" b="37500"` | `a:xfrm flipH="1"` |
| `Straddling crop` | `CropLeft` = 12, `CropTop` = `CropBottom` = 3 | `l="25000" t="12500" b="12500"` | — |

Every crop falls on source pixels — 12 pt of the 48 pt original is 16 of 64 pixels — so the window
Excel's export re-encodes and the window §14.1's inverse recovers are the same pixels, and nothing
here depends on the snapping FS-03 **OPEN-60** records for crops that do not.

**The rectangles are this engine's grid, not Excel's screen.** Every anchor is a `twoCellAnchor`
whose offsets Excel took on its own grid at 168 dpi, where a default column is 51.43 pt; FS-03 §14
resolves the same cells and offsets on 48 pt columns, so each frame is a little narrower here than
Excel drew it — the control is 113.1428 × 60.1143 pt rather than 120 × 60. That difference is the
authoring display's: at 168 dpi Excel's default column is 120 device pixels, where FS-03 §2.3's model,
which is Excel's own at 96 dpi, gives 64 pixels — 48 pt. It is §2's grid and not the crop arm's
subject, which is the ratio between a frame and its whole raster, and the grid does not move that.

## Page 1

The printed rectangle is `A1:F21` — the frames reach column F and row 21 — so page 1's block is
`A1:F19`, 6 × 48 by 19 × 14.6 pt at the body's origin: the page clip `(50.4, 54, 288, 277.4)` around
every frame. Each cropped picture adds its own window inside it:

| picture | its window (the second `clipRect`) | the `image` op | why that rectangle |
|---|---|---|---|
| `Control` | — | (80.4, 94.0572, 113.1428, 60.1143) | the frame itself |
| `Inset crop` | (286.6857, 101.5857, 26.5714, 30.0571) | (260.1143, 94.0715, 106.2857, 60.1142) | 26.5714 / 0.25 wide from a quarter of that left of the window; 30.0571 / 0.5 tall from an eighth of that above |
| `Outset crop` | (50.4, 199.2572, 143.1428, 75.1714) | (79.0286, 214.2914, 114.5143, 60.1371) | 143.1428 / 1.25 wide from a quarter of that *right* of the window's edge, and the same down — the raster inside a frame larger than itself |
| `Flipped crop` | (286.6857, 221.8143, 26.5714, 30.0572) | (260.1143, 214.3, 106.2857, 60.1143) | the inset's arithmetic; the flip is not drawn |
| `Straddling crop` | (193.5428, 313.8429, 83.1429, 45.0857) | (165.8285, 306.3286, 110.8572, 60.1142) | 83.1429 / 0.75 wide, 45.0857 / 0.75 tall; cut by the page clip at y 331.4 |

## Page 2

Rows 20 and 21: the block is `(50.4, 54, 288, 29.2)`, and `Straddling crop` is drawn again with the
**same sheet-relative rectangles**, both moved up by page 2's slice origin — window
(193.5428, 36.4429, 83.1429, 45.0857), image (165.8285, 28.9286, 110.8572, 60.1142) — so page 1 shows
the window's top 17.56 pt (source rows 4 to 13, red and green) and page 2 the rest. Six `image` ops
in all over one `images[]` entry: one part is one entry however many pictures crop it.

## Excel verdict

**`opens`** — observed by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20430**, recorded as this fixture's row in [`spec/excel-verdicts.json`](../../excel-verdicts.json).
Beyond the load, Excel's own PDF export of these bytes was read
(the unpublished oracle-probe record FS-03-picture-crop §2): the inset
crop as a 16 × 16 re-encoded window over its frame, the outset as the whole 64 × 32 raster inside a
frame larger than itself, the flipped crop as the inset's own window under a mirrored matrix, and the
straddling crop as a 48 × 24 window on both pages under a clip ending, then starting, at the break.

## Report

A deterministic conversion writes, for the pictures:

| entry | count | locations |
|---|---|---|
| `F-IMG-picture` `approximated` | 1 | `(Crop, E12, "Flipped crop")` |
| **W3023** (info) | 1 | `Picture 'Flipped crop': a:xfrm/@flipH not applied; the picture is drawn stretched to its anchor rectangle (FS-03 §14.1)` |
| **W4212** (info) | 1 | `Crop` — one frame cut by a page break |

and exit **1** — W5001's font substitution sits beside it. No crop is
named anywhere: three of the four are `rendered`, which FS-09 §3 drops from a conversion's report,
and the fourth is drawn and loses only its flip. A diagnose adds `F-IMG-picture` `rendered` count
**4** and raises no W4212, a fact about a pagination.

## Assertions

- `tests/Rendlio.Engine.Tests/ImgGoldenTests` — `expected.ir.json` is the canonical IR of a product
  conversion of the committed bytes, is its own canonical form, and validates (FS-08 §6, §7).
- `tests/Rendlio.Engine.Tests/PictureCropConversionTests` — the report above; one image XObject drawn
  by six `Do`s, each cropped one under two clips — its page's, then its own window — and placed over
  the rectangle the inverse recovers, operand for operand with the golden; each crop Excel wrote
  reaching the golden as §14.1's inverse, ratio by ratio; the 150 dpi PNG pages showing, inside every
  window, the source pixels the inverse puts there and paper between each window and its raster; two
  conversions writing the same PDF and the same PNG bytes; and these bytes with two `a:srcRect`s
  rewritten in the test — `Control` keeping 2 % of the source's width, `Outset crop` 2 % of its
  height — so that the first keeps 1.28 source columns and is drawn, and the second 0.64 of a row and
  is `skipped` by both verbs, nothing drawn in its frame.
- `tests/Rendlio.Layout.Tests/DrawingLayerClassifyTests` — the diagnose grade over this workbook
  agrees with layer 7's, row for row.
- `tests/Rendlio.Layout.Tests/Fs03PictureCropProbeTests` — the probe record pins these bytes.
- Four censuses count it as a desktop save: `Fs06Open2ProbeEvidenceTests`,
  `WorkbookProbeReaderTests` (the tree's first save from a second Excel build),
  `CommittedWorkbookCompressionTests` and FS-13 OPEN-26's prose.

## Expectation at this milestone

**The golden moves when the flip is drawn**, and only then: `Flipped crop` would gain the transform
IR-RFC-002 proposes, and its `approximated` entry and W3023 would go. If FS-03 OPEN-60 ever decides
that layer 7 snaps a crop's window to source pixels, nothing here moves — every crop is aligned.

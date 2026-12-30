# IMG/picture-crop

**Exercises:** FS-03 §14.1's crop over markup **desktop Excel wrote**: an `a:srcRect` drawn as a
payload that holds the window's pixels and no other, over the part of the frame it covers — all of it
for an inset, less for an outset — inside each page's own clip; a mirror beside a crop; and a cropped
picture straddling a manual row break.

**Registered under:** `F-IMG-picture` (FS-01 — "anchored JPEG/PNG picture (`xdr:pic`) drawn at its
FS-03 §14 frame"), beside `IMG/anchored-pictures`, which pins the rest of the picture arm over a
generated workbook.

## Provenance

This is a **desktop-Excel save**, and that is the point of it: an in-tree workbook is not Excel
evidence whatever it contains, and what the crop arm consumes is the markup Excel's own writer emits
for a crop. `tools/oracle-probe/fs03-picture-crop.ps1 -Verb author` drove Excel 16.0.20430 through
its object model — `PictureFormat.CropLeft/Top/Right/Bottom`, `Shape.Flip`, `Rows.PageBreak` — saved
the workbook and copied it here. Excel stamps the user's name and the folder of the save into
a workbook; on 2026-12-29 the driver's `Clear-Identity` put `Rendlio` in the place of the names and
emptied the folder, so `docProps/core.xml` and `xl/workbook.xml` differ from Excel's in those values and
every other part is Excel's. Re-authoring is not idempotent — it moves this
README's hash, the golden's `sourceSha256`, the `spec/excel-verdicts.json` row and the four censuses
that count desktop saves — so it is done only to change what the fixture is.

`input.xlsx`: 9 425 bytes, SHA-256 `b208a305f960161fcf206b1185d5cb58f26e8572b12f748c6e92c6f97802bcf8`.
`xl/media/image1.png` is `quad.png` of the unpublished oracle-probe record FS-03-pictures
§2.1, byte for byte — 158 bytes, SHA-256 `27aa4901803bf54a8f2d490e464c87fc01fe99514ae9904234eda17ef764b20d`,
64 × 32 pixels in four quadrants (top-left `dc1e1e`, top-right `1ea01e`, bottom-left `1e3cdc`,
bottom-right `f0dc14`) with an 8 × 4 black notch in the top-left corner.

## The workbook

One sheet, `Crop`: `A1` holds the shared string `Cropped pictures`, the Normal font is Aptos Narrow
11, `sheetFormatPr defaultRowHeight="14.6"` — what Excel stores for that font on the 168-dpi display it
was authored on — and `rowBreaks` states one manual break, `brk id="19"`, so page 1 ends with row 19.
No column is sized, so every column takes FS-03 §2.3's default: **52.08 pt** on paper. Five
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
here depends on how §14.1 rounds a window that does not.

**The rectangles are the printed grid, not Excel's screen.** Every anchor is a `twoCellAnchor` whose
offsets Excel took on its screen at 168 dpi, where a default column is 120 pixels, 51.43 pt; FS-03 §14
resolves the same cells and offsets on the columns and rows that are printed, 52.08 pt wide and
15.24 pt high, so each frame is a little larger here than it was asked for — the control is
121.3028 × 62.6743 pt rather than 120 × 60. It is §2's and §3's grid and not the crop arm's subject,
which is the ratio between a frame and its whole raster, and the grid does not move that.

## Page 1

The printed rectangle is `A1:F21` — the frames reach column F and row 21 — so page 1's block is
`A1:F19`, 6 × 52.08 by 19 × 15.24 pt at the body's origin: the page clip `(50.4, 54, 312.48, 289.56)`
around every frame. Each picture is one `image` op inside it:

| picture | the `image` op | its payload |
|---|---|---|
| `Control` | (80.4, 95.3372, 121.3028, 62.6743) | the part itself: 64 × 32 |
| `Inset crop` | (303.0057, 103.5057, 30.6514, 31.3371) | columns 16–31, rows 4–19: 16 × 16 |
| `Outset crop` | (80.6606, 220.8194, 121.0423, 63.2091) | the part itself, inside a frame a quarter wider and higher than it: 151.3029 / 1.25 wide from a quarter of that right of the frame's edge, and the same down |
| `Flipped crop` | (303.0057, 228.8543, 30.6514, 31.3372) | the inset's sixteen columns, left and right exchanged |
| `Straddling crop` | (201.7028, 324.7229, 91.3029, 47.0057) | columns 16–63, rows 4–27: 48 × 24; cut by the page clip at y 343.56 |

## Page 2

Rows 20 and 21: the block is `(50.4, 54, 312.48, 30.48)`, and `Straddling crop` is drawn again with the
**same sheet-relative rectangle**, moved up by page 2's slice origin to y 35.1629 — so page 1 shows
its top 18.84 pt (source rows 4 to 13, red and green) and page 2 the rest. Six `image` ops in all over
four `images[]` entries: the part, and one payload for each of the three edits.

## Excel verdict

**`opens`** — observed 2026-12-29 by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20625**, recorded as this fixture's row in [`spec/excel-verdicts.json`](../../excel-verdicts.json).
Beyond the load, Excel's own PDF export of this workbook was read, on 16.0.20430
(the unpublished oracle-probe record FS-03-picture-crop §2): the inset
crop as a 16 × 16 re-encoded window over its frame, the outset as the whole 64 × 32 raster inside a
frame larger than itself, the flipped crop as the inset's own window under a mirrored matrix, and the
straddling crop as a 48 × 24 window on both pages under a clip ending, then starting, at the break.

## Report

A conversion says nothing about any of the five pictures: every one is `rendered`, which FS-09 §3
drops from its report. It adds one **W4212** (info), a frame cut by a page break, and exits **1** for
W5001's font substitution. A diagnose grades `F-IMG-picture` `rendered` count **5** and raises no
W4212, a fact about a pagination.

## Assertions

- `tests/Rendlio.Engine.Tests/ImgGoldenTests` — `expected.ir.json` is the canonical IR of a product
  conversion of the committed bytes, is its own canonical form, and validates (FS-08 §6, §7).
- `tests/Rendlio.Engine.Tests/PictureCropConversionTests` — the report above; the PDF's image
  XObjects, which hold each window and no pixel outside it; the 150 dpi PNG pages showing, inside every
  picture, the source pixels its crop and its mirror put there, and paper around the outset; two
  conversions writing the same bytes; and two `a:srcRect`s rewritten in the test, one keeping 1.28
  source columns and drawn, one keeping 0.64 of a row and `skipped` by both verbs.
- `tests/Rendlio.Layout.Tests/DrawingLayerClassifyTests` — the diagnose grade over this workbook
  agrees with layer 7's, row for row.
- Four places name it as a desktop save: `Fs06Open2ProbeEvidenceTests`,
  `WorkbookProbeReaderTests` (the tree's first save from a second Excel build),
  `CommittedWorkbookCompressionTests` and FS-13 OPEN-26.

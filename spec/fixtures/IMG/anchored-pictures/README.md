# IMG/anchored-pictures

**Exercises:** FS-03 §14.1's layer-7 picture arm (RE-1248) — an anchored JPEG or PNG drawn from
`WorkbookModel.Media` as one `image` op over FS-03 §14's `frameRect`, on every page that rectangle
reaches, inside that page's own clip; FS-08 §3's `images[]` filled in order of first use, one entry
per media part; and every disposition §14.1 gives a picture, each reported at the moment of
decision (FS-09).

**Registered under:** `F-IMG-picture` (FS-01 — "anchored JPEG/PNG picture (`xdr:pic`) drawn at its
FS-03 §14 frame"), beside `IMG/anchored-picture-png-jpeg` and `IMG/dangling-blip`. This is the
directory that pins the *drawing*: its golden is the IR a product conversion writes, which is the
only run whose media table holds the pictures' bytes (FS-01's Fixtures preamble).

## Intent

One workbook, two sheets, and the whole of §14.1's picture arm between them:

| what | where | why it is here |
|---|---|---|
| all three of §14's anchor kinds | sheet 1 | `oneCellAnchor`, `twoCellAnchor` and `absoluteAnchor` each resolve to a rectangle on the stated grid, and each is drawn there |
| one part embedded by three pictures | sheet 1 | FS-08 §3: `images[]` holds the part once and the page names it three times |
| a transparent pixel over a filled cell | sheet 1 | FS-07 §6 row 4's alpha arriving on a page from a workbook: the fill shows through |
| `cNvPr/@hidden` and `clientData/@fPrintsWithSheet="0"` | sheet 1 | §14.1's two faithful absences: drawn by nothing, `skipped` |
| a 30° `a:xfrm/@rot` | sheet 1 | §14.2: the picture's pixels turned about the middle of its frame (RE-1945), `rendered` |
| an `a:srcRect` | sheet 1 | §14.1's crop, drawn (RE-1298), `rendered`; a quarter off a source two pixels wide leaves 1.5, which §14.1 rounds to both |
| a picture across a manual row break | sheet 2 | §14.1's "whole frame under a per-page clip": the same rectangle on two pages, cut twice |

## The grid is stated, not measured

Both sheets state what [`LAY/drawing-extent`](../../LAY/drawing-extent/README.md) states: `cols` 1–40
at `width="10.7109375"`, which Excel prints **60.36 pt** wide with Calibri 11 as the grid font (FS-03 §2.2),
and `sheetFormatPr defaultRowHeight="20" customHeight="1"`, so every row is printed **19.92 pt** high (§3.1)
and §3.2 may not grow one. So `colX(n) = (n − 1) × 60.36` and `rowY(n) = (n − 1) × 19.92`, and every number
below is arithmetic. A two-cell anchor follows the printed cells; a stated `ext` or `pos` keeps its size.

The page is US Letter portrait (612 × 792 pt) with §5.4's Normal margins — the workbook states no
`pageMargins` — so the printable body is `x ∈ [50.4, 561.6]`, `y ∈ [54, 738]` and §6.5 places each
page's content block at **(50.4, 54)**.

## Sheet 1, `Pictures`

`A1` holds the inline string `Pictures`; `B2:C3` carry cell format 1, a solid `FFFF00` fill, and no
value. `xl/drawings/drawing1.xml` anchors seven pictures, in this document order:

| # | `cNvPr/@name` | anchor | markup | `frameRect` (pt) | cells | part | disposition |
|---|---|---|---|---|---|---|---|
| a | `Alpha PNG` | `oneCellAnchor` | from `col=1 row=1`, `ext 1428750 × 508000` | (60.36, 19.92, 112.5, 40) | `B2:C3` | `image1.png` | drawn |
| b | `Grey JPEG` | `twoCellAnchor` | `col=4 row=1` → `col=6 row=3`, offsets 0 | (241.44, 19.92, 120.72, 39.84) | `E2:F3` | `image2.jpeg` | drawn |
| c | `Alpha PNG again` | `absoluteAnchor` | `pos 0, 1270000`, `ext 1428750 × 508000` | (0, 100, 112.5, 40) | `A6:B7` | `image1.png` | drawn |
| d | `Hidden picture` | `twoCellAnchor` | `col=2 row=5` → `col=4 row=7`, `cNvPr/@hidden="1"` | (120.72, 99.6, 120.72, 39.84) | `C6:D7` | `image1.png` | **not drawn**, `skipped` |
| e | `Unprinted picture` | `twoCellAnchor` | `col=4 row=5` → `col=6 row=7`, `clientData/@fPrintsWithSheet="0"` | (241.44, 99.6, 120.72, 39.84) | `E6:F7` | `image1.png` | **not drawn**, `skipped` |
| f | `Turned JPEG` | `twoCellAnchor` | `col=0 row=9` → `col=2 row=11`, `a:xfrm rot="1800000"` | (0, 179.28, 120.72, 39.84) | `A10:B11` | `image2.jpeg` | drawn turned (RE-1945) |
| g | `Cropped PNG` | `twoCellAnchor` | `col=3 row=9` → `col=5 row=11`, `a:srcRect l="25000"` | (181.08, 179.28, 120.72, 39.84) | `D10:E11` | `image1.png` | drawn cropped (RE-1298) |

`xdr:col`/`xdr:row` are 0-based in the markup and 1-based in the model; a `twoCellAnchor` whose
`xdr:to` states offset 0 stops where that column and row begin. Each picture's own `xdr:spPr/a:xfrm`
states the box the anchor has on screen, as Excel's writer
leaves it; §14 reads the anchor and never that box.

**The printed rectangle is `A1:G13`.** FS-03 §4.2's union of `A1`, the filled `B2:C3` and every
non-hidden frame's cells, the one it ends at among them: column G is where frames b and e end, and row 13
is where the corners of the turned frame f reach; the hidden frame extends nothing (**OPEN-50**, measured) and the
unprinted one sits inside the union either way, so the answer does not turn on whether
`@fPrintsWithSheet` reaches §4.2(e). Seven columns (422.52 pt) and thirteen rows (258.96 pt) are one page.

**Page 1.** Each drawn frame's page rectangle is `(50.4 + x, 54 + y, w, h)` at scale 1, and each sits
in a `save`/`clipRect`/`restore` of its own whose rectangle is the page's content block ∩ the body —
`(50.4, 54, 422.52, 258.96)` for all five, because the block is the same for every frame of one region and
never the frame's own rectangle (FS-03 §12 item 7):

| # | `image` op | `imageId` | why that id |
|---|---|---|---|
| a | (110.76, 73.92, 112.5, 40) | 0 | the first op of the document names `image1.png` |
| b | (291.84, 73.92, 120.72, 39.84) | 1 | the second names `image2.jpeg` |
| c | (50.4, 154, 112.5, 40) | 0 | `image1.png` again: one entry, a second op |
| f | (48.5267, 205.7688, 124.6263, 94.9702) | 2 | `image2.jpeg` turned: a payload of its own, with the paper showing through at its corners |
| g | (231.48, 233.28, 120.72, 39.84) | 0 | `image1.png` a third time |

The cropped picture (g) states a quarter off the left of a source two pixels wide. FS-03 §14.1 keeps
whole pixels, as Excel's export does: 1.5 columns round to two, which is the whole source, so the op
names the part itself and draws it over the frame. `IMG/picture-crop` is where a crop cuts.

The turned picture (f) lies about the middle of its frame, (110.76, 253.2): 30° make a box of 124.47 × 94.86 pt
out of 120.72 × 39.84, and its op is the whole pixels of that box at 225 on an inch, one more on each side for the
smooth edge. Its left corner stands out over the block and is cut by the clip, as on Excel's page.

Five ops, three entries. The RGBA picture (a) sits over the four yellow cells, whose `fillRect`s layer 3
draws before layer 7, and its top-right pixel is transparent — so the top-right quarter of its frame
(`C2`) shows the yellow through it.

## Sheet 2, `Break`

`A1` holds the inline string `Break`, and `rowBreaks` states one manual break, `brk id="10" man="1"`
— FS-03 §6.2's "last row of page 1 is row 10". `xl/drawings/drawing2.xml` anchors one picture,
`Split PNG`: `twoCellAnchor` from `col=1 row=8` to `col=3 row=12`, so `frameRect` is
**(60.36, 159.36, 120.72, 79.68)**, cells `B9:C12` — rows 9 and 10 above the break, 11 and 12 below it. The
printed rectangle is `A1:D13` (241.44 × 258.96 pt), the cell the frame ends at among it, cut by the break into two pages.

| page | slice | content block ∩ body (the clip) | `image` op | what the clip leaves |
|---|---|---|---|---|
| 2 | `A1:D10` | (50.4, 54, 241.44, 199.2) | (110.76, **213.36**, 120.72, 79.68), `imageId` 3 | the top half, sheet y 159.36–199.2 |
| 3 | `A11:D13` | (50.4, 54, 241.44, 59.76) | (110.76, **14.16**, 120.72, 79.68), `imageId` 3 | the bottom half, sheet y 199.2–239.04 |

The two ops carry the **same rectangle relative to the sheet** — page 3's slice starts at sheet
y 199.2, so the frame's y 159.36 lands at `54 + (159.36 − 199.2) = 14.16` — and two clips; neither is rescaled to
the part its page shows. `image3.png`'s top row is red and its bottom row blue, and the break falls
exactly between them, so a renderer that split the picture into two sub-images, or rescaled it to
each page's part, is visibly wrong. `image3.png` is first used on page 2, so it is entry 3. FS-19
§10.1's **W4212** (info) records the one frame the break cuts, once for the sheet.

## The images — every byte hand-written

Generated by `tests/Rendlio.Ooxml.Tests/ImageFixtures.cs` (`AnchoredPicturesPackage`), packed
**stored** with every entry dated 1980-01-01, so the committed bytes are a pure function of that file
(FS-00 §3 R4). No encoder runs, for the reason [`IMG/raster-transcode`](../raster-transcode/README.md)
gives.

- **`xl/media/image1.png`** — 86 bytes, `AlphaPng()`: the signature; `IHDR` 2 × 2, bit depth 8,
  colour type **6** (truecolour with alpha); one `IDAT` holding a zlib stream of one **stored**
  deflate block over two scanlines, each a filter byte 0 and two RGBA quadruples —
  `FF 00 00 FF | 00 00 00 00` (opaque red, then fully transparent black) and
  `00 00 FF FF | 00 FF 00 FF` (opaque blue, opaque green); `IEND`. The chunk framing and the
  CRC-32/Adler-32 are `LayoutFixtures.Png(uint, uint, byte, byte[])`'s. SHA-256
  `a66289678879185a57f7dfb3ba109e179b6ec4055336b1d9b616b2e59327c566`.
- **`xl/media/image2.jpeg`** — 331 bytes, the 8 × 8 grey baseline JPEG
  [`PDF/image-jpeg-passthrough`](../../PDF/image-jpeg-passthrough/README.md) carries as `images[0]`,
  byte for byte, whose README tables every segment: `SOI`, a JFIF `APP0`, Annex K's luminance `DQT`,
  `SOF0` 8 × 8 one component, Annex K's DC and AC `DHT`s, `SOS`, the one-byte scan `2B` (DC category 0
  then end-of-block) and `EOI`. Every coefficient is zero, so every sample is 128. SHA-256
  `75663559eeb24349d94f67ab236e5213b7fbf64a00e5e8a22b9a98bf84dbc503`; `AnchoredPicturesFixtureTests`
  holds it equal to that fixture's payload.
- **`xl/media/image3.png`** — 82 bytes, `LayoutFixtures.Png()`, shared with
  [`IMG/anchored-picture-png-jpeg`](../anchored-picture-png-jpeg/README.md) and `LAY/background-image`:
  2 × 2 truecolour, top row `FF0000`, bottom row `0000FF`. SHA-256
  `f41d16af12631c91bf16091d4ed0ebcd9dab7331836a79e77a7d0eb938618276`.

The package holds `[Content_Types].xml` (a `Default` per media extension), `_rels/.rels`,
`xl/workbook.xml` and its relationships, `xl/styles.xml` (one Calibri 11 font, the two fills Excel's
writer always emits and the yellow one, cell formats 0 and 1), the two worksheets and their
relationships, the two drawings and theirs, and the three media parts. There is deliberately **no
theme part** — nothing names a theme colour, and `spec/fixtures/README.md` §3 records why the tree
avoids hand-written themes.

## Excel verdict

**`opens`** — observed by a `tools/fixture-verdicts -- probe` run against desktop Excel
**16.0.20430**, recorded as this fixture's row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json):
two sheets, two drawings, three anchor kinds, a hidden, an unprinted, a turned and a cropped picture,
an RGBA PNG embedded three times and a manual row break are exactly the shapes a repair would
rewrite, and the package loaded with no repair prompt. That is a load observation and nothing more:
no rectangle here comes from Excel — every one is FS-03 §14's arithmetic over the stated grid, and the
dispositions are FS-03 §14.1's measured rules (the unpublished oracle-probe record FS-03-pictures).
Excel's own export of these bytes, made on 2026-12-31 with 16.0.20625, has the same pictures at the same places on the
same three pages, the turned one turned the same way and cut at the same edge.

## Report

A conversion — deterministic — writes, for the pictures:

| entry | count | locations |
|---|---|---|
| `F-IMG-picture` `skipped` | 2 | `(Pictures, C6, "Hidden picture")`, `(Pictures, E6, "Unprinted picture")` |
| **W4212** (info) | 1 | `Break` — one frame cut by a page break |

and exit **0** (W5002's metric substitution, an `info`, sits beside them). A diagnose writes the same two picture
rows, and adds `F-IMG-picture`
`rendered` count **6** — `Alpha PNG`, `Grey JPEG`, `Alpha PNG again` (no `ref`: an absolute anchor
names no cell), `Turned JPEG`, `Cropped PNG` and `Split PNG` — which FS-09 §3 drops from a conversion's report; it
raises no W4212, a fact about a pagination. No `F-IMG-transcode`, `F-IMG-metafile` or W41xx: every part is a
pass-through payload.

## Assertions

- `tests/Rendlio.Engine.Tests/ImgGoldenTests` — `expected.ir.json` is the canonical IR of a product
  conversion of the committed bytes, is its own canonical form, and validates (FS-08 §6, §7).
- `tests/Rendlio.Engine.Tests/AnchoredPicturesConversionTests` — through `ConversionEngine.Convert`:
  the report above; the four image XObjects and seven `Do` operators, under the PDF and the
  PDF/A-2b profile alike; the 150 dpi PNG pages' colours at the device pixels the rectangles above
  put them at; two runs byte-identical, PDF, PDF/A-2b and PNG; the same bytes under `de-DE` and
  `tr-TR`; and, converted with `--sheets Break`, `image3.png` as the one `images[]` entry, id 0.
- `tests/Rendlio.Ooxml.Tests/AnchoredPicturesFixtureTests` — the committed bytes are the generator's
  under any culture, every part is where this README says, the JPEG is `PDF/image-jpeg-passthrough`'s,
  and the reader puts §14.1's facts on the frames: the turn on `Turned JPEG`, the crop on
  `Cropped PNG`, nothing on the five ordinary pictures.
- `tests/Rendlio.Layout.Tests/DrawingLayerClassifyTests` — the diagnose grade over this workbook
  agrees with layer 7's, row for row.

## Expectation at this milestone

Everything here is drawn: the crop since **RE-1298**, as the whole-pixel window over the frame since **RE-1887**, and the
turn since **RE-1945**. An IR transform (IR-RFC-002, proposed) would let `Turned JPEG`'s op name the part itself in place of a
payload of its own; the page would not move. `IMG/picture-crop` is the crop arm's own fixture, over markup desktop Excel
wrote, and `IMG/picture-looks` the one of cuts, frames and effects.

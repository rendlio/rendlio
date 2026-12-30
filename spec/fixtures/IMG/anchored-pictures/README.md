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
| a 30° `a:xfrm/@rot` | sheet 1 | §14.1's documented fallback: drawn untransformed in the anchor rectangle, `approximated`, one **W3023** |
| an `a:srcRect` | sheet 1 | §14.1's crop, drawn (RE-1298): the whole source under a clip to the frame, `rendered` |
| a picture across a manual row break | sheet 2 | §14.1's "whole frame under a per-page clip": the same rectangle on two pages, cut twice |

## The grid is stated, not measured

Both sheets state what [`LAY/drawing-extent`](../../LAY/drawing-extent/README.md) states: `cols` 1–40
at `width="10.7109375"` — 75 px under the Calibri 11 Normal font's MDW of 7 px, so **56.25 pt
exactly** (FS-03 §2.2) — and `sheetFormatPr defaultRowHeight="20" customHeight="1"`, so every row is
**20 pt** and §3.2 may not grow one. So `colX(n) = (n − 1) × 56.25` and `rowY(n) = (n − 1) × 20`, and
every number below is arithmetic. In EMU a column is 714 375 and a row 254 000.

The page is US Letter portrait (612 × 792 pt) with §5.4's Normal margins — the workbook states no
`pageMargins` — so the printable body is `x ∈ [50.4, 561.6]`, `y ∈ [54, 738]` and §6.5 places each
page's content block at **(50.4, 54)**.

## Sheet 1, `Pictures`

`A1` holds the inline string `Pictures`; `B2:C3` carry cell format 1, a solid `FFFF00` fill, and no
value. `xl/drawings/drawing1.xml` anchors seven pictures, in this document order:

| # | `cNvPr/@name` | anchor | markup | `frameRect` (pt) | cells | part | disposition |
|---|---|---|---|---|---|---|---|
| a | `Alpha PNG` | `oneCellAnchor` | from `col=1 row=1`, `ext 1428750 × 508000` | (56.25, 20, 112.5, 40) | `B2:C3` | `image1.png` | drawn |
| b | `Grey JPEG` | `twoCellAnchor` | `col=4 row=1` → `col=6 row=3`, offsets 0 | (225, 20, 112.5, 40) | `E2:F3` | `image2.jpeg` | drawn |
| c | `Alpha PNG again` | `absoluteAnchor` | `pos 0, 1270000`, `ext 1428750 × 508000` | (0, 100, 112.5, 40) | `A6:B7` | `image1.png` | drawn |
| d | `Hidden picture` | `twoCellAnchor` | `col=2 row=5` → `col=4 row=7`, `cNvPr/@hidden="1"` | (112.5, 100, 112.5, 40) | `C6:D7` | `image1.png` | **not drawn**, `skipped` |
| e | `Unprinted picture` | `twoCellAnchor` | `col=4 row=5` → `col=6 row=7`, `clientData/@fPrintsWithSheet="0"` | (225, 100, 112.5, 40) | `E6:F7` | `image1.png` | **not drawn**, `skipped` |
| f | `Turned JPEG` | `twoCellAnchor` | `col=0 row=9` → `col=2 row=11`, `a:xfrm rot="1800000"` | (0, 180, 112.5, 40) | `A10:B11` | `image2.jpeg` | drawn unturned, `approximated` |
| g | `Cropped PNG` | `twoCellAnchor` | `col=3 row=9` → `col=5 row=11`, `a:srcRect l="25000"` | (168.75, 180, 112.5, 40) | `D10:E11` | `image1.png` | drawn cropped (RE-1298) |

`xdr:col`/`xdr:row` are 0-based in the markup and 1-based in the model; a `twoCellAnchor` whose
`xdr:to` states offset 0 stops where that column and row begin (FS-03 **OPEN-49**'s half-open
reading). Each picture's own `xdr:spPr/a:xfrm` agrees with its anchor in sheet EMU, as Excel's writer
leaves it; §14 reads the anchor and never that box.

**The printed rectangle is `A1:F11`.** FS-03 §4.2's union of `A1`, the filled `B2:C3` and every
non-hidden frame's cells; the hidden frame extends nothing (**OPEN-50**, measured) and the
unprinted one sits inside the union either way, so the answer does not turn on whether
`@fPrintsWithSheet` reaches §4.2(e). Six columns (337.5 pt) and eleven rows (220 pt) are one page.

**Page 1.** Each drawn frame's page rectangle is `(50.4 + x, 54 + y, w, h)` at scale 1, and each sits
in a `save`/`clipRect`/`restore` of its own whose rectangle is the page's content block ∩ the body —
`(50.4, 54, 337.5, 220)` for all five, because the block is the same for every frame of one region and
never the frame's own rectangle (FS-03 §12 item 7):

| # | `image` op | `imageId` | why that id |
|---|---|---|---|
| a | (106.65, 74, 112.5, 40) | 0 | the first op of the document names `image1.png` |
| b | (275.4, 74, 112.5, 40) | 1 | the second names `image2.jpeg` |
| c | (50.4, 154, 112.5, 40) | 0 | `image1.png` again: one entry, a second op |
| f | (50.4, 234, 112.5, 40) | 1 | `image2.jpeg` again |
| g | (181.65, 234, 150, 40) | 0 | `image1.png` a third time |

The cropped picture (g) carries a second `clipRect` inside its wrapper — its own frame,
`(219.15, 234, 112.5, 40)` — and its op is the whole source over the rectangle FS-03 §14.1's inverse
recovers (RE-1298): `112.5 / (1 − 0.25) = 150` pt wide, starting a quarter of that, 37.5 pt, left of
the frame — `(168.75 − 37.5, 180, 150, 40)` in sheet points. So the frame opens at the centre of the
source's left column: red over blue at its left edge, the transparent pixel and green beyond, and the
quarter of the source left of the frame cut away by the clip.

Five ops, two entries. The RGBA picture (a) sits over the four yellow cells, whose `fillRect`s layer 3
draws before layer 7, and its top-right pixel is transparent — so the top-right quarter of its frame
(`C2`) shows the yellow through it.

## Sheet 2, `Break`

`A1` holds the inline string `Break`, and `rowBreaks` states one manual break, `brk id="10" man="1"`
— FS-03 §6.2's "last row of page 1 is row 10". `xl/drawings/drawing2.xml` anchors one picture,
`Split PNG`: `twoCellAnchor` from `col=1 row=8` to `col=3 row=12`, so `frameRect` is
**(56.25, 160, 112.5, 80)**, cells `B9:C12` — rows 9 and 10 above the break, 11 and 12 below it. The
printed rectangle is `A1:C12` (168.75 × 240 pt), cut by the break into two pages.

| page | slice | content block ∩ body (the clip) | `image` op | what the clip leaves |
|---|---|---|---|---|
| 2 | `A1:C10` | (50.4, 54, 168.75, 200) | (106.65, **214**, 112.5, 80), `imageId` 2 | the top half, sheet y 160–200 |
| 3 | `A11:C12` | (50.4, 54, 168.75, 40) | (106.65, **14**, 112.5, 80), `imageId` 2 | the bottom half, sheet y 200–240 |

The two ops carry the **same rectangle relative to the sheet** — page 3's slice starts at sheet
y 200, so the frame's y 160 lands at `54 + (160 − 200) = 14` — and two clips; neither is rescaled to
the part its page shows. `image3.png`'s top row is red and its bottom row blue, and the break falls
exactly between them, so a renderer that split the picture into two sub-images, or rescaled it to
each page's part, is visibly wrong. `image3.png` is first used on page 2, so it is entry 2. FS-19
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
No oracle export of *this* workbook is claimed.

## Report

A conversion — deterministic — writes, for the pictures:

| entry | count | locations |
|---|---|---|
| `F-IMG-picture` `approximated` | 1 | `(Pictures, A10, "Turned JPEG")` |
| `F-IMG-picture` `skipped` | 2 | `(Pictures, C6, "Hidden picture")`, `(Pictures, E6, "Unprinted picture")` |
| **W3023** (info) | 1 | `Picture 'Turned JPEG': a:xfrm/@rot (30°) not applied; the picture is drawn stretched to its anchor rectangle (FS-03 §14.1)` |
| **W4212** (info) | 1 | `Break` — one frame cut by a page break |

and exit **1** (the one `approximated`; W5002's metric substitution sits beside it). A diagnose writes the same three picture rows and the one W3023, and adds `F-IMG-picture`
`rendered` count **5** — `Alpha PNG`, `Grey JPEG`, `Alpha PNG again` (no `ref`: an absolute anchor
names no cell), `Cropped PNG` and `Split PNG` — which FS-09 §3 drops from a conversion's report; it
raises no W4212, a fact about a pagination. No `F-IMG-transcode`, `F-IMG-metafile` or W41xx: every part is a
pass-through payload.

## Assertions

- `tests/Rendlio.Engine.Tests/ImgGoldenTests` — `expected.ir.json` is the canonical IR of a product
  conversion of the committed bytes, is its own canonical form, and validates (FS-08 §6, §7).
- `tests/Rendlio.Engine.Tests/AnchoredPicturesConversionTests` — through `ConversionEngine.Convert`:
  the report above; the three image XObjects and seven `Do` operators, under the PDF and the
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

**The golden moves when §14.1's last fallback here is retired**, and only then. The crop moved it
once already: **RE-1298** made it faithful, and `Cropped PNG` gained the clip and the op over
`(168.75 − 0.25 × 150, 180, 150, 40)` in sheet points that this README used to predict, and lost its
`approximated` entry and W3023. The rotation needs an IR transform (IR-RFC-002, proposed), and when
one exists `Turned JPEG`'s op gains it. Nothing else here waits on anything. `IMG/picture-crop` is the
crop arm's own fixture, over markup desktop Excel wrote.

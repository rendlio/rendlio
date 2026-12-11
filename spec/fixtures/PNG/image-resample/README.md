# PNG/image-resample

**Exercises:** FS-07 §11's `Image` row — the payload decoded once per `imageId`, filtered onto the
whole device pixels its rectangle covers by this front's own Mitchell–Netravali resampler, then
blitted there 1:1 — and FS-07 §8's cross-platform byte identity for an image-bearing page.
**Feature:** `F-PDF-images`. Its registry row lists this directory.
**Owning FS sections:** FS-07 §11 (the row, the resampler and the device rect), §6 (the raster
fallback and the CMYK-JPEG asymmetry), §10.1–§10.3 (the pixel formula, the surface and the encode).

## Intent

Two pages, three payloads, three resolutions. Each of the five things below is a way an
implementation can be wrong while still drawing something that looks like a picture, and each of
them moves at least one pixel of one page.

| # | The reading this fixture excludes | What it would look like |
|---|---|---|
| 1 | a transparent pixel's own colour is averaged into its neighbours | a dark halo around the transparent quadrant — the classic straight-alpha cut-out artefact |
| 2 | a null alpha plane is an absent channel rather than opaque | the gradient payload drawn as a hole in the page |
| 3 | the image is drawn at its rectangle's *unrounded* position and Skia samples it | the page's bytes differ between two machines, and nothing local says why |
| 4 | the kernel is applied at unit scale too | page 2 at 96 dpi soft at every block boundary, where the payload is exactly 1:1 |
| 5 | the same `imageId` is decoded once per op | the picture is right and the decode count is not — invisible in the pixels |

Reading 3 is the one this row exists for. §11 named `SKSamplingOptions(SKCubicResampler.Mitchell)`
until RE-1232 and the kernel has not changed; what changed is that Skia's raster pipeline dispatches
its float sampling stages by CPU feature, which FS-00 §3 R4 does not admit for output bytes. The
pinned digests below are that argument turned into a measurement.

## The two pages, and why the split

Both pages are **96 × 72 pt** — 128 × 96 px at 96 dpi, 200 × 150 at 150, 400 × 300 at 300, all
exact — and every rectangle edge is a multiple of 12 pt, which lands on a whole device pixel at all
three (12 × dpi/72 is 16, 25 and 50). So nothing in this fixture depends on which way FS-07
OPEN-24's half-to-even snap fell.

**Page 1 is first-party end to end.** Both payloads are PNGs and go through
`src/Rendlio.Ir/PngDecoder.cs`; the filter is `src/Rendlio.Render.Png/MitchellResampler.cs`. Every
byte of that page is integer decoding and binary64 arithmetic over the committed file.

**Page 2's decode was Skia's until RE-1249 and is now first-party too, which is why this
fixture's digests did not move when it changed.** §11's `jpeg` branch was `SKCodec` while nothing
in this tree decoded a DCT stream; `src/Rendlio.Ir/JpegDecoder.cs` decodes one now, for FS-07 §6
row 2's four-component transcode and for this row. The payload below is a **single-component**
baseline frame — no chroma to reconstruct — and the two decoders produce the same bytes for it,
measured: `JpegDecoderDifferentialTests` asserts exact equality on this file specifically, which
is the reason a decoder swap left the cross-platform surface digests below untouched. Keeping the
JPEG on its own page is still diagnostic: a digest that moved on one platform says which half it
is in before anyone opens a debugger. And the payload is built so that this half is exact
(see "The JPEG" below).

### Page 1's ops

| # | op | rect (pt) | what it is for |
|---|---|---|---|
| 1 | `fillRect` `#ffffffff` | 0, 0, 96, 72 | FS-08 §5 layer 1's explicit page background |
| 2 | `fillRect` `#ffcc00ff` | 12, 12, 24, 24 | the backdrop the alpha payload composites over |
| 3 | `image` id 0 | 12, 12, 24, 24 | the 2 × 2 RGBA payload, upscaled |
| 4 | `image` id 1 | 48, 12, 24, 24 | the 4 × 4 opaque gradient, upscaled |
| 5 | `fillRect` `#ffcc00ff` | 12, 48, 24, 24 | the same backdrop again, so the repeat below is comparable |
| 6 | `image` id 0 | 12, 48, 24, 24 | payload 0 a second time, same size, 36 pt lower |

Ops 3 and 6 are the same payload at the same size, 36 pt apart — a whole number of device pixels at
each pinned resolution (48, 75, 150) — which is what makes "one decode, one picture" an exact
comparison rather than an approximate one.

### Page 2's ops

| # | op | rect (pt) | device size at 96 dpi | what it is for |
|---|---|---|---|---|
| 1 | `fillRect` `#ffffffff` | 0, 0, 96, 72 | — | the page background |
| 2 | `image` id 2 | 12, 12, 24, 24 | 32 × 32 px | **exactly 1:1** — the resampler's copy path |
| 3 | `image` id 2 | 48, 12, 12, 12 | 16 × 16 px | minification, same kernel, no mip chain |

Op 2 at 96 dpi is the identity case and nowhere else: at 150 dpi it is 50 × 50 and at 300 it is
100 × 100, so the three resolutions walk the copy path, an inexact-scale upscale and a wide upscale
in turn.

## The payloads, byte for byte

Every PNG here is written with a **single stored (uncompressed) deflate block** — zlib header
`78 01`, `BFINAL|BTYPE=00` as `01`, `LEN`/`~LEN`, the scanlines verbatim, Adler-32 — so the file is
readable in a hex dump and none of its bytes depends on which zlib built it. ADR-015 §A measured
decompression as exact across OS and TFM where *compression* is not; a committed payload that leaned
on a compressor would be a payload whose bytes came from the machine that made it.

### `images[0]` — 2 × 2 RGBA, 86 bytes

`IHDR`: width 2, height 2, bit depth 8, colour type **6** (truecolour with alpha), compression 0,
filter 0, interlace 0. Two scanlines, each opening with filter byte `00`:

| pixel | bytes | what it is |
|---|---|---|
| (0, 0) | `FF 00 00 FF` | opaque red |
| (1, 0) | `00 80 00 FF` | opaque green |
| (0, 1) | `00 00 FF 80` | blue at alpha 128 — the translucent case |
| (1, 1) | `00 00 00 00` | **fully transparent**, and its own RGB is black |

The raw data is therefore the 18 bytes
`00 FF 00 00 FF 00 80 00 FF · 00 00 00 FF 80 00 00 00 00`, and the `IDAT` payload is the 29 bytes
`78 01 01 12 00 ED FF` + those 18 + `37 63 04 FD`. `sha256` is
`cbdfcea25583c9c9f3ca646d8698b1942d838c4d1d704c0b421aa011741d69a6`.

Pixel (1, 1) is what reading 1 turns on: a filter over straight alpha would average its black into
the two opaque quadrants beside it. Pixel (0, 1) is the one that has to blend *and* keep the
backdrop's own red.

### `images[1]` — 4 × 4 truecolour gradient, 120 bytes

`IHDR`: width 4, height 4, bit depth 8, colour type **2** (truecolour, no alpha channel).
Pixel `(x, y)` is `(x × 85, y × 85, 128)` — so red ramps `0, 85, 170, 255` across and green ramps
the same down, while blue is constant. Four scanlines of `00` + twelve sample bytes; 52 raw bytes,
a 63-byte `IDAT` payload, `sha256`
`ab08843bad3f630743f8385c96e755142452b10fe204fe66227c0567eb0ec1b6`.

Colour type 2 is the point: the decoder hands back a **null** alpha plane for an image every pixel
of which is opaque (FS-07 §6 row 4's `SMask` question, asked from the decoder's side), and reading
that as an absent channel rather than as 255 is reading 2.

### `images[2]` — the baseline JPEG, 335 bytes

Hand-assembled, marker by marker, from ITU-T T.81 — no encoder was involved:

| marker | bytes | payload |
|---|---|---|
| `SOI` | `FF D8` | — |
| `DQT` | `FF DB 00 43` | `00`, then 64 × `10` — one 8-bit table, id 0, every coefficient 16 |
| `SOF0` | `FF C0 00 0B` | precision 8, height 32, width 32, **one** component: id 1, sampling `11`, table 0 |
| `DHT` | `FF C4 00 1F` | `00` (DC, table 0) + Annex K table K.3's `BITS` and `HUFFVAL` |
| `DHT` | `FF C4 00 B5` | `10` (AC, table 0) + Annex K table K.5's `BITS` and `HUFFVAL` |
| `SOS` | `FF DA 00 08` | one component: id 1, tables `00`; `Ss` 0, `Se` 63, `Ah/Al` `00` |
| scan | 23 bytes | below |
| `EOI` | `FF D9` | — |

There is no `APP0` and no `APP14`: a JPEG with neither is still a JPEG (`ImageHeader`'s own remarks
say so), and leaving them out keeps the file to the markers that carry meaning here. `sha256` is
`36f8a59c5ef6d39592671f468aa57999a45011dca06dd9b1392c254a07696e29`.

**Every 8 × 8 block is uniform, which is what makes the decode exact whoever performs the IDCT.**
The image is 4 × 4 blocks of 32 × 32 pixels; block *b* carries the sample value `8 + 16b`. A
constant block has only a DC coefficient, `F(0,0) = 8 × (v − 128)`, which the flat quantisation
table above divides by 16 — so the quantised DC is `(v − 128)/2`, an exact integer for every one of
these sixteen values. Inverting it, `s = F(0,0)/8 + 128 = v`, with nothing left to round. The
sixteen levels, in raster-block order:

| block | sample |
|---|---|
| b0 | 8 |
| b1 | 24 |
| b2 | 40 |
| b3 | 56 |
| b4 | 72 |
| b5 | 88 |
| b6 | 104 |
| b7 | 120 |
| b8 | 136 |
| b9 | 152 |
| b10 | 168 |
| b11 | 184 |
| b12 | 200 |
| b13 | 216 |
| b14 | 232 |
| b15 | 248 |

The scan data is the differential DC of those sixteen — `−60`, then `+8` fifteen times — each coded
as its Annex K DC code plus its category's appended bits, each block closed by the AC table's `EOB`:
category 6 is `1110` and category 4 is `101`, `EOB` is `1010`, so block 0 is
`1110 000011 1010` and each of the fifteen after it is `101 1000 1010`. That is 179 bits, padded to
184 with 1s: the 23 bytes `E0 EA C5 58 AB 15 62 AC 55 8A B1 56 2A C5 58 AB 15 62 AC 55 8A B1 5F`.
No `FF` occurs among them, so no byte stuffing was needed.

**Grayscale, and deliberately not CMYK.** FS-07 §6 records the asymmetry a CMYK JPEG creates — the
raster back-end draws one and the PDF back-end does not until §6 row 2's transcode lands, OPEN-3 —
and a fixture about the two back-ends agreeing must not be built on the one payload they are known
not to. That is why `PNG/pdf-raster-agreement` carries no image at all, and why this one's JPEG has
a single component.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |

There is **no `input.xlsx`**: this is an *emitter* fixture, for the reason
`PNG/dpi-scaling/README.md` states at length — FS-07 §1 states the PDF emitter's contract over a
`DocumentIr` and §10 rasterises PNG from the same one, never from a workbook and never from the
PDF. The registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md` §6.5. Since
RE-1248 LAYOUT emits `images[]` entries from a workbook — FS-03 §14.1's layer-7 picture arm — so a
workbook route reaches this row too: `IMG/anchored-pictures` is that workbook-input fixture, with
its `spec/excel-verdicts.json` row, and `AnchoredPicturesConversionTests` reads its 150 dpi pages.
This directory stays a hand-authored display list because what it pins is the resample itself, and
a workbook-input fixture that settles the snap rule is still OPEN-24's discovery task to carry.

## Provenance

- The three payloads are **constructed**, not captured, and the construction is the tables above.
  Nothing here is measured from Excel and nothing asserts fidelity to it: what this directory is
  about is what an emitter must do with samples it is given.
- Every `images[*].sha256` is the real SHA-256 of that entry's own bytes. A test asserts it, so a
  payload edited without its digest reds rather than decoding into a fixture that misdescribes
  itself.
- `meta.sourceSha256` is the SHA-256 of the **empty** byte string (`e3b0c442…b855`) because this
  fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `fonts` is empty: neither page carries a `text` op, so the FS-07 §11 face seam is not part of this
  row.
- The two `#ffcc00ff` backdrops are synthetic. They are saturated in all three channels precisely so
  that a composite over them is distinguishable from the payload alone in every channel — a white
  backdrop would hide a lost alpha byte in the two lighter quadrants.

## Cross-platform pins

`tests/Rendlio.Render.Png.Tests/Fs07ImageResampleFixtureTests.cs`, over the committed pages,
SkiaSharp 3.119.0 — **one table that the win-x64 run and the linux-x64 run each assert against,
never against each other**, for the reason `spec/fixtures/TXT/subset-determinism`'s README gives and
`PNG/deterministic-encode` and `PNG/text-placement` already apply to a text-free and a text-bearing
page:

| page | dpi | surface | raw `Rgba8888` SHA-256 | encoded length | encoded PNG SHA-256 |
|---|---|---|---|---|---|
| 1 | 96 | 128 × 96 px | `c4c7f7d4b9519af709059e9e1116bd10d8140805183390330870505a31dcb672` | 1,849 bytes | `970553c84f155bde19ef96db9271a8077adc5ee804f14b9f8501b6f0f606d845` |
| 1 | 150 | 200 × 150 px | `2b0ba35dfa247d21b38baa1f9b30a0b53b61769b7e4f8545ce1877483ff818fc` | 5,605 bytes | `bc21b62c3dadddd043b1a93a7bc35f043753332ecfbda10e68893a6248d488a2` |
| 1 | 300 | 400 × 300 px | `b28b1a74dbce61534f7b6f6c64b08bab342f9762421a01da964872a4ed6dedb6` | 15,807 bytes | `5ba329a3aa99dc66dd418e25ad9173ab9a48cb4adc67cdf56f308e59e56233f7` |
| 2 | 96 | 128 × 96 px | `43698125cef770af71ce14abede645f0f1f807be6cd35c55283f263cb7f0a7b9` | 509 bytes | `a7312237e662a75f9f48557572a94279d9b435b4140907934c6b85f26c89bb67` |
| 2 | 150 | 200 × 150 px | `3576033317c4325f6a6dae0e8f41c552158aedc1bcd21ef32a91892451a615fe` | 945 bytes | `4870536700a56f5ecc1ead00822f23b0f0fde301e247054e7df1f15b61e0f774` |
| 2 | 300 | 400 × 300 px | `93b1a4d799c51f208a2c2f2f94d7bf8ceeb868e83cb4c2c4b5c552f149280af0` | 1,999 bytes | `9a35b940bdc3153ed944c0b633795c0fb2c3258d4be6b9be4253ac04e17ff215` |

Three resolutions, and not one, because they are different questions: at 96 dpi page 2's payload
lands at exactly 1:1 and takes the resampler's copy path while page 1's rectangles are exact
multiples of the source grid; at 150 dpi the canvas scale is 25/12 and every device edge goes
through an inexact multiply; at 300 dpi the payloads are upscaled more than three times, where the
kernel's negative lobes have the most room to move a sample.

**These are not an oracle.** Nothing outside this repository knows what SkiaSharp 3.119.0 and this
resampler should turn this display list into; they are change detectors for the two things FS-07 §8
forbids — bytes moving without a commit, and bytes that depend on the platform. A SkiaSharp bump, a
resampler edit, a decoder edit or an edit to this fixture moves them and is expected to: whoever
takes it replaces the constants **and this table** together (a test holds the two in step), and
re-runs the Linux leg (`tools/linux-gate/linux-gate.ps1 engine`) before believing either. A move
that is red on **one platform only** is not a stale pin: it is the determinism claim §11's image row
rests on, and it is reported with both digests rather than tolerated.

## Assertions

### The input contract

`tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs` — the four kind-wide theories every
`input.ir.json` under `spec/fixtures/` inherits (valid IR, its own canonical form, LF and no BOM,
pages that carry ops), plus this fixture's own:

- `ImageResample_CarriesTheThreePayloadsItsReadmeDocuments` — the three entries, their codecs, their
  byte lengths and their digests, so a payload edited in the file leaves the README's byte tables
  describing something that is not there.
- `ImageResample_DrawsOnePayloadTwiceAtOneSize` — the two ops of payload 0, equal in size and 36 pt
  apart. That equality is the whole of the repeat control; a fixture whose two rects had drifted
  apart would still draw two pictures.

### The rasterised pages

`tests/Rendlio.Render.Png.Tests/Fs07ImageResampleFixtureTests.cs`:

- `The_committed_document_is_the_two_pages_its_README_describes` — the shape every pixel assertion
  below indexes into, and that each payload's declared digest is its own.
- `Every_payload_of_the_committed_pages_is_drawn` — the firing control for every digest here: five
  `image` ops, all five drawn, no FS-07 §6 fallback recorded. Without it a pair of blank pages would
  satisfy the pins.
- `The_pages_rasterise_and_encode_to_the_bytes_both_platforms_assert_against` — the table above.
  Its failure message prints the values a re-bless would need and states the one-platform rule.
- `The_encoded_pages_carry_no_text_or_timestamp_chunk` — FS-07 §10.3 over the one page kind that had
  not been walked for it, by chunk list and never by searching the file for a four-letter string.
- `One_payload_drawn_twice_is_one_decode_and_one_picture` — the decode count off FS-12 §7.4's hook
  (two registrations for two payloads, three ops) and the two bands compared pixel for pixel, with a
  firing control so two blank squares cannot agree.
- `The_payload_drawn_at_its_own_pixel_size_is_a_copy_of_its_samples` — page 2 at 96 dpi, every pixel
  of every block, which only a copy makes exact at a block boundary.
- `The_minified_draw_keeps_the_payloads_own_range` — the minification half: the sixteen levels still
  ordered darkest to lightest after a 2:1 reduction, which aliasing would break by dropping blocks.
- `A_transparent_sample_leaves_the_backdrop_and_a_translucent_one_blends_over_it` — readings 1 and 2
  as pixels, and that nothing an image does to an opaque page leaves a hole.
- `The_pages_rasterise_to_the_same_pixels_twice` — byte-stability within one process (FS-00 §3 R4),
  the half of the pins' claim that catches a cache outliving its page.
- `The_fixtures_readme_quotes_the_same_pins_this_suite_asserts` and
  `The_readme_lists_the_grey_levels_this_suite_transcribed` — the two prose copies held against the
  constants, row by row. Edit either and both red.

### The row's own rules

`tests/Rendlio.Render.Png.Tests/Fs07ImageRowTests.cs` needs no fixture: its subject is a rule per
row rather than a document — the table lookup, the two decoders, the device-rect snap (FS-07
OPEN-24), the five FS-07 §6 fallback causes and their W7005, and that none of them throws. The
filter's own arithmetic is `MitchellResamplerTests`'.

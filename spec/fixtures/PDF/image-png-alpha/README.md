# PDF/image-png-alpha

**Exercises:** FS-07 §6 row 4 — a PNG with alpha becomes an image XObject of decoded `FlateDecode`
samples plus an `SMask` (8-bit gray, `FlateDecode`) — and §6 row 3's 16-bit reduction with its
W7003. §7 row 9's "transparency restricted to Normal blend + `ca`/`CA` + image `SMask`" is the
conformance half, and veraPDF is its acceptance.
**Feature:** `F-PDF-images`.
**Owning FS section:** FS-07 §6 (rows 3 and 4), §7 row 9 (the one permitted soft mask), §8.3 (each
`SMask` adjacent to the image it masks), OPEN-22 (which rounding the 16-bit reduction takes).

## Intent

One page, three ops and two PNG payloads, one per drawing row of §6's table that a PNG can reach:

| # | op | what it separates |
|---|---|---|
| 1 | `fillRect` 0 0 216 144, white `#ffffffff` | the page background (FS-08 §5 layer 1), and the ground the transparent pixel shows through. A `SMask` over an unpainted page would be indistinguishable from an opaque image |
| 2 | `image` id 0 into 18 24 84 84 | **row 4.** A 2 × 2 RGBA PNG whose four pixels carry four different alphas, scaled into an 84 pt square so each source pixel is a 42 pt block a person can see |
| 3 | `image` id 1 into 114 24 84 84 | **row 3.** A 2 × 2 **16-bit** truecolour PNG with no alpha: one XObject, no `SMask`, and one W7003 `png16 → png8` |

The two ops are deliberately the same size and side by side, so the rendered page is two squares
of four blocks each: the left one composites against white and the right one does not.

## The payloads, byte by byte

Both are hand-assembled from ISO/IEC 15948 — no encoder ran (FS-00 §3 R4; the argument is
`spec/fixtures/IMG/raster-transcode`'s README). Each is signature, `IHDR`, one `IDAT`, `IEND`, with
**every CRC computed and correct**, and the `IDAT` is a zlib stream whose single deflate block is
**stored**: `78 01`, then `01` (final, uncompressed), then `LEN`/`NLEN`, then the scanlines raw,
then the Adler-32. So every sample of both images is legible in the committed base64 without
running an inflater, which is what makes the "what the decoder must produce" table below checkable
by reading rather than by trusting.

### `images[0]` — 86 bytes, a 2 × 2 8-bit RGBA PNG

`IHDR`: width 2, height 2, bit depth 8, colour type **6** (truecolour + alpha), compression 0,
filter 0, interlace 0. The `IDAT` inflates to 18 bytes — two rows of one filter byte (`00`, None)
and two RGBA pixels:

| pixel | bytes | alpha | what it is for |
|---|---|---|---|
| (0, 0) | `FF 00 00 FF` | 255 | fully opaque, so the `SMask` has a maximum |
| (1, 0) | `00 FF 00 80` | 128 | **partly** transparent, which is the only value that distinguishes a real soft mask from a one-bit stencil |
| (0, 1) | `00 00 FF FF` | 255 | opaque again, so "some pixels opaque" is not "the first pixel" |
| (1, 1) | `00 00 00 00` | 0 | fully transparent, and **black** underneath — chosen so the two readings are not the same picture: a viewer that ignored the mask paints a black quarter here and one that applies it leaves the white page. The rendered check under "Provenance" is where that distinction is taken |

`Rendlio.Ir.PngDecoder` must therefore produce `Rgb` = `FF0000 00FF00 0000FF 000000` (12 bytes) and
`Alpha` = `FF 80 FF 00` (4 bytes). The colour of the fully transparent pixel survives the decode
un-premultiplied, which is `DecodedImage`'s own contract and what lets the two planes be two
streams. Those two buffers are what the XObject's stream and its
`/SMask`'s stream inflate to, and the assertions below compare them against the decoder's own
output rather than against this table, so the fixture cannot drift from the decoder.

### `images[1]` — 94 bytes, a 2 × 2 16-bit truecolour PNG

`IHDR`: width 2, height 2, bit depth **16**, colour type 2 (truecolour). The `IDAT` inflates to 26
bytes — two rows of one filter byte and two pixels of six big-endian bytes.

| pixel | 16-bit samples | high byte (in force) | round-to-nearest (PNG 1.2 §13.12) |
|---|---|---|---|
| (0, 0) | `00FF FFFF 8000` | `00 FF 80` | **`01` FF 80** |
| (1, 0) | `0100 01FF 0000` | `01 01 00` | `01 02 00` |
| (0, 1) | `FFFF 0000 7FFF` | `FF 00 7F` | `FF 00 7F` |
| (1, 1) | `1234 ABCD FEDC` | `12 AB FE` | `12 AC FF` |

**The first sample is the discriminator and it is there on purpose.** `0x00FF` truncates to `0x00`
and rounds to `0x01`, so this fixture's committed samples say which of FS-07 OPEN-22's two
candidates is in force — truncation — rather than agreeing with both. Five of the twelve samples
separate them. If OPEN-22 closes the other way, this table and the assertion that reads it move
together with `PngDecoder`, and that is the intended cost: a fixture that could not tell the two
apart would let the row close by accident. Pillow 11 reads the same image as `(0, 255, 128)`,
`(1, 1, 0)`, `(255, 0, 127)`, `(18, 171, 254)` — truncation — which is evidence about what other
decoders do and **not** about what §6 row 3 requires.

## Provenance

**Hand-assembled, then read back by a decoder this repository did not write.** Pillow 11 opens
`images[0]` as `RGBA`, 2 × 2, `(255,0,0,255) (0,255,0,128) (0,0,255,255) (0,0,0,0)`, and
`images[1]` as `RGB`, 2 × 2, with the samples above — so both are real PNGs of the kinds their rows
claim. Nothing about fidelity to a workbook is claimed: this is an emitter fixture and its subject
is what the emitter does with an exactly-known display list.

**The produced page was looked at, which is the one check a golden cannot make.**
`artifacts/pdf-determinism/net10.0/PDF-image-png-alpha.pdf`, opened and rasterised by MuPDF 1.29
(through PyMuPDF 1.28) at 4× with no warning: two squares of four quadrants side by side on white.
The left square reads red, **pale green**, blue, **white page** clockwise from the top left — the
pale green is `(126, 255, 126)` where pure green over white at alpha 128 is `(128, 255, 128)`, which
is a *partial* mask rather than a stencil, and the fourth quadrant is the page rather than the
black the samples carry, which is the mask at zero. The right square reads `(0, 255, 128)`,
`(1, 1, 0)`, `(255, 0, 127)`, `(18, 171, 254)` — the high bytes of the 16-bit table above, in the
order that table gives them. **Both squares are the right way up**, which is the check the operator
golden cannot make on its own: a `cm` whose vertical terms were inverted would put each square's
first sample row at the bottom and would still lex, still carry the right operand count, and still
produce a stable digest. That is a statement about the pixels; the digest is the statement about the
bytes.

- `meta.sourceSha256` is the SHA-256 of the **empty** byte string (`e3b0c442…b855`) — this fixture
  has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` (FS-08 OPEN-4).
- `images[*].sha256` are the actual digests of the committed bytes.
- The page is 216 × 144 pt, matching `PDF/clip-nesting` and `PDF/alpha-extgstate`.
- `fonts` is empty and no op is translucent: §5's `ExtGState` table is `PDF/alpha-extgstate`'s
  subject, and an image's transparency is its `SMask` rather than a constant alpha (§7 row 9). A
  page carrying both would make the transparency assertion two claims.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |
| `expected.content.txt` | the golden **content stream**: the operator text of the one page. |
| `expected.pdf.sha256` | the **cross-platform pin** of the whole produced PDF (FS-07 §8's acceptance, `Fs07DoubleRunGateTests`). It is load-bearing twice here: the streams it covers are the Flate output of FS-07 §8.4's in-tree encoder over decoded samples, which is the one place an image's bytes could differ between two machines. |

There is **no `input.xlsx`** and no `spec/excel-verdicts.json` row — this is an emitter fixture
(`docs/FEATURE-REGISTRY-TOOLING.md` §6.5) and that register is for committed workbooks. There is no
`expected.pdf`, for `PDF/alpha-extgstate`'s reason; the produced file is written to
`artifacts/pdf-determinism/<tfm>/PDF-image-png-alpha.pdf` on every run.

## Assertions

`tests/Rendlio.Render.Pdf.Tests/ImageFixtureTests.cs`:

- `The_alpha_PNGs_XObject_carries_an_SMask_whose_samples_are_the_decoders_alpha` — the load-bearing
  one for row 4. The `/SMask`'s stream, inflated with a decoder this repository did not write,
  equals `PngDecoder.Decode(images[0].bytes).Alpha`, and the image's own stream equals its `Rgb`.
- `The_SMask_is_DeviceGray_at_the_images_own_pixel_size` — `/ColorSpace /DeviceGray`,
  `/BitsPerComponent 8`, `/Width 2`, `/Height 2`, and no `/SMask` of its own.
- `Each_SMask_is_the_object_immediately_after_the_image_it_masks` — FS-07 §8.3's images slot as
  this change extends it.
- `A_16_bit_PNG_is_reduced_and_raises_exactly_one_W7003` — one warning, `png16 → png8`, and the
  XObject for `images[1]` carries no `/SMask`.
- `Playing_the_input_reproduces_the_golden_content_stream` and the hostile-culture arm.
- `A_golden_is_committed_with_LF_endings_and_no_BOM`; `The_input_is_a_valid_IR_document`.

By discovery, over every `spec/fixtures/PDF/` directory carrying an `input.ir.json`:
`Fs07DoubleRunGateTests`, `Fs07InvarianceTests`, `Fs07PdfA2bChecklistTests` and
`tests/Rendlio.Ir.Tests/EmitterFixtureInputTests`. The `PdfA2b` emission of this fixture is written
to `artifacts/pdf-a2b/<tfm>/PDF-image-png-alpha.pdf` and is one of the documents
`tools/verapdf-gate` validates — which is FS-07's own Fixtures row for this directory ("veraPDF
clean under PdfA2b") and the acceptance of §7 row 9.

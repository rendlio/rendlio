# PDF/image-jpeg-passthrough

**Exercises:** FS-07 §6 **rows 1 and 2** — a JPEG the `DCTDecode` filter admits becomes an image
XObject whose stream is the source bytes, "copied verbatim — no recompression", and a four-component
JPEG it does not becomes a `/DeviceRGB` `FlateDecode` XObject carrying the decoder's own samples with
W7003 — together with FS-07 §4's `Image` row, §3's placement matrix, §8.3's images slot, and §6's
documented fallback for a payload neither row can take.
**Feature:** `F-PDF-images`.
**Owning FS section:** FS-07 §6 (the image table), §4 (the `Image` operator row), §3 (the placement
matrix), §8.3 (the images slot in the object traversal order), OPEN-26 (the missing JPEG decoder).

## Intent

One page, five ops and **three** images, arranged so that each of the four claims the fixture makes
is separable from the other three:

| # | op | what it separates |
|---|---|---|
| 1 | `fillRect` 0 0 216 144, white `#ffffffff` | the page background (FS-08 §5 layer 1). Opaque and painted first, so nothing on this page can reach FS-07 OPEN-13's refusal — see `PDF/alpha-extgstate`'s "Why the white is first" for that argument, which applies to the `image` row too because §4 puts no `[gs]` on it |
| 2 | `image` id 0 into 18 24 72 72 | **row 1.** An 8 × 8 grayscale baseline JPEG scaled into a 72 pt square. The XObject's stream is `images[0].bytes`, byte for byte — read through `Rendlio.Ir.JpegDecoder` first and the samples discarded (RE-1880), so row 1 copies only a payload the raster back-end would draw too |
| 3 | `image` id 0 into 108 24 36 36 | **the same payload again, at a different size.** One XObject, two `Do`s, one `/Im0` in the page's `/XObject` resources — so the fixture tells "one XObject per `images[]` entry" from "one per op" |
| 4 | `image` id 1 into 90 108 108 24 | **row 2.** A four-component (CMYK) JPEG: `DCTDecode` would carry the bytes and §6 row 1 is a grayscale-or-RGB row, so row 2 decodes it through `Rendlio.Ir.JpegDecoder`, converts it to RGB and deflates it. The XObject is `/DeviceRGB` `FlateDecode`, its inflated stream is the decoder's own buffer, and one W7003 `jpeg-cmyk → rgb` is recorded at `info` |
| 5 | `image` id 2 into 18 108 60 24 | **the fallback (OPEN-26), narrowed.** A 12-bit frame: `DCTDecode` does not carry a precision other than 8 and `JpegDecoder` does not implement one, so the image is **not drawn**, one `unsupported` occurrence of `F-PDF-images` and one W7006 are recorded, and the content stream carries nothing at all for this op. This op is why the fixture still exercises §6's not-drawn chain end to end now that row 2 draws the payload that used to |

The two `image` ops on one payload and the two others on different ones are what make the object-slot
assertion worth taking: the document declares three images and writes **two** XObjects, because the
third took the fallback and an object nothing references is an object §8.3 does not ask for.

## The payloads, byte by byte

Both are hand-assembled from ITU-T T.81 — no encoder ran, which is FS-00 §3 R4's rule and the same
reason `spec/fixtures/IMG/raster-transcode`'s README gives. Every table in them is T.81 Annex K's,
so a reader can check them against a published document rather than against this repository.

### `images[0]` — 331 bytes, an 8 × 8 grayscale baseline JPEG

| offset | bytes | segment |
|---|---|---|
| 0x0000 | `FF D8` | `SOI` |
| 0x0002 | `FF E0`, length 16 | `APP0`, JFIF 1.1, aspect-ratio units, 1 × 1 density, no thumbnail. **Not needed by anything here** — it rides along to prove §6 row 1's passthrough carries `APPn` segments the PDF filter ignores |
| 0x0014 | `FF DB`, length 67 | `DQT`, `Pq/Tq = 0x00`: Annex K Table K.1's luminance quantization table, in zig-zag order |
| 0x0059 | `FF C0`, length 11 | `SOF0` — baseline sequential, 8-bit precision, 8 × 8, one component (id 1, `H/V = 0x11`, `Tq = 0`) |
| 0x0066 | `FF C4`, length 31 | `DHT`, `Tc/Th = 0x00`: Table K.3, the DC luminance code table |
| 0x0087 | `FF C4`, length 181 | `DHT`, `Tc/Th = 0x10`: Table K.5, the AC luminance code table |
| 0x013E | `FF DA`, length 8 | `SOS` — one component, `Td/Ta = 0x00`, `Ss = 0`, `Se = 63`, `Ah/Al = 0` |
| 0x0148 | `2B` | the whole scan: one MCU, one block. `00` is Table K.3's two-bit code for DC category 0 (difference 0) and `1010` is Table K.5's four-bit end-of-block, which is six bits padded to a byte with 1s. No `FF` appears, so no byte stuffing is needed |
| 0x0149 | `FF D9` | `EOI` |

Every coefficient is therefore zero, which after the level shift of T.81 §A.3.1 is a uniform
mid-grey (128). That is deliberate: the picture has no orientation and no interior detail, so
looking at the rendered page tells you the *placement* is right — an inverted `cm` would be
invisible on a symmetric picture, which is why the assertions below read the matrix operands
directly rather than trusting the render for that half.

### `images[1]` — 346 bytes, an 8 × 8 CMYK JPEG

The same tables and the same one-block-per-component scan, with two differences that are the whole
point of it:

| offset | bytes | segment |
|---|---|---|
| 0x0002 | `FF EE`, length 14 | `APP14` with the `Adobe` identifier, version 100, zero flags and **transform 0** — the marker FS-07 §6 row 2's "Adobe APP14 inversion ambiguity" and OPEN-3 are about. `Rendlio.Ir.ImageHeader` reads it into `JpegAdobeApp14` |
| 0x0057 | `FF C0`, length 20 | `SOF0` with **four** components (ids 1–4, all `H/V = 0x11`, `Tq = 0`) |
| 0x0145 | `FF DA`, length 14 | `SOS` naming all four |
| 0x0155 | `28 A2 8A` | four blocks of the same DC-0 + end-of-block pair, 24 bits exactly |

It is a structurally complete JPEG rather than a truncated header, so a reader can open it and so
that nothing here depends on row 2 being reached by malformedness. Pillow 11 reads it as `CMYK`,
8 × 8, every pixel `(127, 127, 127, 127)`.

Row 2's arithmetic over it is checkable on paper. Every coefficient is zero, so every stored sample
is the level shift — 128 on all four components — and §6 row 2's conversion with Adobe's inversion in
force (FS-07 OPEN-23) is `stored_c × stored_k / 255` rounded half up, which is
`(128 × 128 + 127) / 255 = 64`. The XObject's inflated stream is therefore 192 bytes of `64`. That
number separates the rule from the two readings it is not: without the inversion it would be 191,
and without the `k` multiply it would be 128.

### `images[2]` — 331 bytes, the same greyscale JPEG with a 12-bit frame header

`images[0]` with **two bytes changed**: the frame marker from `FF C0` (`SOF0`, baseline sequential)
to `FF C1` (`SOF1`, extended sequential), and the sample precision `P` from 8 to 12. Nothing else in
the file moves, which is why it is exactly the same length.

It is therefore **not an openable 12-bit JPEG** — a real one would carry 16-bit quantization tables
and Huffman tables sized for 12-bit magnitudes — and it does not need to be. FS-07 §6 decides this
payload from its **frame header alone**: `Rendlio.Ir.ImageHeader` reads `JpegPrecision = 12`,
`PdfImageXObject` answers `PdfImageFallback.JpegPrecision`, and no decoder is ever asked for a
pixel. Deriving it from `images[0]` rather than hand-assembling a third file is what makes that
readable: the two payloads are identical except in the field under test, so a reader can see that
the fallback is the precision's doing and not some other malformedness'. `ImageFixtureTests`
asserts both halves of that — the shared length, and the two header fields that differ.

## Provenance

**Hand-assembled, then read back by a decoder this repository did not write.** Pillow 11 opens
`images[0]` as mode `L`, 8 × 8, every pixel 128, and `images[1]` as mode `CMYK`, 8 × 8 — so the two
payloads that are drawn are real images of the kinds their rows claim, and not merely byte strings
that happen to satisfy `Rendlio.Ir.ImageHeader`. `images[2]` is the deliberate exception and the
section above says why: a frame header nothing will open, because the row it exercises is decided
before a decoder is asked. That check is the whole of the external oracle here; nothing about
fidelity to a workbook is claimed, because this is an emitter fixture and its subject is what the
emitter does with an exactly-known display list.

**The produced page was looked at, which is the one check a golden cannot make.**
`artifacts/pdf-determinism/net10.0/PDF-image-jpeg-passthrough.pdf` is written on every run of the
suite for anyone who wants to open it. What is on it: a 72 pt mid-grey square at 18 24 and a 36 pt
one at 108 24, both `(128, 128, 128)` at every interior point — the level shift of a DC-0 block, so
the stream this front copied verbatim really is a JPEG a reader outside this tree can decode. The
108 pt band at 90 108 is the row-2 transcode, a uniform `(64, 64, 64)`, which is that same level
shift taken through the four-component conversion; it is *darker* than the passthrough squares, and
that is the inversion doing its work rather than a defect — without it the band would be the lighter
`(191, 191, 191)`. The 60 pt band at 18 108 is **empty white page**: `images[2]` took §6's fallback
and contributed no operator, which is what "not drawn, and the space it would have covered left as
the ops beneath it painted it" looks like. Nothing else is on the page. That is a statement about
the pixels; the digest is the statement about the bytes.

- `meta.sourceSha256` is the SHA-256 of the **empty** byte string (`e3b0c442…b855`) because this
  fixture has no workbook — the same stand-in every emitter fixture uses. Reproduce with
  `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `images[*].sha256` are the actual digests of the committed bytes, so a consumer that decodes an
  image gets the image the digest names.
- The page is 216 × 144 pt (3 in × 2 in), the same size as `PDF/clip-nesting`,
  `PDF/alpha-extgstate` and `PNG/dpi-scaling`'s first page, so the pages can be compared side by
  side.
- `fonts` is empty: this fixture draws no text, and a page that did would put a `/Font` dictionary
  beside the `/XObject` one and make the resource assertions read as two claims.
- The coordinates are all integers and all multiples of six, so a reader checks the `cm` operands
  straight off the op table above. The fractional coordinate that pins FS-07 §3's "written
  verbatim" is `PDF/clip-nesting`'s and is deliberately not repeated here.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |
| `expected.content.txt` | the golden **content stream**: the operator text of the one page, exactly as emitted — three ops' worth, because op 4 emits nothing. |
| `expected.pdf.sha256` | the **cross-platform pin** of the whole produced PDF — the SHA-256 the Windows run and the Ubuntu run assert against identically, on both target frameworks (FS-07 §8's acceptance, `Fs07DoubleRunGateTests`). |

There is **no `input.xlsx`**: this is an *emitter* fixture, the kind whose input is a display list
rather than a workbook, because FS-07 §1 states the emitter's contract over a `DocumentIr`. The
registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md` §6.5. There is no
`spec/excel-verdicts.json` row for the same reason: that register is for committed *workbooks*.

There is **no `expected.pdf`**, for `PDF/alpha-extgstate`'s reason: a committed binary would be
reviewable by nobody, the digest is the same pin in a form a person can read, and the file it pins
is written to `artifacts/pdf-determinism/<tfm>/PDF-image-jpeg-passthrough.pdf` on every run of the
suite for anyone who wants to open it.

## Assertions

`tests/Rendlio.Render.Pdf.Tests/ImageFixtureTests.cs`:

- `The_jpeg_XObjects_stream_is_the_source_bytes_byte_for_byte` — the load-bearing one for row 1.
  The raw bytes between `stream` and `endstream` of the image object in the **produced document**
  equal `images[0].bytes`, and its `/Filter` is `/DCTDecode`.
- `The_jpeg_XObject_states_the_headers_own_width_height_and_colour_space` — `/Width 8`,
  `/Height 8`, `/ColorSpace /DeviceGray`, `/BitsPerComponent 8`, and no `/SMask`.
- `No_image_XObject_carries_an_interpolate_alternates_or_OPI_entry` — §6's "what an image XObject
  carries, and what it deliberately does not", over both fixtures and both profiles.
- `A_CMYK_jpeg_is_decoded_to_RGB_flate_and_reported_as_a_transcode` — the load-bearing one for row
  2. The second XObject is `/DeviceRGB` `FlateDecode` with no `/SMask`, its inflated stream is
  `JpegDecoder`'s own buffer, every sample of it is 64, and the page carries `/Im1 Do`.
- `The_transcode_and_the_fallback_are_both_recorded_and_neither_is_an_exception` — the report half of
  both rows at once: two `rendered` occurrences and one `unsupported`, one W7003 at `info` reading
  `Image '1' transcoded (jpeg-cmyk → rgb).`, one W7006 at `warn` naming the 12-bit precision, and no
  exception.
- `The_same_payload_drawn_twice_is_one_XObject_and_two_Do_operators` — ops 2 and 3.
- `The_page_names_only_the_images_it_drew` — `/XObject << /Im0 … /Im1 … >>` and no `/Im2`.
- `Playing_the_input_reproduces_the_golden_content_stream` and
  `Playing_the_input_under_a_hostile_number_culture_reproduces_the_golden` — the operator text,
  including the `cm` operands of §3's matrix, under the invariant and under a comma-decimal host.
- `A_golden_is_committed_with_LF_endings_and_no_BOM`.
- `The_input_is_a_valid_IR_document` — `IrValidator` reports nothing.

By discovery, in the suites that walk every `spec/fixtures/PDF/` directory carrying an
`input.ir.json`: `Fs07DoubleRunGateTests` (two emissions byte-identical; the committed digest; the
file is a PDF a reader can walk; the page stream inflates to the golden above),
`Fs07InvarianceTests` (the same digest under a comma-decimal culture),
`Fs07PdfA2bChecklistTests` (§7's rows over the `PdfA2b` emission, and the artefact
`tools/verapdf-gate` validates) and `tests/Rendlio.Ir.Tests/EmitterFixtureInputTests` (the input is
valid IR, is its own canonical form, is LF with no BOM, and its pages carry ops).

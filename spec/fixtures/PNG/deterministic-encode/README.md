# `PNG/deterministic-encode`

**Exercises** — FS-07 §10.3, the PNG encode: the two encoder settings it pins (zlib level 6, all
standard filters enabled), the chunks it excludes (`tEXt`, `tIME`, timestamps), and the byte
stability it *claims* — "guaranteed by the pinned SkiaSharp version and verified by the CI
double-run and cross-OS comparisons of §8". That last clause is why this fixture exists: §10.3 does
not verify its own claim, it names where the verification goes, and this is that place.

**Feature ids** — `F-PNG-raster`.

**Warning codes** — none. Nothing in §10.3 is an approximation, so there is no deviation for
`ReportBuilder` to record (FS-00 §10) and no `W7xxx` code to allocate.

**Open items** — **`OPEN-2`**, and this fixture **does not close it**. See
[OPEN-2 below](#open-2--the-colour-signalling-this-fixture-records-but-does-not-settle).

## What is in here

| file | what it is |
|---|---|
| `input.ir.json` | two hand-authored pages: one whose geometry cannot be rasterised two ways, one whose every edge is antialiased |

The emitter fixture kind, per `docs/FEATURE-REGISTRY-TOOLING.md` §6.5: FS-07 §10 rasterises "from
the **same** `DocumentIr`, never from the PDF", so the input is a display list and there is no
workbook to commit. The file is canonical per FS-08 §6 and is held to it by
`tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs`, which discovers every `input.ir.json` in the
tree.

**No `expected.png` golden, deliberately** — the same choice, for the same reason, as
[`TXT/subset-determinism`](../../TXT/subset-determinism/README.md). What this fixture pins is two
SHA-256 constants in `tests/Rendlio.Render.Png.Tests/Fs07PngEncodingTests.cs`, and the point of a
constant is that **the Windows run and the Ubuntu run assert against the same value**. A committed
`.png` each platform could regenerate would have each side agreeing with itself, which is not a
cross-OS comparison at all — it is two single-platform runs wearing one filename.

## The two pages, and why there are two

Both pages are the same subject seen with one variable removed and then put back.

**Page 1 — 216 × 144 pt, ten `fillRect` ops.** Every coordinate is a whole number of points, and the
pins are taken at **144 dpi**, where the canvas scale is `144f / 72f` — exactly `2f` in binary32,
with no rounding anywhere in the multiplication. Every edge therefore lands on an exact pixel
boundary, antialiasing has no partial coverage to compute, and there is no second way for a correct
rasteriser to draw this page. **A cross-OS byte difference here would be the encoder's**, which is
what §10.3 is about. The content is bars of six colours at six different widths crossed by three
horizontal bands, so consecutive scanlines differ from each other and from their predecessors: that
is what makes the filter setting measurable rather than decorative (below).

150 dpi — §10.1's default — was *not* chosen for the pins, and the reason is the same one: `150f /
72f` is not exact, so every edge would sit a hair off an integer and the page would stop isolating
the encoder. Nothing about 150 dpi is untested; it is the default `PngRasterDeterminismTests`
already runs on, and the geometry formula is `PNG/dpi-scaling`'s subject.

**Page 2 — 144 × 96 pt, two diagonal `line` ops, a `fillPath` triangle, and a dashed cubic
`strokePath` under a `clipRect`.** Everything page 1 excludes: every edge antialiased, a curve
flattened, a dash phase walked. It carries the risk page 1 does not, and pinning both is what tells
the two apart. If one day exactly one of these two digests moves on one platform, the fixture has
already narrowed the cause to a side of that line.

## The pinned values

`tests/Rendlio.Render.Png.Tests/Fs07PngEncodingTests.cs`, at 144 dpi, SkiaSharp 3.119.0:

| page | encoded length | SHA-256 |
|---|---|---|
| 1 (rectilinear) | 1 554 bytes | `33f95833ecca357c4be39e0e04caedb1a493c1922416079b855bea11c394ebfb` |
| 2 (antialiased) | 7 193 bytes | `13ba638a6f75d5689bb10025ff1d5804b1bac71350b84391f440c5a0eee435ac` |

**These are not an oracle.** Nothing outside this repository knows what a SkiaSharp 3.119.0 encode of
this display list should hash to, and neither number was derived from a standard. They are change
detectors, and what they detect is precisely what §10.3 forbids: bytes moving without a commit. What
makes the bytes *right* rather than merely stable is the rest of the suite — `Fs07GeometryTests` and
`Fs07OpMappingTests` for the pixels underneath, and the chunk walk described below for the container
around them.

The version is load-bearing in the same way it is for the PDF front: `SkiaSharp` is pinned at
3.119.0 in `Directory.Packages.props`, transitive pinning means one SkiaSharp for the whole tree, and
ADR-012 records why the harness's `PDFtoImage` is held back rather than allowed to drag it forward. A
SkiaSharp bump moves these digests and is expected to; it is a commit somebody wrote, which is the
whole distinction.

## Both encoder settings are measured to be load-bearing on page 1

§10.3 pins two values, and on SkiaSharp 3.119.0 **`SKPngEncoderOptions.Default` is already
`(AllFilters, 6)`** — the same two. So an implementation that passed no options at all would produce
byte-identical output today and would look, from the file, exactly like compliance. That is the
reason the values are written down as named constants in `src/Rendlio.Render.Png/PngEncoding.cs`
rather than left to the default, and the reason the suite asserts them twice over: once against
§10.3's words, and once by mutation against this fixture's own pixels.

| mutation | effect on page 1 |
|---|---|
| zlib level 1, 5, 7 or 9 instead of 6 | different bytes |
| filters narrowed to `None`, `Sub`, `Up`, `Avg` or `Paeth` alone | different bytes |
| `SKPngEncoderFilterFlags.NoFilters` | **identical bytes** — see below |

**`NoFilters` is a trap and the suite pins it as one.** SkiaSharp spells the empty flag set
`NoFilters` (value 0) and spells the flag for PNG filter *type* 0 `None` (value 8). Only the second
is a narrowing: encoding this page with `NoFilters` produces exactly the `AllFilters` bytes, so a
"the filter set matters" test written against it would have passed no matter what the constant said.
`The_empty_filter_flag_set_is_not_a_narrowing_and_is_not_the_mutation_to_use` records that, and turns
red if it ever stops being true.

## The chunks, walked rather than searched

The encoded stream carries exactly `IHDR`, `sRGB`, `sBIT`, `IDAT…`, `IEND`, and the suite asserts the
whole sequence rather than only the absence §10.3 names — a SkiaSharp version that started writing a
`gAMA`, a `pHYs` or an `iCCP` would satisfy every named prohibition while changing what consumers do
with the file.

The absence is established by **walking the chunk list**, never by searching the bytes for a
four-letter string: `tEXt` and `tIME` occur inside a deflate stream by chance, so a search reports
chunks that are not there, and a chunk type is only a chunk type at the offset the lengths lead to.
`tests/Rendlio.Render.Png.Tests/PngChunks.cs` is the walker; it recomputes every chunk's CRC-32, so a
mis-stepped walk throws instead of returning a plausible wrong answer, and
`A_reader_that_walks_past_a_chunk_boundary_refuses_the_file` is the falsification of the instrument
itself. `zTXt` and `iTXt` are checked alongside §10.3's two names, because a *compressed* text chunk
is exactly what a byte search would miss.

## OPEN-2 — the colour signalling this fixture records but does not settle

FS-07 **OPEN-2** asks whether colour should be signalled with an `sRGB` chunk or with an embedded
`iCCP` profile. §10.3 pins the encoder options and pins neither variant, so an encoder ships one by
omission — and this is what it ships:

> **Provisional, in force, and not the answer:** a 1-byte `sRGB` chunk with rendering intent `0`
> (perceptual), alongside an `sBIT` chunk, and **no `iCCP` profile**. It is what SkiaSharp 3.119.0
> writes for the sRGB `SKColorSpace` surface FS-07 §10.2 specifies; nothing in
> `src/Rendlio.Render.Png/PngEncoding.cs` selects it.

**Reading that back out of the bytes is not what closes the row, and this fixture must not be cited
as closing it.** OPEN-2's own discovery task names the evidence: encode *both* variants, verify
rendering in Chrome, Firefox, Windows Photos and macOS Preview, pick the variant with consistent
colour and the smaller size, and pin the winner in §10.3. Two of those four viewers are on platforms
this project's gates do not run, so the task is a deliberate hole rather than an oversight — the
fallback above is what FS-00's "no silent approximation" rule asks for in the meantime: the choice
made by omission, written down as one.

What this fixture *does* owe OPEN-2 is that the variant is never silent. The chunk that ends up in
the bytes is asserted by name and by payload
(`The_colour_is_signalled_by_an_sRGB_chunk_which_does_not_close_OPEN2`), so a SkiaSharp bump that
started embedding an `iCCP` profile instead — changing every consumer's colour management inside a
lock-file diff — fails loudly here rather than shipping. When the discovery task is run and §10.3
gains the pinned variant, this section becomes a record of what was in force before it, and the
assertion becomes a requirement instead of an observation.

## Assertions

`tests/Rendlio.Render.Png.Tests/Fs07PngEncodingTests.cs`:

| case | what it pins |
|---|---|
| the two settings are §10.3's | zlib level 6 and `AllFilters`, on the constants rather than on the bytes |
| SkiaSharp's default currently equals the pin | the measurement that makes the constants worth having; a red here is a version bump, not a defect |
| two encodes of one page are byte-identical | §8's double-run, per page, in one process |
| every page encodes to its pinned bytes | the win-x64 ↔ linux-x64 cross-compare, one table read twice |
| no `tEXt`, `zTXt`, `iTXt` or `tIME` chunk | §10.3's third clause, by chunk walk |
| the chunk sequence is exactly the known one | anything *new* the encoder starts writing |
| the `sRGB` chunk is present and `iCCP` is not | OPEN-2's provisional variant, asserted so it cannot move silently |
| this README records it as provisional | the fallback is findable by a reader of the fixture, not only of the code |
| each zlib level and each narrowed filter set moves the bytes | that neither pinned setting is decorative on this content |
| `NoFilters` does **not** move the bytes | the trap above, so nobody writes the mutation test against it |
| `IHDR` matches §10.1's computed pixel dimensions | the walk is reading the file and not agreeing with itself |
| a corrupted chunk is refused | the walker's own falsification |
| a spliced `tEXt`, `zTXt`, `iTXt` or `tIME` chunk **is** reported | the positive control the two absence rows need: a walk that found nothing would satisfy them just as well |
| `Encode`'s bytes are the bytes §10.3's two settings produce | the clause tied to the output directly, so a hardcoded option set cannot be reconciled by re-blessing a digest |
| two encodes of one page agree at 300 and 600 dpi as well | the deferral `PngRasterDeterminismTests` makes to this child, taken |
| `Encode` refuses a surface whose pixels it cannot read | the `InvalidOperationException` the method documents, and the §10.2 sentence it names |
| `Encode` leaves the surface to its caller | the parameter's “read, not consumed” contract, which every call site's `using` depends on |
| this table's own pinned values are the suite's | the length and digest rows above, asserted against the constants rather than trusted beside them |

And in `tests/Rendlio.Render.Png.Tests/PngRasterCultureInvarianceTests.cs`: the same two pages encode to the same bytes under a comma-decimal current culture, which is FS-00 §3 R4 over the encode rather than only over the pixels.

## Not in scope

- **Writing files.** FS-07 §10 and FS-12 §10 put the single write site in `Rendlio.Engine`'s
  `PartialOutputScope`; this fixture ends at bytes.
- **File names.** §10.4's, pinned by `PNG/pattern-naming`.
- **Pixel dimensions and the `ceil`.** §10.1's, pinned by `PNG/dpi-scaling`.
- **The PDF side of §8.** §8.1–§8.4 are the PDF emitter's; the Flate half is pinned by
  `Fs07FlateDeterminismTests` in the same one-table-two-platforms shape.

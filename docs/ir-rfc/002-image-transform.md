# IR-RFC-002 — a rotated or flipped picture: an additive `matrix` on `image`, or pixel pre-rotation

**RFC id:** IR-RFC-002
**Date filed:** 2026-12-03
**Proposer:** the P1 Sheets lane, under `RE-1299` (no individual name is recorded — this lane's work
is reviewed as a whole, and the durable attribution is the commit)
**Requesting project:** P1 Rendlio Sheets (see ops `docs/PROJECTS.md` §3)
**Target IR version:** 1.0 → **1.1** (proposed: one additive optional field, no new op)
**Status:** **PROPOSED.** Composition is attempted and measured (§2), the delta is exact (§4), and
the decision is **not taken here**: rung (c) needs per-lane sign-off (charter §4 step 4) and three of
the four lanes are unstaffed, so §11 records the recommendation and escalates under hard rule 9
rather than counting silence as a yes. The documented fallback of FS-03 §14.1 stays in force
meanwhile.

**Since 2026-12-31 (RE-1945) no picture prints unturned any more.** Any turn is painted into the payload (FS-03 §14.5),
which is §2.7's route taken past the quarter turns. What this document calls the fallback *in force* is the state of its own
day; the field it proposes would save pixels and would move no page.

**Governing authority:** ops `docs/IR-CHANGE-CONTROL.md` v2 (ADOPTED 2026-10-07, binding) §2 hard
rules, §4 deliberation protocol, §5 template, §6 blast-radius protocol, §9 findings 2, 3 and 7.
Engine contract: [`docs/FS/FS-08-layout-ir.md`](../FS/FS-08-layout-ir.md) (the IR),
[`docs/FS/FS-03-layout-print.md`](../FS/FS-03-layout-print.md) §14.1 (the construct), and
[`docs/FS/FS-07-pdf-png-output.md`](../FS/FS-07-pdf-png-output.md) §3, §4, §6, §11 (the two
back-ends). Precedent for the shape of this document: [`001-pattern-fills.md`](001-pattern-fills.md).

**Hard rule 8 check (one RFC in flight, family-wide).** `docs/ir-rfc/` holds exactly two files: this
one, and `001-pattern-fills.md`, whose status is **REJECTED** and therefore closed. Nothing else is
open.

---

## 0. What this document does

FS-03 §14.1 states, as measured Excel behaviour, that a rotated or flipped picture is *one matrix
over the original raster*. FS-08 §3.2 states that the IR has no transform. The two sentences cannot
both be honoured, and §14.1 already says so in its own words: *"Rotation and flip cannot be rendered
faithfully against the IR as frozen (FS-08 §3.2 has no transform op)."* This document is the RFC
that sentence points at.

Six things in it have effect beyond the question asked:

| § | What | Why it matters outside this construct |
|---|---|---|
| §2.4 | The per-pixel-quadrilateral decomposition, **measured**: it works, validates and round-trips, and costs 2 012x to 29 452x the `image` route | It is the general answer to "can a raster be composed into the frozen nine?", and the next lane that asks inherits the numbers instead of re-taking them |
| §2.7 | **Payload permutation reproduces flips and quarter-turns** — exactly in exact arithmetic, to within a last-bit accumulation tie in the arithmetic FS-07 §11 specifies — and that subgroup is 11 of 11 of the measured real-file population | It is the workaround this RFC writes down whatever the decision is, and it is why the proposal is narrower than the construct |
| §4.1 / §4.2 | **A field on `image` is rung (c); a general `transform` op is rung (d) twice over** | The shape of the delta, not its subject, decides which rung the ladder puts it on — and therefore whether this process may decide it at all |
| §8 | Charter §9 finding 2's debt (the validator hard-pins `"1.0"`) falls due **here**, re-measured on today's tree | This is the first RFC that proposes a version bump; RFC-001 §8 recorded the debt and named its successor |
| §6 | **A shipped byte-exact content-stream golden pins an operand *spelling*, not a rendering.** RE-1231's two `expected.content.txt` / `expected.pdf.sha256` pairs go green or red on the characters of the **four** placement matrices they pin between them — `72 0 0 -72 18 96` and `36 0 0 -36 108 60` in one file, `84 0 0 -84 18 108` and `84 0 0 -84 114 108` in the other — so "additive" for a field that composes into an existing operator means the identity must compose to the same characters at all four, which here it does, by a property `PdfOperands.Coordinate` already has | Every future IR addition that lands on an operand of an *already emitted* operator inherits this test, and it is a stricter one than "no golden is invalidated": a pure reformatting with identical pixels still reds it. The charter's blast-radius row 9 asks for byte-identity and does not say what it is a property of; this RFC says |
| §9.1 | **A first-party deterministic resampler cannot be rotated from outside** — FS-07 §11 hands Skia an identity 1:1 blit precisely so no CPU-dispatched float sampling reaches the output bytes | Any future proposal that puts a transform near a raster back-end inherits this: the transform has to go inside the filter, and separability does not survive it |

It changes no code. No file under `src/`, no serializer behaviour, no fixture, no validator rule, no
`irVersion`. The only artifact of its change window is this file.

---

## 1. Problem statement

**The document that triggers it is a vendor template, not a constructed case.** The census in
the unpublished oracle-probe record FS-03-pictures §8,
over the 35 staged Microsoft templates, counted **150 anchored pictures in 15 of 35 workbooks**, of
which **10 carry `@flipH`** and **1 carries `@rot` (`16200000`, a 270 degree turn)** —
`03-Basic-customer-contact-list1.xlsx` has six flipped graphics, `13-Formula-tutorial1.xlsx` four
flips and a crop, and `14-Four-week-project-timeline1.xlsx` five crops and the one rotation.
**Those three workbooks are the whole of it: 3 of 35, one in twelve**, and the arithmetic closes —
six flips plus four is the census's 10 `@flipH`, and the `@rot` is the one. The record's own
"6 of 35 with a transform or flag" row counts **crop as well**, and crop is expressible today
(§2.5, §4.3), so it is the wrong figure for this RFC's claim and is not used for it.

**What Excel does with it was measured rather than assumed** (FS-03 §14.1, from §4.1 of the record;
FS-13 §2.1 rig, Excel 16.0 build 20326, 2026-11-28). Excel's exporter emits **one image XObject per
distinct pixel content** and expresses rotation, flip, scale and position as the **matrix of the
operator that draws it**. On every one of the **five** probe pages that rotate or flip a picture —
30 degrees, 90, 180, horizontal, vertical — the transformed picture and the untouched control on
the same page name the identical XObject, byte for byte, 64 x 32 px, and only the `cm` differs.
Three further pages of that workbook name the same XObject for other reasons, which is how the
record reaches eight of seventeen; the five are the ones this RFC is about. A rotated picture is not
a pre-rotated raster.

**What the IR offers instead.** FS-08 §3.1's `image` row is `imageId, rect` — *"Draw image scaled
into rect (aspect handled upstream)"* — and §3.2 says, in a sentence written for text and charts
rather than for rasters: *"No transforms/rotation matrices."* `IrRect` is `(X, Y, W, H)` with `W`
and `H` non-negative by §7 (`NegativeLength`; measured in §2.5). An axis-aligned rectangle cannot
name a mirror and cannot name a turn.

**So layer 7 can only report them.** FS-03 §14.1's documented fallback is in force: the
untransformed picture in its anchor rectangle, plus one `F-IMG-picture` occurrence at
`approximated` and a **W3023** naming the attribute (FS-01 §2.1, FS-09; drawn and reported since
RE-1248). That is honest, and it is a deviation on
22 of 150 pictures in 6 of 35 real workbooks, of which the flips and the rotation — the part this
RFC is about — are 11 pictures in 3 workbooks.

**The timing is the fact about the source tree that frames this (charter §9 finding 7), and on the
HEAD this RFC is filed at it is spent rather than half spent.** **Both** back-ends draw an
untransformed `image`; **neither** draws a transformed one. FS-07's own open row says so in its own
words:

```
src/Rendlio.Render.Pdf/PdfSharpEmitter.cs:918                  (RE-1231)
    public void Image(int imageId, IrRect rect)
        -> content.Image(image.Decided.ResourceName, rect)
src/Rendlio.Render.Pdf/PdfContentWriter.cs:627
    Sequence("q"); Sequence(PlacementMatrix(rect) + " cm");
    Sequence("/" + resourceName + " Do"); Sequence("Q");

src/Rendlio.Render.Png/PngRasteriser.cs:465                    (RE-1232)
    case IrImageOp image: pictures.Draw(canvas, image);
```

FS-07 **OPEN-7**: *"**Resolved for BOTH back-ends.** §6's table is in force in the PDF one — rows 1,
3 and 4 — and the fallback this row carried is no longer what an `image` op meets; it is what a
payload no row reaches meets, which is a different and much smaller set. … The raster back-end draws
the op as well (§11's `Image` row) and takes the fallback below only for the five causes W7005
names."* Those five are `Unresolved`, `UnsupportedCodec`, `Undecodable`, `SubPixelRect` and
`BudgetExceeded` (`src/Rendlio.Render.Png/PngImageTable.cs`); the PDF side's own fallback is W7006
and FS-07 OPEN-26's payloads.

**What that does to the argument for filing now. The honest word is *expired*, not *weakened*, and
what expired is one of this RFC's three arguments for filing rather than the whole of them:**

- **The PDF half shipped in RE-1231, and it is the cheap side for a reason that is now measured
  rather than vacant.** `PdfContentWriter.Image` (`PdfContentWriter.cs:627`) writes `q`, §3's
  placement matrix `w 0 0 -h x (y+h) cm`, `/Im<id> Do`, `Q`; `PdfImageXObject.cs` (459 lines) and
  `PdfImageReport.cs` (136) decide FS-07 §6's rows once per `images[]` entry inside `RegisterImage`;
  and `spec/fixtures/PDF/image-jpeg-passthrough` and `PDF/image-png-alpha` pin the result with a
  byte-exact `expected.pdf.sha256` **and** an `expected.content.txt` carrying every `cm` it writes
  as a literal string: **four** placement matrices across the pair, because each file draws twice —
  `72 0 0 -72 18 96` and `36 0 0 -36 108 60` in the first, `84 0 0 -84 18 108` and
  `84 0 0 -84 114 108` in the second, which §6 lists by file and line. So §4.1's composed matrix is
  an edit to **one operand expression in a written operator** — `PlacementMatrix(rect)` becomes a
  composition, one expression in the source with four pinned emissions of it over the pair — rather
  than the first writing of the operator. That is cheap, and it is no longer free: the change is to
  shipped code with two byte-exact goldens over it, which §6 and §9 row 7 now price instead of
  waving at.
- **The raster half is no longer free, and this is a migration question.** RE-1232 landed §11's
  `Image` row, `MitchellResampler.cs`, `PngImageDraw.cs`, `PngImageTable.cs`, `PngImageReport.cs`,
  `PngWarnings.cs` and `spec/fixtures/PNG/image-resample/`, whose `input.ir.json` carries five
  `image` ops. §9 row 8 is where that cost is priced, and it is **not** the `canvas.Concat` an
  earlier draft of this RFC assumed: §11 deliberately evaluates the filter first-party and hands
  Skia an identity 1:1 blit, on FS-00 §3 R4 determinism grounds, so a rotation has to go *inside*
  the resampler rather than around it.

So the "cheapest week" claim survives for **neither** side. For the raster side that week was three
weeks ago; for the PDF side it has just passed; and §10 trigger 4 — which stated in advance that
this argument *"expires per back-end as each ships"* — has now fired whole. §11 weighs what is left,
and what is left is the other two arguments, both untouched: the construct is real and measured
(above, and §2), and the decision gets more expensive from here whichever way it goes. **That second
one is the part this HEAD strengthens rather than erodes**, which is why the expiry subtracts an
argument without reversing the direction: the rest of the tree keeps growing (§6 — 278 fixture
directories on `c94c2d132` against RFC-001's 83, two of them added by RE-1231 with byte-exact PDF
goldens inside them, and 279 forty-seven commits later), so waiting buys nothing and costs a wider
blast radius.

---

## 2. Composition attempt (hard rule 2 — written before any yes/no)

Hard rule 2 requires every rung-(a) answer to be ruled out **by name**. The charter names five; two
more presented themselves and are included. Every measured number below came out of `Rendlio.Ir`'s
own writer, strict reader and validator; the rig is Appendix A.

### 2.1 Producer-side pre-flattening — *not applicable, and named so*

FS-08 §3.2's pre-flattening rule is about **arcs**: producers turn curves into cubics because the
path language is `M`/`L`/`C`/`Z`. A raster has no curves. The rule does not apply. Its *analogue* —
resolve the construct producer-side into something the IR already has — is §2.4, §2.7 and §2.8, and
those are answered on their own terms rather than by this rule's name.

### 2.2 Glyph-by-glyph pre-positioning — *not applicable, and named so*

FS-08 §3.2's answer to rotated text: a rotated run is emitted as per-glyph placement. A picture is
not a text run; there is no pen, no advance, no font, and no unit smaller than a sample that carries
its own position. The analogue for a raster would be per-*sample* pre-positioning, which is exactly
§2.4 — so the rule is named here and answered there.

### 2.3 Banding into `fillRect` strips — **fails, by the definition of the op**

`fillRect` is *"Axis-aligned fill"* (FS-08 §3.1). A rotated raster's ink is not axis-aligned at any
band width, and a mirrored one is axis-aligned but is a different image rather than a different
rectangle. Banding is the answer for a gradient — a function of one axis — and a picture is a
function of two. Named, and it fails on the op's own definition rather than on cost.

### 2.4 Per-pixel quadrilaterals as `fillPath` — **works. Measured. And it is the expensive one.**

This is the composition that actually exists, and hard rule 7 is the reason it has to be measured
rather than dismissed. `fillPath` takes `path, rgba, fillRule`, the path language allows more than
one `M`, and a rotated source pixel is a quadrilateral — four `L` segments and a `Z`. Because
`fillPath` carries **one** `rgba`, the op count is the number of **distinct colours**, not the
number of pixels, and each colour's op carries one closed subpath per pixel of that colour.

**It is expressible, and that is verified rather than argued.** The probe's own 64 x 32 orientation
raster (`quad.png`, four quadrants plus an 8 x 4 notch, five distinct colours), rotated 30 degrees
about the frame centre of the probe's own 120 x 60 pt frame:

```
quad.png 64x32 at 30 deg: ops=5 subpaths=2048 bytes=1357992
  validator=True  round-trips byte-identically=True
  reread validator=True
```

Adjacent pixels' shared edges survive the canonical 1e-4 pt rounding as **one** edge rather than two
— measured, because a lattice that drifted apart under rounding would show as hairlines:

```
adjacent pixels' shared edge survives rounding as one edge: True
  left  b=(251.5252, 100.5697)  right a=(251.5252, 100.5697)
```

**What it costs.** The `image` route's whole canonical document is 675 bytes plus its payload; the
composed one replaces the display list entirely:

| raster | distinct colours | `image` route: ops / document bytes | per-pixel quads: ops / document bytes | ratio |
|---|---|---|---|---|
| `quad.png` 64 x 32 (the probe's own input) | 5 | 1 / 675 | 5 / 1 357 992 | **2 012x** |
| 64 x 32, every pixel a distinct colour | 2 048 | 1 / 675 | 2 048 / 1 652 184 | 2 448x |
| 200 x 150 logo, 5 colours | 5 | 1 / 675 | 5 / 19 880 260 | **29 452x** |
| 200 x 150, every pixel a distinct colour | 30 000 | 1 / 675 | 30 000 / 24 199 540 | 35 851x |
| 640 x 480 photograph, every pixel distinct | 307 200 | 1 / 675 | 307 200 / ~247 803 289 † | — |
| 1600 x 1200 photograph, every pixel distinct | 1 920 000 | 1 / 675 | 1 920 000 / ~1 548 770 560 † | — |

† above 60 000 pixels the rig extrapolates linearly from the measured **806.7 bytes per pixel**
instead of serialising. Those two rows are the only estimates in this document.

Three observations, none of which was obvious before the numbers:

1. **The colour count, not the pixel count, bounds the op count** — the same lever RFC-001 §2.8
   found for patterns. It does not help here: the *byte* cost is per pixel either way, because every
   pixel still owes five path segments, and FS-08 §6.1 rule 1 puts every array element on its own
   line.
2. **The low-colour case is the worse one relative to its payload.** A five-colour 200 x 150 logo —
   which is exactly what a flipped template graphic looks like — costs 19.9 MB of display list to
   replace a payload of a few kilobytes. A photograph costs more in absolute terms and less in
   ratio. There is no input for which this is cheap.
3. **It is not the same picture, and that is the stronger objection.** FS-07 §11 pins the `image`
   op's filter — a **first-party** separable Mitchell-Netravali resample at `B = C = 1/3`
   (`src/Rendlio.Render.Png/MitchellResampler.cs`, RE-1232), evaluated onto the device grid and
   blitted 1:1 — and FS-07 §4 hands the PDF side's resampling to the consumer under a `cm`. A
   lattice of filled quadrilaterals is nearest-neighbour by construction: it discards that filter
   on both sides, and each quadrilateral is anti-aliased against its neighbours rather than with
   them. So the composed form is a *different rendering rule*, not a cheaper spelling of the same
   one. **This was not measured in pixels** — no rasteriser run was taken, because the two contracts
   above already say the filter is gone — and the RFC does not claim a seam width it has not seen.

### 2.5 Decomposition into existing ops — **fails, and the obvious encoding is a validation error**

The two levers the frozen nine offer are `save`/`clipRect`/`restore`, and the geometry of the `rect`
itself.

- **`clipRect` composes with a transform; it cannot be one.** It intersects an axis-aligned
  rectangle with the clip, which is what the *crop* construct needs (FS-03 §14.1: `a:srcRect` is
  `clipRect` + `image` over the inflated rectangle, and that is the one construct of the thirteen
  the IR can already express). It says nothing about orientation.
- **A negative-extent rect is not an unspecified flip; it is invalid.** Measured:

```
image with rect.w = -120 (the obvious flipH encoding): valid=False
  NegativeLength  pages[0].ops[0].rect.w: -120 is negative; lengths and sizes are non-negative (FS-00 §6).
image with rect.h = -60 (the obvious flipV encoding): valid=False
```

  This matters beyond the arithmetic: "reinterpret a negative extent as a mirror" is the cheap
  answer a reader reaches for, and taking it would be **loosening a validator rule on existing
  documents**, which charter hard rule 4 makes a breaking change — rung (d) — rather than the free
  win it looks like.

### 2.6 Refuse-and-report with a warning code — **already shipping, and it is the M1S contract**

FS-03 §14.1's fallback is not hypothetical: the untransformed picture in its anchor rectangle plus
one `F-IMG-picture` occurrence at `approximated` and a **W3023** naming the attribute. Recorded here so the ladder
is complete — if every route below were unaffordable, the documented answer is to keep reporting the
deviation, and no IR change in that direction either. What it costs is stated rather than implied:
eleven pictures across three of the census's 35 workbooks render mirrored the wrong way round, or
upright where they should be turned, and the report says so.

### 2.7 Payload permutation — **works for flips and quarter-turns, to a stated bound, and that is the whole measured population**

This is the finding that makes this RFC narrower than the construct, and it is stated before the
recommendation because it is the strongest argument against it.

`@flipH`, `@flipV` and `@rot` at a multiple of 90 degrees are **permutations of the sample grid** —
a mirror is an index reversal, a quarter turn is a transpose. No filter runs, no sample is
interpolated, nothing is lost. A producer that emits the permuted payload and the ordinary
axis-aligned `rect` therefore draws **the same picture**, in the frozen nine, with no IR change at
all — and producer-side workarounds are explicitly outside change control (charter §3.2: *"These
are the intended answers to 'the IR lacks X', and they need no permission."*).

**The commutation has to be derived against the raster back-end as it now stands, not against the
Skia call it used to make** (RE-1232 replaced the one with the other; §9 row 8). FS-07 §11's filter
is a first-party separable Mitchell-Netravali at `B = C = 1/3`, evaluated *onto the device grid* —
each of the rect's four edges times `dpi/72` rounded half to even, the sides being the differences
(OPEN-24) — one pass per axis, weights normalised per destination index, clamp-to-edge outside the
source, accumulation in binary64 **in ascending tap order**, then round half to even and clamp to 8
bits. Four of those five properties are symmetric under a mirror and the fifth is not:

- **The destination rect does not move at all.** The permutation lives in the payload; the `image`
  op's `rect` is the same rect it would have been. So the four-edge rounding, the device sides and
  the `SubPixelRect` test are bit-for-bit the same computation in both routes, and OPEN-24's
  provisional rule is not being asked a new question. (For a quarter turn the rect's sides *are*
  swapped — that is the rectangle §14.1's rotation about the frame centre produces, and it is the
  rectangle the matrix route would paint into as well, so again the two routes agree on it.)
- **The window mapping is symmetric.** A centre-aligned mapping sends destination index `j` of a
  mirrored source to the source coordinate that index `W - 1 - j` of the unmirrored source is sent
  to; the kernel is even and clamp-to-edge is symmetric, so the tap *set* and the tap *weights* are
  the mirror image of each other exactly.
- **The accumulation order is not symmetric, and this is the one qualification.** Summing the same
  taps in ascending order on the mirrored grid is summing them in *descending* order on the original
  — and binary64 addition is not associative, so the two sums may differ in the last bit. After
  "round half to even, clamp to 8 bits" that can move one 8-bit sample by one level, at a tie.

**So the honest statement is narrower than "exact".** The permutation route reproduces the mirrored
picture exactly in exact arithmetic, and to within a last-bit accumulation tie in the arithmetic
FS-07 §11 actually specifies. That is a bounded deviation of a kind this project reports rather than
ignores, and the accept branch would not have it (a matrix consumed by one resample has one
accumulation order). It is also **not measured in pixels** — no rasteriser run was taken, on either
route — and §10's trigger list carries it.

**And the census has nothing else in it.** All 10 transforms in the 35-template census are `@flipH`;
the single `@rot` is `16200000` — 270 degrees, `16200000 / 60000`. **Eleven of eleven** transformed
pictures in the measured real-file population are lossless permutations. Under hard rule 7 —
*"If the same bytes-on-page can be produced today, the proposal is closed by rule"* — this route
closes the op proposal for every transformed picture anyone has actually counted in a real file, and
an RFC that did not say so plainly would be arguing rather than deliberating.

**What it costs, stated so the cost can be weighed rather than waved at:**

| cost | measured or named |
|---|---|
| **A second payload per (source, transform) pair.** The permuted raster is a different `IrImage` with a different `sha256`, so content-addressed reuse is defeated once per transform | measured: a 6 144-byte payload's document grows from 8 867 to 17 399 bytes when a second copy is added (+8 532 — base64 of 6 144 bytes is 8 192, and the remaining 340 are the second `images[]` entry's own JSON) |
| **A JPEG source loses `DCTDecode` passthrough.** FS-07 §6 row 1 copies JPEG bytes verbatim; a permuted JPEG is not those bytes, so it must be decoded and re-encoded as Flate — by a decoder the producer stage did not have when this row was drafted and has had since RE-1249, which is the row below | **named, not measured — and since RE-1231 the thing it is named against is shipped rather than specified.** This row was drafted against FS-07 §6 row 1 as an FS table awaiting a child; that child landed during this RFC's review, so the passthrough is now `src/Rendlio.Render.Pdf/PdfImageXObject.cs` and `spec/fixtures/PDF/image-jpeg-passthrough`, whose golden asserts the XObject's stream is the source JPEG byte for byte. The size cost is unbounded in principle; the fidelity cost is that **our** IDCT's samples are substituted for the consumer's, which differ by up to an LSB per component — small, real, against the oracle rather than between our own back-ends, and now a *regression* of a shipped property rather than the forfeit of a planned one |
| **A producer-stage decode/re-encode pair. It exists for PNG, and since RE-1249 for JPEG too — this row has now been falsified twice, in both of its halves.** This row said the encoder did not exist, and the tree falsified it while this RFC was in review: RE-1234 landed `Rendlio.Ir.PngEncoder.Encode(DecodedImage)` — RFC 1951 **stored** deflate blocks, no ancillary chunks, no timestamp — and FS-01 §2.1 now names it normatively, retiring in as many words the *"decoded via SkiaSharp"* clause this row first cited. A PNG source therefore needs no new component: `PngDecoder.Decode`, then the permutation over `DecodedImage`'s flat `Rgb`/`Alpha` planes, then `PngEncoder.Encode` — all three in `Rendlio.Ir`, whose csproj carries no project or package reference of its own and which `Rendlio.Images` already references. A JPEG source needed a first-party **decoder** instead, and `src/` had none — and the tree falsified that half too, the same way and for a reason of its own: **RE-1249 landed `Rendlio.Ir.JpegDecoder.Decode(ReadOnlySpan<byte>, long)`**, baseline and progressive, integer IDCT, Adobe CMYK/YCCK to RGB, because FS-07 §6 row 2 needs a four-component frame's pixels for the PDF and §11 wants one decode read twice. It is in the same leaf assembly as `PngDecoder` and `PngEncoder`, so FS-00 §4 is satisfied rather than argued around and `Rendlio.Images` already holds the reference. The FS-12 clause this row cited for the opposite proposition now reads the other way in as many words — §14 item 3 says *"every image path that decodes attacker-supplied bytes is now ours"* and names `Rendlio.Ir.JpegDecoder` among them — and `PngImageDraw.DecodeJpeg` is a call to it, not to `SKCodec`. **So a JPEG source needs no new component either; what it still costs is the row above, and only that row: the forfeited `DCTDecode` passthrough and the substituted IDCT** | **measured on `5a5111d3c`, and it moved in the workaround's favour.** Determinism is satisfied rather than owed: a stored block involves no compressor, so every byte is an integer function of the samples — ADR-015 §A's answer to the class that bit this front before (FS-07 §11's RE-679 note, where one shaped run hashed differently on two platforms). Two things are still owed on **either** arm and neither is a component: `PngEncoder` has **no caller in `src/`** yet — FS-01 §2.1's transcode arm is M1S — and the permutation itself is unwritten. `JpegDecoder` is the one piece that is already called from `src/` (`PdfImageXObject.cs`, `PngImageDraw.cs`), though by neither of those two. **Both are settled since** (2026-12-29): a mirror and a quarter turn are drawn by an edited payload (FS-03 §14.1), and a JPEG keeps its `DCTDecode` passthrough and its samples, because `Rendlio.Ir.JpegEdits` moves its coefficients and decodes nothing. What this RFC is still asked for is a turn by any other angle |
| **Which of the two it costs is unmeasured, and since RE-1249 it decides less than it did.** The census counts markup, not media types, so whether the 10 flipped pictures are PNG — in which case both halves of the workaround already ship — or JPEG, which now costs the **first** of the two rows above and no longer the second, is not known | **discovery task**, named in §10's trigger list. `tools/corpus-mirror/picture-transform-census.ps1` takes any directory and would need one column |

### 2.8 Payload resampling — the general case, and why it is the route that shows

For an angle that is not a multiple of 90 degrees, no permutation exists and the payload route
becomes a **resample**: rasterise the turned picture into a new axis-aligned raster at some chosen
resolution. It is deterministic and needs no IR change, and it is wrong in a way that shows:

- It picks a DPI where the oracle picks none. Excel emits a matrix over the *original* samples, and
  a PDF consumer resamples at the zoom the reader is actually at; a baked raster is fixed at
  whatever the producer chose, and is soft at every higher zoom.
- It resamples twice. The baked raster is a resample of the source, and the consumer then resamples
  *that* into the destination rectangle — so a 30 degree rotation acquires the edge artefacts of two
  filters where the oracle has one.
- The bounding box grows. FS-03 §14.1: the painted quadrilateral's axis-aligned bounding box may
  exceed `frameRect` on both axes, so the baked raster must cover the enlarged box and carry
  transparent margins — which turns a JPEG into an alpha-bearing PNG even when nothing about the
  picture wanted alpha.

This is Route 2 as the record states it, and the record's verdict on it stands: *"the fallback if
change control refuses, not the first choice."*

### 2.9 What is measured, what is named, and what is neither

Four facts this RFC deliberately does not assert, because nobody has taken them:

1. **The media types of the census's 10 flipped pictures** (§2.7's last row). **It still decides
   more than any other unmeasured thing in this document, but it decides less than it did when this
   paragraph was written, because one of the two things it was weighing has since been built.** Since
   `Rendlio.Ir.PngEncoder` landed, a PNG source costs the workaround no new component at all; since
   `Rendlio.Ir.JpegDecoder` landed in RE-1249, neither does a JPEG one, and FS-12 §14 item 3 — which
   this paragraph cited as not wanting a first-party JPEG decoder — now names that decoder as one of
   the six it fuzzes. What one JPEG among the ten still costs is the one of the two that cannot be
   built back: — since RE-1231 — the `DCTDecode` passthrough that back-end now ships, because a
   permuted JPEG is not the bytes row 1 copies. §11 books it and discounts it, which favours this
   RFC's own recommendation. One column added to a census script separates the two answers, and it
   is the cheapest consequential measurement this document names.
2. **The pixel difference between a composed quad lattice and a resampled `image`** (§2.4
   observation 3). The contracts say the filter is gone; how much that shows was not rasterised.
3. **The order `@rot` and a flip compose in** on one picture carrying both. FS-03 **OPEN-55** holds
   it open — *"§14.1 states each alone because each was measured alone, and the order the two
   compose in is not stated anywhere"* — and this RFC does not assume it. A matrix field is neutral
   on the question: the producer composes whatever order OPEN-55 settles into the six numbers, and
   the IR never learns there was an order. FS-19 §3 has already chosen **flip, then rotate** for a
   *shape*, and it now records that as **measured rather than disposed**: RE-1242 observed it on
   Excel for a flip composed with **a multiple of 90 degrees**, on two arms that fail differently
   under the wrong order, and FS-19 **OPEN-2** is resolved in that band alone — `approximated` +
   **W4216** now covers only the non-right-angle case. Two things follow, and they pull opposite
   ways. The measured band is exactly the census's — the single `@rot` is 270 degrees — but it was
   measured on a **shape** and not on a **picture**, so FS-03 OPEN-55 still governs here and this
   RFC continues not to assume the order. What has fallen is the cost of settling it: the probe that
   settled the shape exists, and one more sheet carries it to a picture. **That sheet was taken on
   2026-12-29** (RE-1857): at a quarter turn a picture composes as a shape does, flip, then rotate, and
   OPEN-55 is closed for that band. What follows for this RFC is nothing: the six numbers are the
   producer's.
4. **A group's `a:xfrm` composing with a member picture's** — FS-03 OPEN-55 again, and 82 of the
   census's 150 pictures sit inside an `xdr:grpSp`. Also neutral on the delta, for the same reason,
   and measured in the same run: each box about its own centre, the innermost first (FS-19 §9.1).

### 2.10 Verdict on composition

**Split, and the split is the whole of this RFC's difficulty.**

- For **flips and quarter-turns** composition **succeeds** — exactly in exact arithmetic, and to
  within §2.7's last-bit accumulation tie in the arithmetic FS-07 §11 specifies — at the cost of
  §2.7's table.
  Hard rule 7 closes the op proposal for that subgroup by rule, and this RFC writes the workaround
  down (§11) whichever way the decision goes.
- For **any other angle** composition **fails**: per-pixel quadrilaterals are expressible but cost
  2 012x to 29 452x and discard the resampler both back-ends' contracts pin (§2.4); pre-resampling
  substitutes two filters for the oracle's zero (§2.8); and no other route exists.

Hard rule 2's bar is that the proposer must have *"written down why each concrete alternative
fails"*, and that *"it would be inelegant"* is not a failure. Against the three failures actually
available to a proposer here — fidelity loss, unrepresentable geometry, and pathological output size
— the arbitrary-angle case meets the first and the third, and the quarter-turn case meets none of
them. That asymmetry is what §11 is a recommendation about rather than a conclusion.

**Does hard rule 7 close this by rule, as it closed RFC-001?** The question has to be met head-on,
because §2.7 hands the objection to the reader. The rule is in two sentences and they are not the
same test:

> **Semantic uniqueness.** No new op or field may express what the existing nine already express at
> acceptable cost. If the same bytes-on-page can be produced today, the proposal is closed by rule,
> with the workaround written down.

- **For flips and quarter-turns, it closes.** The same bytes-on-page *can* be produced today —
  exactly, by permutation — so no field may be justified on that subgroup, and the workaround is
  written down (§11). That is binding, and this RFC does not ask for relief from it.
- **For any other angle, it does not, and the reason is the phrase "the same".** What §2.4 produces
  today is not the same bytes on page: it is a nearest-neighbour lattice with the pinned resampler
  discarded (FS-07 §11) and each quadrilateral anti-aliased against its neighbours. A cheaper
  spelling of one rendering would close the proposal; a different rendering is what the rule's first
  sentence calls failing the cost test, at 2 012x to 29 452x.

**So the proposal that survives rule 7 is narrow, and its population is currently one authored probe
sheet and zero census workbooks.** An RFC that hid that behind the census's 11 transforms would be
arguing; the recommendation in §11 is made in full view of it, and §10's first trigger is the
measurement that would change it.

---

## 3. Composition workshop record (protocol step 2)

**Date/thread:** 2026-12-03, `RE-1299`, this document.

**Participants (>= 1 per active lane) — and the honest statement about who was in the room.** Step 2
requires the proposer plus at least one member of *each other active engine lane*. Filled from the
source of record rather than from intent, re-checked on this date rather than copied from RFC-001:

| Lane | Staffed? | Evidence (ops repo, 2026-12-03) | In the room |
|---|---|---|---|
| P1 Sheets (also the emitter maintainers today) | yes | the only lane with code in `src/` | yes — proposer |
| P3 Words | **no** | ops `docs/PROJECTS.md` §5 reads `**Assigned team: ____**`; `docs/FS-WORDS/` still holds `FSW-00-scope.md` + `README.md` and none of the 12 chapters | no lane exists to attend |
| P4 ODS | **no** | ops `docs/PROJECTS.md` §6 reads `**Assigned team: ____**`; `docs/FS-ODS/` holds `FSO-00-scope.md` + `README.md` | no lane exists to attend |
| P6 Slides | **no** | ops `docs/PROJECTS.md` §8: *"Status: **DORMANT.**"* | no lane exists to attend |

**This matters more here than it did for RFC-001, and the difference is the outcome.** RFC-001
closed at rung (b), which binds no lane to anything, and said so. This document recommends rung (c),
which *is* an obligation on every lane: an accepted addition is a family-wide event (charter §6),
and hard rule 5 requires every consumer to handle it before it is done. A single lane cannot sign
that for three absent ones, and hard rule 9 is unambiguous — *"silence is never approval"*. §11
therefore escalates rather than accepting.

**Two facts about the absent lanes were checked rather than assumed, because they bear on parity:**

- `docs/FS-WORDS/FSW-00-scope.md` §2 reserves chapter **6, floating objects** and chapter **9, the
  DrawingML/theme module charter (shared with Slides)**, both *"not authored"*. A rotated or mirrored
  picture in a `.docx` or a `.pptx` is the same `a:xfrm/@rot`/`@flipH` markup this RFC is about,
  read by the same planned module. So the question is not Sheets-shaped: whatever is decided here is
  the family's answer for three formats, and two of them have not written their chapter yet.
- Neither `docs/FS-WORDS/` nor `docs/FS-ODS/` contains any chapter text at all, so no lane is being
  asked to accept a construct it has already specified around — and none is being asked to *drop*
  one either.

**Outcome:** composition **partially succeeds** — a workaround exists and is written down (§2.7,
§11), and it covers the measured population but not the construct. That is neither of the two
outcomes step 2 anticipates, and the RFC says so rather than rounding it to whichever is convenient.
Step 3 (shape the addition) is executed in §4 on the residual; step 4 (per-lane sign-off) cannot be
executed at all (above); step 5 does not start.

---

## 4. Exact proposed IR delta

Two shapes were drafted. They are not variants of one proposal: they land on different rungs of the
ladder, and that is the first thing to decide.

### 4.1 Recommended — one additive optional field, `matrix`, on `image`

**FS-08 §3.1's row, as it would read after the change:**

| `op` | Fields | Semantics |
|---|---|---|
| `image` | `imageId, rect, matrix?` | Draw image scaled into rect (aspect handled upstream), then map every point of the placed image through `matrix`. `matrix` is an affine `[a b c d e f]` in IR space (pt, top-left origin, +y down): `x' = a*x + c*y + e`, `y' = b*x + d*y + f`. Absent means the identity |

**The record (`src/Rendlio.Ir/IrOp.cs`):**

```csharp
public sealed record IrImageOp(int ImageId, IrRect Rect, IrMatrix? Matrix = null) : IrOp
```

**The supporting shape (`src/Rendlio.Ir/IrShapes.cs`), beside `IrRect`:**

```csharp
public readonly record struct IrMatrix(double A, double B, double C, double D, double E, double F);
```

**JSON.** `"matrix": [a, b, c, d, e, f]` — six numbers, each on its own line (§6.1 rule 1), in
declaration position **after `rect`**. An array rather than a six-key object, because `dash` is
already an array of numbers and six key strings per op would be paid on every transformed picture
for nothing. Written **only when it is not the identity** (§6.1 rule 2), which is what makes the
change additive in the sense rung (c) requires.

**The identity test is applied to the ROUNDED entries, after §6.1 rule 6 — and this has to be
pinned, because `matrix` is the first optional field whose default is a value rather than an absence
or an enum token.** `dash`, `cap` and `join` cannot raise the question: a null, a `butt` and a
`miter` are not arithmetic. A matrix is, and the two readings differ on a document a producer can
actually meet. `a:xfrm/@rot="1"` is a legal OOXML value — one sixtieth-thousandth of a degree — and
its matrix is not the identity before rounding (`sin` is about 1.7e-8, and the centre-rotation
translations are of order 1e-6 pt) and is exactly `[1, 0, 0, 1, 0, 0]` after it. A producer testing
before rounding writes the member; one testing after omits it; the two canonical documents differ in
bytes for one picture, which is precisely what §6.1's "Exactly one form per document" forbids. The
rule is therefore: **round first, then compare against the identity, then write or omit** — the same
ordering §5 item 4 pins for the half-turn's `-0`, and for the same reason.

**Validator rules added (FS-08 §7) — two, not three:**

| Check | Finding |
|---|---|
| all 6 entries finite, non-NaN | `NonFiniteValue` — the existing code, with the new fields added to the walk |
| `a*d - b*c` is non-zero | `SingularMatrix` — a degenerate matrix collapses the picture to a segment, which no anchor Excel writes can produce (a zero-extent shape is refused by its own object model, FS-03 OPEN-49) and which an emitter would have to decide what to do with |
| `irVersion` accept-set widened from `{1.0}` to `{1.0, 1.1}` | replaces the current hard pin; charter §9 finding 2, measured in §8 |

**Arity is the reader's, and cannot be the validator's.** An earlier draft of this section listed an
`InvalidMatrixLength` validator finding; with `IrMatrix` a `readonly record struct` of six doubles,
the in-memory form has six entries by construction and the validator could never raise it. A wrong
length exists only in the JSON, so it is a reader failure — below.

**Reader strictness (FS-08 §6.1 rule 5).** `matrix` is a known member from 1.1 onward; a six-element
array of numbers is the only accepted form, and a **wrong length**, a non-number element or a nested
container is a hard failure (`IrFormatException`), exactly as every other closed shape in the reader
is. An **absent** `matrix` takes its documented default, the identity, which is the rule §6.1 rule 5
already states for `title`, `dash`, `cap` and `join`.

**Why the matrix is on the op and not in the graphics state.** FS-03 §14.1's fourth measured rule is
*"A frame is drawn whole under a per-page clip"* — the same matrix relative to the sheet on every
page the frame reaches, with a different clip each time (record §4.3: the `break` page draws the full
`[161.95 0 0 83.566 151.7 ...]` twice and takes half of it with `re W* n` each time). A matrix
carried by the op satisfies that by construction: `clipRect` stays axis-aligned in page space, the
image's matrix is in page space, and neither has to be defined in terms of the other. A matrix
carried by `save`/`restore` would immediately owe an answer to *"is the clip transformed too?"*,
which is a new specification surface with no construct asking for it.

**What this does NOT let a producer do, deliberately.** It transforms an `image` and nothing else.
Rotated cell text stays FS-08 §3.2's glyph-by-glyph pre-positioning; a rotated shape stays FS-19
§2's *"the IR has no transform, so the points are already in page coordinates when they reach
`fillPath`/`strokePath`"*; charts stay pre-flattened. Those three are not workarounds awaiting
relief — a path and a glyph run can be pre-transformed **exactly**, because their geometry is a list
of coordinates. Only a raster cannot, because its geometry is a sampling grid. **That is the entire
argument for why this field is narrow and why it is needed**, and it is also why the "pay once,
serve everything" framing does not survive contact with FS-19: the other constructs have already
paid, for free.

**The one honest cost of the shape.** `a`, `b`, `c` and `d` are dimensionless, and FS-08 §6.1 rule 6
rounds every double half-to-even at 1e-4. On a length that is 1e-4 pt; on a direction cosine it is
an angular quantum of about 1e-4 rad in the worst case, so a corner of a 120 pt frame can land up to
about 0.007 pt from the ideal — 0.03 px at 300 dpi, and proportional to the frame, so a 14 400 pt
frame would be 0.8 pt. This is a fidelity bound against the *ideal* angle, **not** a disagreement
between implementations: both back-ends read the same six rounded numbers, so FS-08 §1's
pixel-identity is untouched and the determinism guarantee is unchanged. It is stated because it is a
bound this process should decide on rather than discover later, and because the alternative shape
that avoids it is worse (below).

**The alternative payload that was drafted and rejected:** `rotationDeg` plus `flipH`/`flipV`
booleans. It rounds exactly at 90 degrees, and it fails FS-08 §2 rule 1 — the emitter would have to
*build* the matrix, i.e. make a decision, and the two back-ends would have to build it identically
from prose. It also bakes an OOXML reading into an IR whose first design rule is *"flat and dumb...
no cell references, no styles"*, and it would have to answer FS-03 OPEN-55's composition order in
the IR, which the matrix form never asks.

### 4.2 Rejected — a general `transform` op

The other shape the record names. It is rejected, and the grounds are the ladder rather than taste:

1. **It is rung (d), and rung (d) is steering-group only.** RFC-001 §4.1 resolved charter §9 finding
   3 with effect beyond itself: *"a new op is a major bump — rung (d), steering group, never a team
   decision at any level of consensus"*, because FS-08 §2 rule 4 defines additivity by **kind**
   (*"additive fields bump minor; anything else bumps major"*) and calls an op-table change *"a
   plan-level event, never a refactor"*. An additive **field** remains rung (c). So the two shapes
   are not two designs; they are two different processes.
2. **It changes two existing ops' semantics, which is rung (d) a second time.** FS-08 §3.1 defines
   `save` as *"Push graphics state (clip only — IR has no transforms)"* and `restore` as its pop. A
   stateful transform makes both of them carry a matrix, which is charter hard rule 4's *"changing
   the canonical serialization of an existing shape"* territory and not additive under any reading.
3. **It costs a tenth arm in every exhaustive switch.** The `IrOp` hierarchy is deliberately closed
   (`private protected` constructor), and **five** sites switch over it naming `IrImageOp` today —
   `IrCanonicalJsonWriter.cs:180`, `IrValidator.cs:191`, `IrPlayback.cs:161`,
   `PngRasteriser.cs:465` and `PdfExtGStateTable.cs:213` (`AlphaOf`, a switch *expression* whose
   `_ =>` arm carries the same "outside the frozen nine" message as the other four, and which
   `PdfExtGStateTableTests.Collect_reads_the_alpha_of_every_colour_bearing_op_of_the_closed_hierarchy`
   guards by counting the hierarchy by reflection). Each has a fail-fast arm that exists precisely
   to catch a tenth op. A field adds a branch inside one arm and leaves the reflection guard
   untouched, because it adds no record; an op adds an arm to all five plus the parser's token
   table, and moves the guard's count.
4. **It widens the language past the problem.** A stateful matrix would let a producer transform
   text and paths, which §3.2 forbids and §4.1's last paragraph explains is unnecessary. Nothing in
   this construct asks for it.

### 4.3 What this RFC does not propose

No change to `IrRect`'s non-negativity (§2.5), no new op, no change to the path language, no change
to the `images[]` envelope or to `IrImage`, no relaxation of the reader, and no change to
`clipRect`. The crop construct needs nothing: FS-03 §14.1 already expresses it as `clipRect` +
`image` over the inflated rectangle, and that stays true with or without this field.

### 4.4 The FS amendments, section by section

The list the accept branch owes, named so it can be costed rather than discovered. Nothing below is
edited by this change window.

**`docs/FS/FS-08-layout-ir.md`:**

| § | What the amendment says |
|---|---|
| **§2 rule 4** | `irVersion` is `1.1`; the freeze sentence keeps its force and gains the one accepted additive field, with the pointer to this RFC. The rule's own arithmetic is unchanged — this is the additive-field path it already describes |
| **§3** | `IrImage`/`DocumentIr` unchanged; the `IrVersion` comment moves from `"1.0"` to `"1.1"` |
| **§3.1** | the `image` row's **Fields** and **Semantics** cells (§4.1's table row); the supporting-shapes block gains `IrMatrix`; the closed-hierarchy paragraph gains the new constructor parameter and keeps its sentence that *"only these nine sealed records exist and consumers can switch over them exhaustively"*, which this change does not touch |
| **§3.2** | *"No transforms/rotation matrices"* is narrowed: no transforms **except the `image` matrix**, with the reason (a raster's geometry is a sampling grid, a path's is a coordinate list) and the two sentences about rotated text and pre-flattened charts left standing unchanged |
| **§4** | unchanged — colour is untouched |
| **§5** | unchanged — z-order is untouched; a transformed picture is still one frame inside its own `save`/`clipRect`/`restore` at layer 7 |
| **§6** | the bullet list gains nothing; the matrix is doubles like every other number |
| **§6.1 rule 2** | `matrix` joins `dash`, `cap` and `join` in the write-only-when-non-default list, with the identity named as its documented default |
| **§6.1 rule 5** | `matrix` joins the absent-member default list |
| **§6.1 rule 6** | one sentence: the six entries round by the same algorithm, and `a`/`b`/`c`/`d` are dimensionless, so the quantum is angular rather than metric (§4.1's bound) |
| **§7** | **two** rows added to the checks table — `SingularMatrix`, and the existing finiteness check extended over the six new numbers; the `irVersion` row's accept-set changes from the frozen `1.0` to `{1.0, 1.1}`. Arity is not a validator rule (§4.1: a `readonly record struct` of six doubles cannot have five), it is a reader failure and belongs in §6.1 rule 5's strictness sentence |
| **§8** | unchanged — `--emit-ir` describes a surface whose shape does not move |
| **Fixtures** | one new row, `IR/image-matrix`, carrying the identity-absent case, a flip, a quarter turn, an arbitrary angle, the half-turn's `-0` spelling (§5 item 4), and **a matrix that is the identity only after rounding** — the `@rot="1"` case of §4.1, which is the fixture that makes the round-then-compare ordering assertable rather than merely written down |
| **Open decisions** | nothing to open; nothing to close (FS-08 has never carried a row for this — the construct's open rows are FS-03's) |

**Other modules a reader arrives from (FS-00 §15 rule 3):**

| where | what the amendment says |
|---|---|
| **FS-03 §14.1** | the sentence *"Rotation and flip cannot be rendered faithfully against the IR as frozen"* is replaced by the rule: the producer composes `@rot` and the flips into one matrix about the frame box's centre and emits it on the `image` op; the `approximated` fallback narrows to the cases that stay unreachable (OPEN-55's composition order, if it is still open) |
| **FS-07 §3** | the Image compensation line — `cm = [w 0 0 -h x (y+h)]` — becomes that matrix **composed with** the op's, in a stated order, under the page's own `1 0 0 -1 0 H cm` |
| **FS-07 §4** | the Image row's operator sequence `q  w 0 0 -h x y+h cm  /Im<id> Do  Q` becomes the composed `cm` |
| **FS-07 §6** | unchanged for encodings; one sentence that a transform does not re-encode, which is what makes DCT passthrough survive a rotation |
| **FS-07 §11** | **the largest of these, and not a wrapper around the existing call.** Since RE-1232 the row evaluates its own separable Mitchell-Netravali onto the device grid and hands Skia an identity 1:1 blit at `SKFilterMode.Nearest`, deliberately, so that no float sampling stage Skia dispatches by CPU feature can reach the output bytes (FS-00 §3 R4). A rotation therefore goes **inside** `MitchellResampler`, not around it: the row states a general-affine resample, and the separability the two-pass band rests on does not survive one. §9 row 8 is where that is priced |
| **FS-07 OPEN-24** | gains a rotated arm, or is superseded. The rule in force is "each of the rect's four edges times `dpi/72` rounded half to even, and the sides are the differences" — an axis-aligned sentence with no meaning for a rotated destination, and the row is provisional already |
| **FS-07 OPEN-25 / FS-12 §11.2** | `MitchellResampler.BudgetBytes` holds the band and the two tap tables against `RENDLIO_MAX_IMAGE_PIXELS x 4`. A rotation's destination is the bounding box of the turned quadrilateral, which FS-03 §14.1 says "may exceed `frameRect` on both axes", and a non-separable resample's working set is not a band — both halves of that arithmetic are restated by the accept branch |
| **FS-19 §3** | one sentence that shapes keep their pre-transformed points and do **not** use the field, so a reader of FS-19 does not infer a second mechanism |
| **FS-01 §2.1** | unchanged — the payload rule is untouched, which is the point of the matrix route |
| **`spec/features.yaml` + FS-09** | a feature row for the transformed picture, because the construct can be **partial** (charter blast-radius row 11): a matrix-capable emitter still owes an `approximated` entry while FS-03 OPEN-55 leaves the flip-and-rotate composition order unstated. The id and the `W`-code are the implementing change's to allocate against FS-01 §2.1's `F-IMG-picture`, not this RFC's to invent |

---

## 5. Effect on canonical JSON bytes

1. **Do the bytes of any document legal today change?** **No.** Every document legal under 1.0 has
   no `matrix` on any `image` op, the field is written only when it is not the identity (§6.1 rule
   2), and no other key order, default or number rule moves. The one byte that changes in a
   *re-emitted* document is `irVersion`, and only for a producer that opts into 1.1 — a 1.0 producer
   emitting a 1.0 document is byte-identical before and after. This is the additivity test rung (c)
   states, and it passes.
2. **Key order / declaration position.** `matrix` follows `rect` in `IrImageOp`'s declaration, so it
   is written after `rect` — §6's *"object keys in the exact order defined by the records"*.
3. **Optional field, documented default, write-only-when-non-default — and the test is applied
   AFTER rounding.** The default is the identity `[1, 0, 0, 1, 0, 0]`; a producer that computes the
   identity must omit the member, and a writer that emitted it would produce a second spelling of
   one document. That is the rule §6.1 rule 2 already enforces for three fields, and it is why this
   delta is additive rather than merely small. What those three fields cannot settle, because their
   defaults are an absence and two enum tokens, is **when** the comparison happens: §4.1 pins it to
   the rounded entries, because `@rot="1"` produces a matrix that is not the identity before §6.1
   rule 6's 1e-4 half-to-even and is exactly the identity after it, and the two orderings would
   write two byte-different documents for one picture.
4. **Interaction with the number rules.** The six entries round half-to-even at 1e-4 on the binary64
   value, are written positionally, and normalize `-0` to `0` — the same algorithm as every other
   double, with §4.1's consequence: the quantum is angular on four of the six and metric on two.
   **One spelling trap is worth pinning in the amendment.** A rotation's entries are
   `[cos, sin, -sin, cos]`, so at a half turn the third entry is `-sin(pi)` — a *negative* zero once
   the producer's `1.2246e-16` has rounded to `0`. §6.1 rule 6 normalizes `-0` to `0` **after**
   rounding, so the canonical form of a half turn is `[-1, 0, 0, -1, e, f]` and never carries a
   signed zero. Both back-ends read the same thing either way; the rule is what makes it one thing,
   and a port that normalized before rounding would write the other.

---

## 6. Effect on golden fixtures and corpus baselines — with counts

| Artifact class | Path | Count on `c94c2d132` | Invalidated | Needing regeneration |
|---|---|---|---|---|
| IR goldens (`expected.ir.json`) | `spec/fixtures/*/` | **49** | **0** | 0 |
| — documents carrying an `image` op, of all classes | `IR/zorder-standard/expected.ir.json` (1 op), `PNG/image-resample/input.ir.json` (5), `PDF/image-jpeg-passthrough/input.ir.json` (3), `PDF/image-png-alpha/input.ir.json` (2) | **4** | **0** | 0 |
| Emitter fixture inputs (`input.ir.json`) | `spec/fixtures/PDF/`, `spec/fixtures/PNG/` | **16** | **0** | 0 |
| **Byte-exact PDF goldens over a drawn image** — `expected.pdf.sha256` and `expected.content.txt`, the pair | `PDF/image-jpeg-passthrough/`, `PDF/image-png-alpha/` (RE-1231) | **2 pairs** | **0** | 0 — *conditionally; see below* |
| Non-canonical IR inputs | `spec/fixtures/IR/roundtrip-minimal/` | 1 | **0** | 0 |
| Text-front IR goldens (`*.runs.ir.json`, `*.decorations.ir.json`) | `spec/fixtures/TXT/` | **5** | **0** | 0 |
| Corpus baseline | `spec/corpus-baseline.json` | 1 file, **0 entries** | **0** | 0 |
| New goldens the accept branch owes | `spec/fixtures/IR/image-matrix/` | 0 | — | **1 new** |

Commands, not just the numbers — every one re-run verbatim on `c94c2d132`:

```bash
git ls-files 'spec/fixtures/*/*/expected.ir.json' | wc -l            # -> 49
grep -rl '"op": "image"' spec/fixtures/                              # -> 4 files (see the table)
grep -c '"op": "image"' spec/fixtures/PNG/image-resample/input.ir.json               # -> 5
git ls-files 'spec/fixtures/*/*/input.ir.json' | wc -l               # -> 16
git ls-files 'spec/fixtures/TXT/*/*.ir.json' | wc -l                 # -> 5
git ls-files spec/fixtures | awk -F/ 'NF>=5 {d=$3"/"$4; if(!(d in s)){s[d]=1;n++}} END{print n}'   # -> 278 fixture dirs
python -c "import json;print(len(json.load(open('spec/corpus-baseline.json'))['entries']))"        # -> 0
```

Re-taken after the branch was rebased across RE-1232 and then RE-1231 (§1): `image` reached a
fixture tree that had none when this RFC was first drafted, and reached it twice. Three of those six
numbers moved with the first replay and the same three moved again with the second.

**Every count in this section is stamped with the commit it was read on rather than written as
"today", and that is a deliberate correction to how it was first drafted.** A count written in the
present tense is a claim this document cannot keep: it went false three times while this RFC was in
review, once per replay, each time reported as a defect and fixed as one. Stamped, the same numbers
are provenance — a fact about `c94c2d132` that no later commit can falsify — and the section loses
nothing, because **what §6 actually argues is a rate, and a rate needs dated points rather than one
current one.** Here are five, and the four read off this tree are each stamped with the commit they
were read on, each of them an ancestor of this branch: RFC-001 counted **83** fixture directories;
`5170aecd6` — the tree this RFC was drafted against, identified independently by §7's drafting
figures (`Rendlio.Ir` 21 `.cs`, `Rendlio.Render.Pdf` 26, no `Rendlio.Images` at all), which are that
commit's exactly — had **272**; `ceb8f0db4`, **276**; `c94c2d132`, **278**, the two added in that
step being `PDF/image-jpeg-passthrough` and `PDF/image-png-alpha` themselves, which is the row
above; and `74f31f7e0`, **47 commits and 58 minutes later**, **279** (`CHT/chartex`).

Between the first and the last of those four stamps the tree gained **seven** fixture directories
and lost none, and **six of the seven are picture fixtures**, each quoted from its own README:
`IMG/dangling-blip` (FS-01 §2.1's byteless picture), `PDF/image-jpeg-passthrough` and
`PDF/image-png-alpha` (FS-07 §6's rows, the byte-exact pair of the row above),
`PNG/image-resample` (FS-07 §11's `Image` row) and `SEC/image-100mp` / `SEC/images-count`
(FS-12 §11's two image caps) — against one `CHT/chartex`. The blast radius of an IR change is not
merely large, it is measurably still growing, and across this document's own review it grew
almost entirely on pictures — which is an argument for deciding this now either way, and is not
an argument for deciding it *yes*.

**"Invalidated" is 0 in every row, and that is the claim rung (c) has to make.** For the
canonical-JSON rows it holds for a mechanical reason rather than by luck: a document that carries no
`image` op cannot be touched by a field on `image`, and **all four** documents that do —
`IR/zorder-standard`'s one op, `PNG/image-resample`'s five, `PDF/image-jpeg-passthrough`'s three and
`PDF/image-png-alpha`'s two — carry no transform, so every one of those eleven matrices is the
identity, and §4.1's write-only-when-non-default rule means none is written. A fifth has joined them
since: RE-1248's `IMG/anchored-pictures`, seven ops, every one untransformed for the same reason —
its 30° `Turned JPEG` is drawn by FS-03 §14.1's documented fallback — so the field leaves it
byte-identical too, and that one op moves only when an emitter starts writing the turn, which is the
change its README already names.

**For the byte-exact PDF pair the 0 is a *condition on the accept branch*, not a mechanical fact,
and that distinction is new with RE-1231.** Those two fixtures pin an emitted content stream as a
string and its whole file as a SHA-256 — and between them they pin **four** placement matrices and
**two** XObject names rather than one shared spelling, because each file draws twice:

| `expected.content.txt` | first draw | second draw |
|---|---|---|
| `PDF/image-jpeg-passthrough` | `:5` `72 0 0 -72 18 96 cm`, `:6` `/Im0 Do` | `:9` `36 0 0 -36 108 60 cm`, `:10` `/Im0 Do` |
| `PDF/image-png-alpha` | `:5` `84 0 0 -84 18 108 cm`, `:6` `/Im0 Do` | `:9` `84 0 0 -84 114 108 cm`, `:10` `/Im1 Do` |

`:1` of each file is the FS-07 §3 page flip `1 0 0 -1 0 144 cm`, written by
`PdfContentWriter.cs:187`, whose doc comment at `:156` calls that member *"the only place it is
written"* — a different member from the one §4.1 changes, though the digest covers its bytes with
everything else. The accept branch replaces `PdfContentWriter.PlacementMatrix(rect)` with a
composition, so the 0 holds if and only if composing the identity reproduces **all four matrices —
twenty-four operands at four emission sites across two files — in the same spelling**. It does, and
the mechanism is already in the tree rather than owed: `PdfOperands.Coordinate` rounds half to even
at `CoordinateDecimals = IrJson.CanonicalDecimalPlaces` — **the same 1e-4 grid §4.1 puts on the
field itself** — returns the shortest round-trip form, and normalises `-0` to `0`. Every operand
the pair pins is integral on that grid, so `72.0` stays `"72"` and `-84.0` stays `"-84"`; and the
**eight** composed zero shears — two per matrix — stay `"0"` where `PlacementMatrix`
(`PdfContentWriter.cs:1316`) writes that literal today. **The row is stated as a condition anyway,
because a blast-radius table that records a green outcome without its premise is how a later branch
loses it**: an accept branch that formatted the composed matrix any other way would move two
shipped digests while drawing exactly the same pixels.

Two rows are worth watching on the accept branch even so. `PNG/image-resample` is the fixture
RE-1232 pinned the raster `Image` row with, and §9 row 8's rewrite of that row is the one change in
this proposal that could move a *pixel* golden rather than a canonical-JSON one. The PDF pair is the
one that could move a *byte-exact document digest*, which is a second artifact class this table had
no row for until RE-1231 landed it.

**What has changed since RFC-001, because the charter's §1.4 timing argument is about exactly this.**
That RFC counted **2** IR goldens out of 83 fixture directories, and no baseline tree at all. On
`c94c2d132` it is **49 goldens out of 278 directories**, plus 16 emitter inputs and 5 text-front
goldens, and `spec/corpus-baseline.json` exists (empty). The blast radius of an IR change has grown
at roughly the rate the charter predicted, and the last of the dated points above shows it still
growing.

---

## 7. Effect on every engine — the parity table

Filled from the source tree, per charter §9 finding 7. *"Can it produce this construct?"* means: can
it emit a picture turned or mirrored the way the source states it?

| Engine | Status (evidence, 2026-12-03, read off `c94c2d132`) | Can it produce this construct today? | Must it change? | Impact |
|---|---|---|---|---|
| P1 Rendlio Sheets | the only lane with code. `src/Rendlio.Ir/` **25** `.cs` (21 when this RFC was drafted; the four RE-1234 added during its review are the three raster decoders and the `PngEncoder` of §2.7's third row — and RE-1249 makes it **26**, adding `JpegDecoder.cs` after the commit this column is read off, which is the other half of that same row), `Rendlio.Layout/` 115, `Rendlio.Render.Pdf/` **28** (26 at drafting; RE-1231 added `PdfImageXObject.cs` and `PdfImageReport.cs` during this RFC's review), `Rendlio.Render.Png/` 12, and a `Rendlio.Images/` (1) that did not exist when this RFC was drafted — the emitters that were empty scaffolds at RFC-001 are written, and `image` is now implemented on **both** of them: `PngRasteriser.cs:465` draws it (RE-1232) and `PdfSharpEmitter.cs:918` draws it (RE-1231). FS-07 **OPEN-7** says so in its own words — *"Resolved for BOTH back-ends"* | **No, on either.** Both back-ends draw an *untransformed* `image` faithfully; **neither** draws a transformed one, and FS-03 §14.1's fallback reports it | **Yes, on accept, and asymmetrically** — the PDF side composes into a `cm` it already writes (FS-07 §3, `PdfContentWriter.cs:627`), which is one operand expression plus two byte-exact goldens to keep green (§6); the raster side must put the rotation *inside* §11's first-party resampler rather than around it | the whole of §9's table, and row 8 is where the asymmetry is priced |
| P3 Rendlio Words | spec-now, **no assigned team**; `docs/FS-WORDS/` = `FSW-00-scope.md` + `README.md`. Chapters 6 (floating objects) and 9 (DrawingML/theme, *shared with Slides*) are reserved and **not authored** | n/a — no code | **No, and this is the asymmetric row.** On accept it inherits the field and its chapter 6 can state a faithful rotation; on reject its chapter 6 inherits §2.7's workaround and §2.6's fallback | a rotated picture in a `.docx` is the same `a:xfrm` markup. The lane cannot sign for itself, which is §3's and §11's problem, not a technical one |
| P4 Rendlio ODS | spec-now, **no assigned team**, blocked on a counsel precondition; `docs/FS-ODS/` = `FSO-00-scope.md` + `README.md` | n/a — no code | No | ODF's `draw:frame` carries its own rotation; the same reasoning reaches it, unwritten |
| P6 Rendlio Slides | **DORMANT** (ops `docs/PROJECTS.md` §8), spec-blocked on P3's DrawingML chapters | n/a — no code | No | a rotated picture on a slide is not an edge case of PresentationML; it is ordinary. Recorded because the DrawingML module is explicitly shared, so this decision reaches a format whose lane cannot attend |

FS-08 §2 rule 4 requires parity across all implementations *"present and planned"*. **On the accept
branch that demonstration is possible but not complete today**: the one present implementation can
emit and read the field — on one of its two back-ends by writing new code and on the other by
generalising shipped code (§9.1) — and the three planned ones inherit it with no code to migrate,
but "inherit" is a statement about empty directories, which is exactly the structural bar RFC-001
§4.1 ground 3 identified for the op path and which applies, more weakly, to a field. It is weaker because
a field costs an absent lane nothing to implement later (it is a parameter on an op it must
implement anyway) where an op costs it a new construct; it is not zero, because hard rule 5 —
*"every consumer, or no one"* — is a promise those lanes will inherit without having made it.

---

## 8. Backward-compatibility analysis

| combination | result | mechanism |
|---|---|---|
| **new reader, old (1.0) document** | legal, unchanged bytes | `matrix` absent takes the identity; `irVersion` `1.0` stays in the widened accept-set |
| **old reader, new (1.1) document with no transform** | **rejected — by the validator, not the reader.** The document parses (version checking is the validator's job, §6.1 rule 5) and then fails `UnsupportedIrVersion` | measured below |
| **old reader, new (1.1) document carrying a `matrix`** | **rejected at parse**, by `IrFormatException`, before the validator is reached | FS-08 §6.1 rule 5: unknown members are a hard failure. This is the correct failure: a reader that skipped an unknown member would draw the picture unrotated and call it faithful |
| **new reader, new document** | legal | — |

**The `irVersion` gate, re-measured on today's tree rather than quoted from RFC-001.**
`IrValidator` compares by ordinal equality to `IrJson.IrVersion = "1.0"`:

```
a "1.1" document: parses=True (irVersion=1.1); validates=False
  UnsupportedIrVersion  irVersion: '1.1' is not IR 1.0, the version frozen for M1 (FS-08 §2).
```

This is charter §9 **finding 2** — *"an additive minor bump is not reachable today... the only
routine 'yes' requires a validator change, and every additive RFC must budget for it"* — and
RFC-001 §8 named its successor: *"the debt stands and is still owed by whoever files the first RFC
that does bump the version."* **This is that RFC.** The accept branch's blast-radius row 5 is
therefore not a formality: it is the first time the accept-set has had anything to accept, and the
decision it forces is whether the set is `{1.0, 1.1}` or whether a 1.0-only consumer is expected to
refuse a 1.1 document outright. This RFC proposes the former — an engine that can read the field
should read the version that carries it — and names the alternative so the choice is visible.

---

## 9. Blast-radius table (charter §6.1)

The table's premise is an accepted addition. This RFC is **PROPOSED**, so the rows below are the
plan the accept branch executes, and charter §6.1's rule is stated honestly: *"no RFC merge until
every row has either a merged change or an open tracked task with a named lane and a named
reviewer."* **The rows marked "tasked on acceptance" have no task id, and that is why this document
does not claim to be accepted.** The two rows this change window does discharge carry `RE-1299`.

Charter §6.1's sixteen rows are all present and all answered. **Rows 8a and 8b are additions, not
substitutions**: row 8 grew two consequences that are neither optional nor foldable into it once the
raster back-end shipped (§9.1), and §6.1's rule that "not needed" must be argued rather than left
blank cuts the same way for a consequence that *is* needed and would otherwise have no row.

| # | Consequence | Where | Task id | Lane | Reviewer | Status |
|---|---|---|---|---|---|---|
| 1 | FS-08 spec text: op table §3.1 + semantics + §2 version table updated | engine `docs/FS/FS-08` | tasked on acceptance | P1 | the change window's review gate (§6.2: not the author) | **planned** — the exact section list is §4.4, so the task is written rather than scoped later |
| 2 | `IrOp.cs` model: new sealed record; closed-hierarchy note updated | `src/Rendlio.Ir/` | tasked on acceptance | P1 | review gate | **planned, and smaller than the row assumes** — no new record. One optional constructor parameter on `IrImageOp` and one new `readonly record struct IrMatrix` in `IrShapes.cs`. The closed hierarchy is untouched and stays nine |
| 3 | Canonical writer taught (key order, defaults-omitted, rounding for every new field) | `IrCanonicalJsonWriter` | tasked on acceptance | P1 | review gate | **planned** — one branch inside the existing `case IrImageOp` arm (`IrCanonicalJsonWriter.cs:180`), plus the write-only-when-non-default test against the identity, applied to the **rounded** entries (§4.1, §5 item 3) |
| 4 | Reader taught; strictness for the new token/fields defined | `IrJsonParser` | tasked on acceptance | P1 | review gate | **planned** — `matrix` added to the `image` member set; wrong length, non-number element and nested container are hard failures; absent takes the identity |
| 5 | Validator: new rules + error codes; **version accept-set updated** (finding 2) | `IrValidator.cs` | tasked on acceptance | P1 | review gate | **planned, and it is this RFC's own debt** — §8. **One** new code (`SingularMatrix`), the finiteness walk extended over the six new numbers, and the `1.0` hard pin replaced by `{1.0, 1.1}`. Arity is the reader's (row 4), not this row's — a six-double struct cannot be short |
| 6 | `irVersion` bump recorded; accept-set decision for every tool (CLI, harness, tests) | FS-08 §2 + code | tasked on acceptance | P1 | review gate | **planned** — `IrJson.IrVersion`, the CLI's `--emit-ir` surface, the harness's golden reader, and every fixture that states a version. The 49 goldens keep `1.0` unless their producer opts in (§6) |
| 7 | PDF emitter implements the op; PDF/A implications checked; Signed Renditions unaffected | `Rendlio.Render.Pdf` | tasked on acceptance | P1 | review gate | **planned, and on this side it is now a change to shipped code rather than the same task as implementing `image` at all** — RE-1231 closed FS-07 OPEN-7 for this back-end, `PdfSharpEmitter.cs:918` draws, and `PdfContentWriter.Image` (`PdfContentWriter.cs:627`) already writes `cm = [w 0 0 -h x (y+h)]` out of `PlacementMatrix(rect)`. The change is therefore **one operand expression** — composing two matrices instead of building one — plus the two byte-exact `expected.pdf.sha256` / `expected.content.txt` pairs RE-1231 put over that operator, which §6 records as a *condition on the composed identity's spelling* rather than as a mechanical 0. It remains by a wide margin the cheaper of the two back-ends (row 8 is the other), and *"costs nothing twice"* is no longer available to it. The order of composition is what §4.4's FS-07 §3 row has to state. **PDF/A-2b is unaffected**: a `cm` is not a transparency group, a blend mode or an optional-content marker, and Signed Renditions draw their own content |
| 8 | PNG emitter implements the op; rasterization/anti-aliasing rule specified for determinism | `Rendlio.Render.Png` | tasked on acceptance | P1 | review gate | **planned, and it is by some distance the most expensive row — see below, where it is priced on its own.** It is also the row that moved most between this RFC's drafting and its filing: RE-1232 landed §11's `Image` row, and the change is *not* a `canvas.Concat` around the existing call |
| 8a | The rotated-destination rule OPEN-24 has no arm for | FS-07 §11 / `PngImageDraw.TryDeviceRect` | tasked on acceptance | P1 | review gate | **planned, and it is new work rather than an edit.** The rule in force is axis-aligned by construction: four edges times `dpi/72` rounded half to even, sides as the differences. A rotated destination has no four edges to round |
| 8b | FS-12 §11.2's image budget re-derived for a non-separable resample | `MitchellResampler.BudgetBytes`, FS-12 §11.2, FS-07 OPEN-25 | tasked on acceptance | P1 | review gate | **planned.** The ceiling holds "the band and the two tap tables" against `RENDLIO_MAX_IMAGE_PIXELS x 4`; a rotation has no band and no two tap tables, and its destination is the bounding box of a turned quadrilateral, which FS-03 §14.1 says may exceed `frameRect` on both axes. Charter §6.1 makes a complete table the merge gate, so this row exists rather than being folded into 8 |
| 9 | New golden fixtures covering the construct (incl. edge values); all existing goldens re-run byte-identical | `spec/fixtures/IR/` | tasked on acceptance | P1 | review gate | **planned** — one new `IR/image-matrix` (identity-absent, flip, quarter turn, arbitrary angle, the `-0` spelling of §5 item 4, and the `@rot="1"` matrix that is the identity only *after* rounding — §4.1). The 49 existing goldens must re-run byte-identical, which is §6's additivity proof rather than a formality, and so must RE-1231's two `expected.pdf.sha256` / `expected.content.txt` pairs — for those two §6 states the premise the byte-identity rests on, because it is a property of the operand formatter and not of the proposal. `PNG/image-resample`'s pixel digests belong to row 8, not here (§9.1) |
| 10 | Corpus baselines re-run; zero drift confirmed | harness | tasked on acceptance | P1 | review gate | **planned, and trivially satisfiable today** — `spec/corpus-baseline.json` carries 0 entries (§6), so the row is a real obligation whose current cost is zero. It will not stay zero |
| 11 | Feature registry / compat-report: feature ids + W-codes if the construct can be partial | `spec/features.yaml`, FS-09 | tasked on acceptance | P1 | review gate | **planned, and the construct IS partial** — FS-03 OPEN-55 leaves the flip-and-rotate composition order unstated, so a matrix-capable emitter still owes an `approximated` entry for a frame carrying both. The row is owed against FS-01 §2.1's `F-IMG-picture`; inventing the id here would be the guess CONTRIBUTING.md's first rule forbids |
| 12 | Analyzers still pass on all new code paths (determinism + banned APIs) | `Rendlio.Analyzers` | tasked on acceptance | P1 | review gate | **planned** — RENDLIO001/002 forbid clock, network and randomness; a matrix is arithmetic on doubles and reaches none of them. Named rather than blank because the *producer* side of the accept branch computes cosines, and `Math.Cos` is deterministic per IEEE-754 binary64 but its last-bit agreement across platforms is the class RE-679 belongs to — the row's real content is that the producer must round into the canonical 1e-4 before the value is compared, not after |
| 13 | Cross-platform verification: Windows and Linux CI legs render the new construct identically | CI | tasked on acceptance | P1 | review gate | **planned, and it is row 8's other half.** `PNG/pdf-raster-agreement` and the new golden must hold on both legs. The platform-sensitivity checklist (`docs/DEVELOPMENT.md` §6) is the gate the implementing diff runs |
| 14 | FAMILY-CONTRACTS row added in the same change window | ops `FAMILY-CONTRACTS.md` | tasked on acceptance | ops | review gate | **planned** — charter §6.3's register rule attaches to an accepted addition, and rung (c) is an addition. The row records IR 1.1 and the one field |
| 15 | Registered future consumers notified as tasks in *their* backlog: SVG emitter (View), Verify/diff, WASM-port conformance suite | ops handover docs | tasked on acceptance | ops | review gate | **planned, and this is the expensive row a rung-(b) outcome would not have.** RFC-001 §9 row 15 said so in advance: *"Had it been rung (c), this row would have been the expensive one."* An SVG emitter maps the matrix to a `transform` attribute for free; a WASM port must implement the same rounding; Verify/diff must know that two documents differing only by an identity-vs-absent matrix cannot exist (§6.1 rule 2 makes one spelling) |
| 16 | Docs surfaces that describe the IR (`--emit-ir` docs, public schema notes) updated | engine + site docs | `RE-1299` | P1 | `RE-1299`'s review gate (§6.2: not the author) | **DONE for this window** — this file is the only docs artifact this change produces. FS-08 §8's `--emit-ir` text describes a surface whose shape does not move, and no public schema note describes the IR (FS-08 §2 rule 4: *"never published as an external spec"*) |

Per §6.2 the reviewer on row 16 is not its author: it is carried by the review gate on
`RE-1299`, a different pass than the one that wrote it.

### 9.1 Row 8, priced on its own — because the raster back-end shipped between drafting and filing

**What the row used to say, and why it is wrong now.** An earlier draft read: *"FS-07 §11's row is
`canvas.DrawImage(img, destRect, SKSamplingOptions(SKCubicResampler.Mitchell))`; the change is a
`Save`/`Concat`/`DrawImage`/`Restore`."* That was true of the row as written when this RFC was
drafted. **RE-1232 replaced it**, and §11 now reads: the payload decoded to 8-bit sRGB RGBA, then a
**first-party** separable Mitchell-Netravali (`B = C = 1/3`) resample onto the whole device pixels
the rect covers, then `canvas.DrawImage(resampled, devicePoint, SKSamplingOptions(SKFilterMode.Nearest))`
**under the identity matrix** — *"a 1:1 blit, SrcOver, no sample interpolated by Skia"*.

**Wrapping that in `Save`/`Concat`/`Restore` is not merely suboptimal; both ways of doing it are
refused by contracts already in force.**

1. **Concat around the existing call rotates an already-device-resolution buffer at
   `SKFilterMode.Nearest`** — a nearest-neighbour rotation, which is the artefact class §2.4
   observation 3 charges against the per-pixel-quad route. The RFC cannot reject one route for
   discarding the filter and prescribe another that discards it.
2. **Concat plus any non-`Nearest` filter reintroduces exactly what §11 removed.** Its own words:
   *"Skia's raster pipeline dispatches its float sampling stages by CPU feature, so the same display
   list on the same build can reach the scan converter through different code on two machines —
   which FS-00 §3 R4 does not admit for output bytes, and which §8's cross-platform identity would
   catch as a failure with no local repro and no tolerance to add."* That is the third application
   of an argument this front has already made twice (`Rendlio.Ir.PngDecoder`; the `glyf` reading of
   OPEN-14). A blast-radius row that undoes it is not a row, it is a second RFC.

**So the rotation goes inside `MitchellResampler`, and the cost is stated rather than waved at:**

- **Separability does not survive a rotation.** §11's two-pass structure — one pass per axis,
  weights normalised per destination index, a **band** of `min(taps, sourceHeight)` rows between the
  passes — is a property of an axis-aligned map. A general affine needs either a 2-D kernel
  (taps-squared accumulations per destination sample) or a decomposition into shears, and the second
  is three resamples where there was one.
- **The accumulation contract has to be restated, not inherited.** §11 pins *"accumulation in
  binary64 in ascending tap order"*, which is what makes two hosts agree by construction. A 2-D or
  sheared traversal has its own order, and it has to be written down with the same specificity or
  FS-00 §3 R4 is met by hope.
- **Two open rows move with it**, which is what rows 8a and 8b are.
- **A pixel golden is at risk where nothing else in this proposal touches one.**
  `spec/fixtures/PNG/image-resample/` is RE-1232's, carries five `image` ops, and is the fixture
  that would have to keep its digests across the resampler's generalisation. §6's "Invalidated: 0"
  is a claim about *canonical JSON*; this row is the one place the accept branch could move bytes
  that §6 does not count.
- **The PDF side is the cheap one and is no longer the free one, and the asymmetry is itself a
  finding.** After this change the two
  back-ends no longer read one matrix the same way: the PDF side hands it to the consumer in a `cm`,
  the raster side must evaluate it first-party to stay deterministic. `PNG/pdf-raster-agreement` is
  a *threshold* rather than byte equality (FS-07 Fixtures: *"pixel diff below harness threshold"*),
  so that is legal — but it is a wider gap than the axis-aligned case, where §11 notes Skia's own
  implementation short-circuits an identity draw to a copy and so does this one.

**None of this changes the recommendation, and all of it changes its price.** The alternatives are
unmoved — per-pixel quads still cost 2 012x to 29 452x and still discard the filter, pre-resampling
still substitutes two filters for the oracle's zero — so the ladder still points where §11 points.
What has changed is that the raster half is now a **migration** rather than a greenfield, and §11
weighs it as one.

---

## 10. Rollback plan

**This change window** reverts by deleting one markdown file, after which the construct is exactly
where FS-03 §14.1 leaves it today.

**The accept branch's rollback is the part worth reading, because it is asymmetric.** Once a 1.1
document carrying a `matrix` has been emitted to a user, every reader that must keep reading it
is pinned to the wider contract permanently — charter §1.2's *"re-baselining is not a fix, it is the
loss of the baseline"*. Two things soften it relative to an op, and they are the reason this RFC
prefers the field:

- **Nothing becomes unreadable.** A 1.1 document with no transform is a 1.0 document plus a version
  string; the accept-set widening in §8 is what makes that true, and it is reversible in a way an
  op-table entry is not.
- **No golden is migrated.** §6's 49 documents are untouched by the change and untouched by its
  reversion.

**What would reopen this, if it is rejected — the trigger list, so the next lane knows what changes
the answer rather than re-arguing it:**

1. **A real workbook with a picture at an angle that is not a multiple of 90 degrees.** The 35-template
   census found zero, and §2.7 is the whole reason the recommendation is arguable. One such file
   moves the measured population outside the workaround.
2. **The census's flipped pictures turn out to be JPEGs** (§2.7's unmeasured row). Then the
   workaround costs a decode, a re-encode and a substituted IDCT on ten of ten real cases rather
   than on none of them — and since RE-1249 the decode is no longer the expensive half, nor a
   component cost at all: `Rendlio.Ir.JpegDecoder` ships alongside the PNG pair RE-1234 landed
   (§2.7's third row), so what this trigger now costs is running code the tree already has over ten
   more files. **RE-1231 added the cost that survives that**, and it is the one that shows in a rendered file
   rather than in a build: FS-07 §6 row 1's `DCTDecode` passthrough is shipped, so a permuted JPEG
   forfeits a verbatim byte copy this engine now performs (§2.7's second row, §11's fourth
   movement). This trigger is therefore the most consequential unmeasured thing in the document,
   and §2.9 item 1 is the one column that fires or retires it.
3. **A second lane is staffed and writes its floating-objects chapter.** `FSW-06` and `FSW-09` are
   reserved and unauthored (§7); a chapter that has to state what a rotated picture does will ask
   this question again, with a lane in the room that can sign.
4. **`F-PDF-images` lands without the field. This trigger has fired WHOLE, and is kept as a fired
   trigger rather than deleted.** It stated in advance that the timing argument *"expires per
   back-end as each ships"*: the raster half shipped in RE-1232 and the PDF half in RE-1231, both
   while this RFC was in review (§1, §7, §9 row 7, §9.1). Both sides are therefore migrations and
   nothing is left here to watch. What it leaves behind is a measurement rather than a prediction,
   and it is the one §11 weighs: the accept branch's price rose on **both** back-ends inside a
   single review cycle. It is kept in this list because a trigger deleted on firing takes its own
   prediction with it, and the next lane should be able to see that this one was written before the
   event and was right.
5. **§2.7's accumulation-order tie is measured and turns out to be visible.** The workaround's
   exactness is bounded by a last-bit binary64 tie under §11's ascending-tap-order rule, derived and
   not rasterised. If a measurement showed it moving an 8-bit sample on a real picture rather than
   at a constructed tie, "(b) is free" would be false in the way that matters and the residual
   argument would widen from arbitrary angles to every mirror.

---

## 11. Decision

**Answer: recommended (c) ACCEPT as an additive, versioned change — and NOT TAKEN HERE.**

Rung (c) requires per-lane sign-off (charter §4 step 4), three of the four lanes are unstaffed (§3,
§7), and hard rule 9 forbids reading their silence as a yes. This RFC therefore **escalates to the
operator as the process problem hard rule 9 describes**, with the recommendation below as its
content. It does not accept itself, and no lane is bound by it.

**Rationale (the durable artifact).**

The construct is real and measured: 10 flips and one 270 degree turn among 150 anchored pictures in
35 vendor templates, in three workbooks of the 35; and Excel expresses every one of them as a matrix over
the original raster, on five probe pages where the transformed picture and the untouched control
name the identical XObject byte for byte (FS-03 §14.1).

**Composition splits, and the split is the finding.** For flips and quarter-turns it succeeds
exactly — a permuted payload is the same picture, needs no IR change, and is precisely the
producer-side workaround charter §3.2 calls the intended answer — and that subgroup is **eleven of
eleven** of the measured real-file population, so hard rule 7 closes the op proposal for everything
anyone has counted. For any other angle it fails on the two failures hard rule 2 asks for: per-pixel
quadrilaterals are expressible, validate and round-trip byte-identically, and cost **2 012x** the
`image` route on the probe's own 64 x 32 raster and **29 452x** on a 200 x 150 logo while discarding
the resampler both back-ends' contracts pin; and pre-resampling substitutes two filters for the
oracle's zero, at a DPI the oracle never chooses.

**The recommendation is therefore for the residual, and it is shaped by the ladder rather than by
the construct.** One additive optional `matrix` on the existing `image` op is rung (c); a general
`transform` op is rung (d) twice over — a new op by RFC-001 §4.1's binding resolution, and a change
to `save`/`restore`'s stated semantics on top. The field costs a branch in one of five switch arms; the op
costs a tenth arm in all of them and widens the language to text and paths, which FS-19 §2 and
FS-08 §3.2 have already solved exactly by pre-transforming coordinates. **Only a raster cannot be
pre-transformed at an arbitrary angle without resampling, because its geometry is a sampling grid
rather than a coordinate list** — that one sentence is the whole justification for the field, and it
is also why it must not be any wider.

**The timing was the third argument for filing now, and it has expired in full — which the document
reports rather than quietly keeping.** Three facts, re-measured on `c94c2d132`:

- **Both back-ends implement `image`, and neither implements a transformed one.** The raster half
  landed in RE-1232 and the PDF half in RE-1231, both inside this document's own review. No side of
  this change is greenfield any more, and FS-07 OPEN-7 now reads *"Resolved for BOTH back-ends."*
- **The two migrations are of very different size, and that asymmetry is the finding.** The PDF side
  is one operand expression — `PdfContentWriter.PlacementMatrix(rect)` becomes a composition — over
  which RE-1231 put two byte-exact goldens that a composed identity reproduces by a property
  `PdfOperands.Coordinate` already has (§6). The raster side is §9.1: the rotation goes inside
  `MitchellResampler` rather than around it, separability does not survive, and two provisional
  FS-07 rows (OPEN-24, OPEN-25) move with it.
- **No golden is invalidated either way, and the claim is larger than it was.** All 49 canonical
  goldens and **all four** documents that carry an `image` op at all carry no transform, so §6's
  "Invalidated: 0" is mechanical for every canonical-JSON row. For RE-1231's two byte-exact PDF
  pairs it is a stated **condition** on the composed identity's spelling rather than a mechanical
  fact, and §6 states it as one. The artifact class the accept branch could still move on its own
  merits is `PNG/image-resample`'s *pixels*, which §9.1 names.

So the "file it before the consumers ship" argument is not weaker — it is **gone**, and it did not
fade but was overtaken twice in one review cycle, which is a fact about the rate at which this tree
moves rather than about this proposal. The two arguments that remain are untouched, and the second
is the one that same fact reinforces: the construct is real and measured, and the blast radius grows
monotonically (§6 — **272 to 279** fixture directories across this document's own review, six of the
seven new ones picture fixtures and two of those six the byte-exact PDF golden pairs sitting over
the very operator §4.1 would change). **None of that reverses the direction of the recommendation.
All of it raises the price of acting on it, and none of it lowers the price of waiting.**

**The strongest argument against this recommendation, stated by the proposer so the decision is not
made without it.** The population the field is *needed* for is one deliberately authored probe sheet
(`rot30`) and **zero** census workbooks: every transformed picture in 35 vendor templates is inside
the subgroup the workaround covers exactly. The charter's own health check is that *"answers (a) and
(b) should be the steady state"*, and a reader who weighs the residual at zero real files should
answer **(b)**: take §2.7's workaround, keep FS-03 §14.1's fallback for arbitrary angles, and reopen
on §10's trigger 1. Three things are offered against that reading and none of them is decisive on
its own — the subgroup is a property of a 35-file sample rather than of the format, and `@rot`
admits any angle (`rot30` was authored in one line of the object model); a field that covers the
general case costs no more than one that covers the subgroup; and the workaround's own cost is
partly unmeasured (§2.7's last row) and no longer claimed as exact (§2.7's accumulation-order tie),
so "(b) is free" is not a measured claim either.

**And the case for (b) has grown a second limb since this document was drafted, which the proposer
records rather than leaves for the reader to find.** When the first draft was written the field cost
one branch in a writer, one in a reader, one in a validator and one call site per back-end, none of
which existed yet. RE-1232 has since shipped the raster `Image` row, so on that back-end the field
now costs the generalisation of a first-party resampler whose separable two-pass structure does not
survive a rotation, a rotated arm for FS-07 OPEN-24's device-rect rule, a re-derivation of FS-12
§11.2's budget arithmetic, and a pixel fixture to keep green (§9.1). That is a materially larger
number against a residual population that is still zero census workbooks.

**And a third limb, from the other side of the ledger, measured on the same re-read.** RE-1234
landed `Rendlio.Ir.PngEncoder` — the component §2.7's third row said did not exist — so the
workaround's price fell inside the same window in which the accept branch's rose. That row was
drafted before the commit and is corrected in place rather than left standing, because it was wrong
in the direction that favours this document's own recommendation: it made (b) look dearer than it
is. What is left unpriced on that side is one column of a census script (§2.9 item 1), and it is the
only thing between *"the workaround costs no new component"* and the two costs the next paragraph
books against it.

**And a fourth movement, from RE-1231 — the first that lands on BOTH sides of the ledger, recorded
with that noted rather than banked on whichever side is convenient.** It shipped FS-07 §6's image
table into the PDF back-end while this document was in review.

- *Against (c).* The PDF back-end is a migration too now, so the last greenfield side of this change
  is gone. It is a small migration — one operand expression and two goldens to keep green (§9 row 7)
  — but *"it costs nothing twice"* is an argument this RFC made and no longer has.
- *Against (b).* §2.7's second cost row moved from **specified** to **shipped**. `DCTDecode`
  passthrough is no longer a rule in an FS table awaiting a child; it is `PdfImageXObject.cs` and
  `spec/fixtures/PDF/image-jpeg-passthrough`, whose golden asserts the XObject's stream is the
  source JPEG byte for byte. So a JPEG among the ten flipped census pictures no longer merely costs
  the workaround a decoder — this entry said *"a decoder this tree does not have"*, and RE-1249 has
  since taken that clause away while leaving the rest of the sentence standing, which sharpens the
  entry rather than weakening it. What a JPEG costs is the **loss of a fidelity property this engine
  now ships**, substituting our own IDCT deflated for copied DCT bytes on the one image route where
  Rendlio Sheets and the oracle agree byte for byte today — and since the decoder is built
  (§2.7's third row), that loss is not one cost among two but the whole of it, with the IDCT
  substituted being `Rendlio.Ir.JpegDecoder`'s own.

**That second entry runs in the direction of this document's own recommendation, so it is stated
with its discount attached.** It is conditional on §2.9 item 1 — the media types of the ten, which
nobody has measured — and if all ten are PNG it is worth exactly nothing. It is booked anyway
because the opposite correction, RE-1234's, which cut (b)'s price, was booked in §2.7 with the same
care; a ledger that records only the entries favouring its own conclusion is not a ledger.

**The choice between (b) and (c) is therefore a judgement about a sample size, weighed against two
prices that have both moved and one cheap measurement that decides which movement matters — and it
belongs to the escalation rather than to the proposer.** (c) has risen twice, on the raster back-end
and then on the PDF one. (b) fell **twice** — when `PngEncoder` landed, and again when RE-1249's
`JpegDecoder` did, each retiring one arm of §2.7's third cost row — and has risen once,
conditionally, now that `DCTDecode` passthrough ships. Whether that one conditional rise outweighs
the two falls is settled entirely by §2.9 item 1: one column on one census script. The proposer's recommendation stands at (c) — the
ladder reasoning of §4.1/§4.2 is untouched by any of this, and the alternatives are exactly as bad
as they were — but it is offered with every price re-measured on the base it was last read against,
and with the one measurement that would move the balance named rather than left implicit.

**Workaround — written down under hard rule 10 whatever the decision is, because the next lane
should inherit it rather than re-derive it.** For `@flipH`, `@flipV` and `@rot` at a multiple of 90
degrees, with no IR change:

1. permute the decoded sample grid — a mirror is an index reversal, a quarter turn a transpose;
2. re-encode deterministically — `Rendlio.Ir.PngEncoder.Encode(DecodedImage)`, which RE-1234 landed
   for FS-00 §3 R4's reason and RE-679's, and which has no caller in `src/` yet. **This step was the
   one that is cheap only for a PNG source, and since RE-1249 only half of that is still true**: the
   JPEG decode step 1 presupposes is `Rendlio.Ir.JpegDecoder`, in the same leaf assembly, so what is
   dearer about a JPEG source is no longer a component but the payload — it re-encodes as Flate
   bytes FS-07 §6 row 1 would otherwise have copied verbatim (§2.7's second and third rows);
3. register the result as its own `IrImage`, with its own SHA-256, and emit an ordinary
   `image` op over the frame rectangle — the quarter-turn case over the rectangle §14.1's rotation
   about the centre produces, whose sides are swapped;
4. report nothing: this is faithful, not approximated. Excel's own output is reproduced.

Its costs are §2.7's table. **Of the two that decided whether it is cheap, one has since been
answered — built, and then built a second time.** `Rendlio.Ir.PngEncoder` shipped in RE-1234 with
stored-deflate determinism and `Rendlio.Ir.JpegDecoder` in RE-1249 with an integer IDCT, both in the
leaf assembly the model stage already references, so **either** arm of this workaround owes a call
site and a permutation and no component at all. The other is still unmeasured, but it no longer
carries the whole question — only the half of it that cannot be built: the media types of the ten
flipped census pictures, because a JPEG among them costs the `DCTDecode` passthrough RE-1231 now
ships (§2.7's second row), and no longer the first-party decoder §2.7's third row said did not
exist. For any other angle the
workaround does not exist and FS-03 §14.1's fallback stands: the untransformed picture plus one
`F-IMG-picture` occurrence at `approximated`.

**FAMILY-CONTRACTS row:** owed on acceptance (charter §6.3), not before — blast-radius row 14.

**Version arithmetic:** 1.0 -> 1.1, minor, per FS-08 §2 rule 4 and RFC-001 §4.1's resolution that an
additive *field* remains rung (c). This is the first RFC to bump the version, so charter §9 finding
2's accept-set debt falls due here (§8, blast-radius row 5).

**Per-lane sign-off (protocol step 4 — every ACTIVE lane signs for itself; silence is not
approval):**

| Lane | Name | Signature/commit | Date | Position (agree / block+reason) |
|---|---|---|---|---|
| P1 Sheets (also emitter maintainers today) | the P1 lane, under `RE-1299` | this commit | 2026-12-03 | **proposes** — the measurements are §2 and Appendix A; the recommendation is §11 |
| P3 Words (if staffed) | — | — | — | **not staffed** — no lane exists to sign. Explicitly **not** counted as approval (hard rule 9) |
| P4 ODS (if staffed) | — | — | — | **not staffed** — same |
| P6 Slides (if staffed) | — | — | — | **dormant** — same |

**On the standing of this sign-off block.** Unlike RFC-001's, it is not survivable as it stands: a
rung-(c) acceptance binds every lane through hard rule 5, and three cannot sign. That is the
escalation this document files, and it is a process fact rather than a technical one. Any lane, and
the operator, may reopen or redirect it with one link to this file (hard rule 10).

---

## Appendix A — the measurement rig

Every number in §2.4, §2.5, §2.7 and §8 came out of `Rendlio.Ir`'s own `IrJson.WriteUtf8`,
`IrJson.ReadUtf8` and `IrValidator.Validate`, built from this branch under SDK 10.0.400. The rig is
deliberately **not** committed as a project — this change window is a documentation change and this
file is its only artifact — so it is reproduced here in full instead, which is the lesson RFC-001's
appendix records: measurement tooling left outside git does not survive, and a code block in the
document that cites it does.

To re-run: create a directory **outside** the repo, copy the repo's `global.json` into it, build
`src/Rendlio.Ir/Rendlio.Ir.csproj` once so the DLL exists, then drop in the two files below and
`dotnet run -c Release`. The scratch project sets `ManagePackageVersionsCentrally=false` and
references the DLL by path, so it pulls no package and cannot touch the repo's pins.

`measure.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Rendlio.Ir">
      <HintPath>..\path\to\repo\src\Rendlio.Ir\bin\Debug\net10.0\Rendlio.Ir.dll</HintPath>
    </Reference>
  </ItemGroup>
</Project>
```

`Program.cs` — the geometry is the probe's own: a 64 x 32 raster (four quadrants plus an 8 x 4
notch) in a 120 x 60 pt frame, turned 30 degrees about the frame's centre.

```csharp
using System.Globalization;
using Rendlio.Ir;

const string Sha = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
const int SerialiseCapPixels = 60_000;
const int QuadW = 64, QuadH = 32;
const double FrameW = 120.0, FrameH = 60.0, FrameX = 220.0, FrameY = 100.0;

static DocumentIr Doc(IReadOnlyList<IrOp> ops, IReadOnlyList<IrImage>? images = null) =>
    new("1.0", new IrMeta("0.0.0", Sha, true, null), Array.Empty<IrFont>(),
        images ?? Array.Empty<IrImage>(), new[] { new IrPage(612.0, 792.0, ops) });

static int Bytes(DocumentIr d) => IrJson.WriteUtf8(d).Length;

static bool RoundTripsIdentically(DocumentIr d)
{
    byte[] first = IrJson.WriteUtf8(d);
    byte[] second = IrJson.WriteUtf8(IrJson.ReadUtf8(first));
    return first.AsSpan().SequenceEqual(second);
}

// One source pixel, as the quadrilateral it becomes under a rotation about the frame centre.
static IrPathSeg[] PixelQuad(int px, int py, int w, int h, double angleDeg)
{
    double cx = FrameX + (FrameW / 2.0), cy = FrameY + (FrameH / 2.0);
    double rad = angleDeg * Math.PI / 180.0, cos = Math.Cos(rad), sin = Math.Sin(rad);

    (double X, double Y) Map(double u, double v)
    {
        double x = FrameX + (u / w * FrameW), y = FrameY + (v / h * FrameH);
        double dx = x - cx, dy = y - cy;
        return (cx + (dx * cos) - (dy * sin), cy + (dx * sin) + (dy * cos));
    }

    (double X, double Y) a = Map(px, py), b = Map(px + 1, py),
                         c = Map(px + 1, py + 1), d = Map(px, py + 1);
    return new[]
    {
        new IrPathSeg('M', new[] { a.X, a.Y }), new IrPathSeg('L', new[] { b.X, b.Y }),
        new IrPathSeg('L', new[] { c.X, c.Y }), new IrPathSeg('L', new[] { d.X, d.Y }),
        new IrPathSeg('Z', Array.Empty<double>()),
    };
}

// quad.png's colour at (x, y): four quadrants plus the 8 x 4 notch.
static uint QuadColour(int x, int y, int w, int h)
{
    if (x < 8 && y < 4) { return 0x000000FFu; }
    return (x < w / 2, y < h / 2) switch
    {
        (true, true) => 0xDC1E1EFFu, (false, true) => 0x1EA01EFFu,
        (true, false) => 0x1E3CDCFFu, _ => 0xF0DC14FFu,
    };
}

// One fillPath per DISTINCT COLOUR, one closed subpath per pixel of that colour: fillPath
// carries a single rgba, so the op count is the colour count and never the pixel count.
static (int Ops, int Pixels, long Bytes, bool Extrapolated) PerPixelQuads(
    int w, int h, Func<int, int, uint> colour, double angleDeg)
{
    var byColour = new Dictionary<uint, List<IrPathSeg>>();
    for (int y = 0; y < h; y++)
    {
        for (int x = 0; x < w; x++)
        {
            uint rgba = colour(x, y);
            if (!byColour.TryGetValue(rgba, out List<IrPathSeg>? segs))
            {
                segs = new List<IrPathSeg>();
                byColour[rgba] = segs;
            }

            segs.AddRange(PixelQuad(x, y, w, h, angleDeg));
        }
    }

    var ops = byColour.OrderBy(kv => kv.Key)
        .Select(kv => (IrOp)new IrFillPathOp(kv.Value, kv.Key, IrFillRule.Nonzero)).ToList();

    int pixels = w * h;
    if (pixels > SerialiseCapPixels) { return (ops.Count, pixels, -1, true); }

    DocumentIr doc = Doc(ops);
    IrValidationResult v = IrValidator.Validate(doc);
    if (!v.IsValid) { throw new InvalidOperationException("does not validate: " + v.Errors[0]); }
    return (ops.Count, pixels, Bytes(doc), false);
}

static IrImage FakePng(int id, int payloadBytes) => new(id, "png", Sha, new byte[payloadBytes]);

// 1. Expressibility (hard rule 7's test).
{
    (int ops, int px, long bytes, _) = PerPixelQuads(QuadW, QuadH,
        (x, y) => QuadColour(x, y, QuadW, QuadH), 30.0);
    Console.WriteLine($"quad.png 64x32 at 30 deg: ops={ops} subpaths={px} bytes={bytes}");
}

// 2. The cost table, and 3. bytes per pixel for the extrapolation: PerPixelQuads over
//    {64x32, 200x150, 640x480} x {5 colours, every pixel distinct}, against
//    Bytes(Doc(new IrOp[] { new IrImageOp(0, new IrRect(FrameX, FrameY, FrameW, FrameH)) },
//                new[] { FakePng(0, 0) })).

// 4. The two "cheap flip" encodings.
{
    var negW = Doc(new IrOp[] { new IrImageOp(0, new IrRect(FrameX + FrameW, FrameY, -FrameW, FrameH)) },
        new[] { FakePng(0, 0) });
    foreach (IrValidationError e in IrValidator.Validate(negW).Errors)
    {
        Console.WriteLine($"  {e.Code}  {e.Path}: {e.Message}");
    }
}

// 5. The irVersion gate: Doc(...) with { IrVersion = "1.1" }, written, re-read, validated.
// 6. The rounding of a shared edge: two adjacent PixelQuad()s, re-read, corners compared.
// 7. The payload-permutation cost: one FakePng(0, 6144) against two.
```

**Output, 2026-12-03, SDK 10.0.400:**

```
=== 1. Is the per-pixel quad composition EXPRESSIBLE? (hard rule 7's test) ===
quad.png 64x32 at 30 deg: ops=5 subpaths=2048 bytes=1357992
  validator=True  round-trips byte-identically=True
  reread validator=True

=== 2. Cost table: the same picture three ways ===
| raster | distinct colours | route A `image` ops/bytes | route B per-pixel quads ops/bytes | ratio B/A |
| quad.png 64x32 (probe input) | 5 | 1 / 675 | 5 / 1357992 | 2012x |
| 64x32, every pixel distinct | 2048 | 1 / 675 | 2048 / 1652184 | 2448x |
| 200x150 logo, 5 colours | 5 | 1 / 675 | 5 / 19880260 | 29452x |
| 200x150, every pixel distinct | 30000 | 1 / 675 | 30000 / 24199540 | 35851x |
| 640x480 photo, every pixel distinct | 307200 | 1 / 675 | 307200 / extrapolated | - |

=== 3. Bytes per pixel, for the extrapolation ===
200x150 all-distinct: 24199540 bytes / 30000 px = 806.7 bytes per pixel
  640x480 all-distinct would be ~247,803,289 bytes (extrapolated, linear)
  1600x1200 all-distinct would be ~1,548,770,560 bytes (extrapolated, linear)

=== 4. What the validator says about the two 'cheap flip' encodings ===
image with rect.w = -120 (the obvious flipH encoding): valid=False
  NegativeLength  pages[0].ops[0].rect.w: -120 is negative; lengths and sizes are non-negative (FS-00 §6).
image with rect.h = -60 (the obvious flipV encoding): valid=False

=== 5. The irVersion gate today (charter finding 2's debt, re-checked) ===
a "1.1" document: parses=True (irVersion=1.1); validates=False
  UnsupportedIrVersion  irVersion: '1.1' is not IR 1.0, the version frozen for M1 (FS-08 §2).

=== 6. Does a rotated quad lattice survive the 1e-4 pt canonical rounding? ===
adjacent pixels' shared edge survives rounding as one edge: True
  left  b=(251.5252, 100.5697)  right a=(251.5252, 100.5697)

=== 7. The payload-permutation route's document cost ===
control alone (6144-byte payload): 8867 bytes
control + one permuted copy:       17399 bytes  (+8532)
  base64 of 6144 bytes = 8192 chars, which is where the delta goes
```

**What the rig does not measure, restated so the appendix cannot be read as more than it is:** no
pixels were rasterised, so §2.4's claim about the composed lattice is about the *specified*
rendering rule (FS-07 §4 and §11) and not about a measured seam; and no workbook was opened, so the
census counts are the record's rather than re-taken here.

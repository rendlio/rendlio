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

Four things in it have effect beyond the question asked:

| § | What | Why it matters outside this construct |
|---|---|---|
| §2.4 | The per-pixel-quadrilateral decomposition, **measured**: it works, validates and round-trips, and costs 2 012x to 29 452x the `image` route | It is the general answer to "can a raster be composed into the frozen nine?", and the next lane that asks inherits the numbers instead of re-taking them |
| §2.7 | **Payload permutation is exact for flips and quarter-turns** — and that subgroup is 11 of 11 of the measured real-file population | It is the workaround this RFC writes down whatever the decision is, and it is why the proposal is narrower than the construct |
| §4.1 / §4.2 | **A field on `image` is rung (c); a general `transform` op is rung (d) twice over** | The shape of the delta, not its subject, decides which rung the ladder puts it on — and therefore whether this process may decide it at all |
| §8 | Charter §9 finding 2's debt (the validator hard-pins `"1.0"`) falls due **here**, re-measured on today's tree | This is the first RFC that proposes a version bump; RFC-001 §8 recorded the debt and named its successor |

It changes no code. No file under `src/`, no serializer behaviour, no fixture, no validator rule, no
`irVersion`. The only artifact of its change window is this file.

---

## 1. Problem statement

**The document that triggers it is a vendor template, not a constructed case.** The census in
[`docs/internal/oracle-probes/FS-03-pictures.md`](../internal/oracle-probes/FS-03-pictures.md) §8,
over the 35 staged Microsoft templates, counted **150 anchored pictures in 15 of 35 workbooks**, of
which **10 carry `@flipH`** and **1 carries `@rot` (`16200000`, a 270 degree turn)** —
`03-Basic-customer-contact-list1.xlsx` has six flipped graphics, `13-Formula-tutorial1.xlsx` four
flips and a crop, and `14-Four-week-project-timeline1.xlsx` five crops and the one rotation. One
workbook in six off the vendor's own gallery carries a construct FS-08 cannot express.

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
`approximated` naming the attribute (FS-01 §2.1, FS-09). That is honest, and it is a deviation on
one picture in six real workbooks.

**One fact frames the timing, and it is a fact about the source tree rather than about the plan
(charter §9 finding 7).** The `image` op has **no emitter implementation at all today**, on either
back-end, and FS-07 owns that as an open row:

```
src/Rendlio.Render.Pdf/PdfSharpEmitter.cs:750
    public void Image(int imageId, IrRect rect) =>
        throw Unimplemented("Image", "F-PDF-images (FS-07 §6, OPEN-7)");

src/Rendlio.Render.Png/PngRasteriser.cs:381
    case IrImageOp:            // refused; FS-07 §6's M1 fallback
```

FS-07 **OPEN-7** carries the M1 behaviour — *"the op is not drawn, and it is not silently skipped"*
— until `F-PDF-images` lands at M1S. **Whatever this RFC decides is implemented by the child that
first implements `image` at all**, so on the accept branch there is no rework, no migration, and no
shipped construct to keep reading. That is the cheapest week this particular decision will ever
have, and unlike the same claim in charter §1.4 it is specific rather than general: the rest of the
tree has grown by an order of magnitude since RFC-001 (§6), and this one seam has not moved.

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
   op's resampler — `SKSamplingOptions(SKCubicResampler.Mitchell)` — and FS-07 §4 hands the PDF
   side's resampling to the consumer under a `cm`. A lattice of filled quadrilaterals is
   nearest-neighbour by construction: it discards the pinned filter, and each quadrilateral is
   anti-aliased against its neighbours rather than with them. So the composed form is a *different
   rendering rule*, not a cheaper spelling of the same one. **This was not measured in pixels** —
   no rasteriser run was taken, because the two contracts above already say the filter is gone — and
   the RFC does not claim a seam width it has not seen.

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
one `F-IMG-picture` occurrence at `approximated` naming the attribute. Recorded here so the ladder
is complete — if every route below were unaffordable, the documented answer is to keep reporting the
deviation, and no IR change in that direction either. What it costs is stated rather than implied:
one picture in six real workbooks renders mirrored the wrong way round or upright when it should be
turned, and the report says so.

### 2.7 Payload permutation — **works EXACTLY, for flips and quarter-turns, and that is the whole measured population**

This is the finding that makes this RFC narrower than the construct, and it is stated before the
recommendation because it is the strongest argument against it.

`@flipH`, `@flipV` and `@rot` at a multiple of 90 degrees are **permutations of the sample grid** —
a mirror is an index reversal, a quarter turn is a transpose. No filter runs, no sample is
interpolated, nothing is lost. A producer that emits the permuted payload and the ordinary
axis-aligned `rect` therefore draws **the same picture**, in the frozen nine, with no IR change at
all — and producer-side workarounds are explicitly outside change control (charter §3.2: *"These
are the intended answers to 'the IR lacks X', and they need no permission."*).

The commutation is exact rather than approximate, and the reason is in FS-07's own text: §11 pins a
**separable, symmetric** resampler with the same kernel on both axes (Mitchell cubic), and mirroring
and transposition commute with such a kernel — resampling a mirrored raster and mirroring a
resampled one are the same samples, and for a quarter turn the same holds once the destination
rectangle's sides are swapped, which is the rectangle §14.1's rotation about the frame centre
already produces. **This is derived from the two contracts rather than measured in pixels**, and it
is stated that way: no rasteriser run was taken, and what would falsify it is a back-end whose
kernels differ per axis.

**And the census has nothing else in it.** All 10 transforms in the 35-template census are `@flipH`;
the single `@rot` is `16200000` — 270 degrees, `16200000 / 60000`. **Eleven of eleven** transformed
pictures in the measured real-file population are lossless permutations. Under hard rule 7 —
*"If the same bytes-on-page can be produced today, the proposal is closed by rule"* — this route
closes the op proposal for every transformed picture anyone has actually counted in a real file, and
an RFC that did not say so plainly would be arguing rather than deliberating.

**What it costs, stated so the cost can be weighed rather than waved at:**

| cost | measured or named |
|---|---|
| **A second payload per (source, transform) pair.** The permuted raster is a different `IrImage` with a different `sha256`, so content-addressed reuse is defeated once per transform | measured: a 6 144-byte payload's document grows from 8 867 to 17 399 bytes when a second copy is added (+8 532, which is base64's 4/3 of 6 144) |
| **A JPEG source loses `DCTDecode` passthrough.** FS-07 §6 row 1 copies JPEG bytes verbatim; a permuted JPEG is not those bytes, so it must be decoded and re-encoded as Flate | named, not measured. The size cost is unbounded in principle; the fidelity cost is that **our** IDCT's samples are substituted for the consumer's, which differ by up to an LSB per component. Small, real, and against the oracle rather than between our own back-ends |
| **A producer-stage deterministic raster encoder that does not exist.** FS-01 §2.1's transcode path decodes and re-encodes via SkiaSharp; `Rendlio.Ir.PngDecoder` decodes, and the only encoder in the tree is `src/Rendlio.Render.Png/PngEncoding.cs`, which is the emitter's | named. FS-00 §3 R4's determinism makes "re-encode through whatever is handy" the wrong answer: this front has been bitten by exactly that class before (FS-07 §11's RE-679 note, where one shaped run hashed differently on two platforms) |
| **Which of the two it costs is unmeasured.** The census counts markup, not media types, so whether the 10 flipped pictures are PNG (free) or JPEG (the row above) is not known | **discovery task**, named in §10's trigger list. `tools/corpus-mirror/picture-transform-census.ps1` takes any directory and would need one column |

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

1. **The media types of the census's 10 flipped pictures** (§2.7's last row). Decides whether the
   workaround is free or costs a re-encode.
2. **The pixel difference between a composed quad lattice and a resampled `image`** (§2.4
   observation 3). The contracts say the filter is gone; how much that shows was not rasterised.
3. **The order `@rot` and a flip compose in** on one picture carrying both. FS-03 **OPEN-55** holds
   it open — *"§14.1 states each alone because each was measured alone, and the order the two
   compose in is not stated anywhere"* — and this RFC does not assume it. A matrix field is neutral
   on the question: the producer composes whatever order OPEN-55 settles into the six numbers, and
   the IR never learns there was an order. FS-19 §3 has already chosen **flip, then rotate** for a
   *shape*, reported `approximated` + W4216 under its own **OPEN-2**, and that is a sibling module's
   disposition rather than a measurement of Excel.
4. **A group's `a:xfrm` composing with a member picture's** — FS-03 OPEN-55 again, and 82 of the
   census's 150 pictures sit inside an `xdr:grpSp`. Also neutral on the delta, for the same reason.

### 2.10 Verdict on composition

**Split, and the split is the whole of this RFC's difficulty.**

- For **flips and quarter-turns** composition **succeeds**, exactly, at the cost of §2.7's table.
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
| P3 Words | **no** | `docs/PROJECTS.md` §5 reads `**Assigned team: ____**`; `docs/FS-WORDS/` still holds `FSW-00-scope.md` + `README.md` and none of the 12 chapters | no lane exists to attend |
| P4 ODS | **no** | `docs/PROJECTS.md` §6 reads `**Assigned team: ____**`; `docs/FS-ODS/` holds `FSO-00-scope.md` + `README.md` | no lane exists to attend |
| P6 Slides | **no** | `docs/PROJECTS.md` §8: *"Status: **DORMANT.**"* | no lane exists to attend |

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

**Validator rules added (FS-08 §7):**

| Check | Finding |
|---|---|
| a present `matrix` has exactly 6 entries | `InvalidMatrixLength` (reader-level for the JSON form; see below) |
| all 6 entries finite, non-NaN | `NonFiniteValue` — the existing code, with the new fields added to the walk |
| `a*d - b*c` is non-zero | `SingularMatrix` — a degenerate matrix collapses the picture to a segment, which no anchor Excel writes can produce (a zero-extent shape is refused by its own object model, FS-03 OPEN-49) and which an emitter would have to decide what to do with |
| `irVersion` accept-set widened from `{1.0}` to `{1.0, 1.1}` | replaces the current hard pin; charter §9 finding 2, measured in §8 |

**Reader strictness (FS-08 §6.1 rule 5).** `matrix` is a known member from 1.1 onward; a six-element
array of numbers is the only accepted form, and a wrong length, a non-number element or a nested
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
   (`private protected` constructor), and four switches over it handle `IrImageOp` today —
   `IrCanonicalJsonWriter.cs:180`, `IrValidator.cs:191`, `IrPlayback.cs:161`,
   `PngRasteriser.cs:381` — each with a fail-fast `default:` arm that exists precisely to catch a
   tenth op. A field adds a branch inside one arm; an op adds an arm to all four plus the parser's
   token table.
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
| **§3.1** | the `image` row's **Fields** and **Semantics** cells (§4.1's table row); the supporting-shapes block gains `IrMatrix`; the closed-hierarchy paragraph gains the new constructor parameter and keeps its "exactly nine sealed records" sentence, which this change does not touch |
| **§3.2** | *"No transforms/rotation matrices"* is narrowed: no transforms **except the `image` matrix**, with the reason (a raster's geometry is a sampling grid, a path's is a coordinate list) and the two sentences about rotated text and pre-flattened charts left standing unchanged |
| **§4** | unchanged — colour is untouched |
| **§5** | unchanged — z-order is untouched; a transformed picture is still one frame inside its own `save`/`clipRect`/`restore` at layer 7 |
| **§6** | the bullet list gains nothing; the matrix is doubles like every other number |
| **§6.1 rule 2** | `matrix` joins `dash`, `cap` and `join` in the write-only-when-non-default list, with the identity named as its documented default |
| **§6.1 rule 5** | `matrix` joins the absent-member default list |
| **§6.1 rule 6** | one sentence: the six entries round by the same algorithm, and `a`/`b`/`c`/`d` are dimensionless, so the quantum is angular rather than metric (§4.1's bound) |
| **§7** | three rows added to the checks table (`InvalidMatrixLength`, `SingularMatrix`, and the existing finiteness check's extension); the `irVersion` row's accept-set changes from the frozen `1.0` to `{1.0, 1.1}` |
| **§8** | unchanged — `--emit-ir` describes a surface whose shape does not move |
| **Fixtures** | one new row, `IR/image-matrix`, carrying the identity-absent case, a flip, a quarter turn and an arbitrary angle |
| **Open decisions** | nothing to open; nothing to close (FS-08 has never carried a row for this — the construct's open rows are FS-03's) |

**Other modules a reader arrives from (FS-00 §15 rule 3):**

| where | what the amendment says |
|---|---|
| **FS-03 §14.1** | the sentence *"Rotation and flip cannot be rendered faithfully against the IR as frozen"* is replaced by the rule: the producer composes `@rot` and the flips into one matrix about the frame box's centre and emits it on the `image` op; the `approximated` fallback narrows to the cases that stay unreachable (OPEN-55's composition order, if it is still open) |
| **FS-07 §3** | the Image compensation line — `cm = [w 0 0 -h x (y+h)]` — becomes that matrix **composed with** the op's, in a stated order, under the page's own `1 0 0 -1 0 H cm` |
| **FS-07 §4** | the Image row's operator sequence `q  w 0 0 -h x y+h cm  /Im<id> Do  Q` becomes the composed `cm` |
| **FS-07 §6** | unchanged for encodings; one sentence that a transform does not re-encode, which is what makes DCT passthrough survive a rotation |
| **FS-07 §11** | the Skia row gains the matrix — a `canvas.Save`/`Concat`/`DrawImage`/`Restore` around the existing call, with the resampler unchanged |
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
3. **Optional field, documented default, write-only-when-non-default.** The default is the identity
   `[1, 0, 0, 1, 0, 0]`; a producer that computes the identity must omit the member, and a writer
   that emitted it would produce a second spelling of one document. That is the rule §6.1 rule 2
   already enforces for three fields, and it is why this delta is additive rather than merely small.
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

| Artifact class | Path | Count today | Invalidated | Needing regeneration |
|---|---|---|---|---|
| IR goldens (`expected.ir.json`) | `spec/fixtures/*/` | **49** | **0** | 0 |
| — of those, documents carrying an `image` op | `spec/fixtures/IR/zorder-standard/` | **1** | **0** | 0 |
| Emitter fixture inputs (`input.ir.json`) | `spec/fixtures/PDF/`, `spec/fixtures/PNG/` | **13** | **0** | 0 |
| Non-canonical IR inputs | `spec/fixtures/IR/roundtrip-minimal/` | 1 | **0** | 0 |
| Text-front IR goldens (`*.runs.ir.json`, `*.decorations.ir.json`) | `spec/fixtures/TXT/` | **5** | **0** | 0 |
| Corpus baseline | `spec/corpus-baseline.json` | 1 file, **0 entries** | **0** | 0 |
| New goldens the accept branch owes | `spec/fixtures/IR/image-matrix/` | 0 | — | **1 new** |

Commands, not just the numbers:

```bash
git ls-files 'spec/fixtures/*/*/expected.ir.json' | wc -l            # -> 49
grep -rl '"op": "image"' spec/fixtures/                              # -> 1 file: IR/zorder-standard
git ls-files 'spec/fixtures/*/*/input.ir.json' | wc -l               # -> 13
git ls-files 'spec/fixtures/TXT/*/*.ir.json' | wc -l                 # -> 5
git ls-files spec/fixtures | awk -F/ 'NF>=5 {d=$3"/"$4; if(!(d in s)){s[d]=1;n++}} END{print n}'   # -> 272 fixture dirs
python -c "import json;print(len(json.load(open('spec/corpus-baseline.json'))['entries']))"        # -> 0
```

**"Invalidated" is 0 in every row, and that is the claim rung (c) has to make.** It holds for a
mechanical reason rather than by luck: every golden that carries no `image` op cannot be touched by
a field on `image`, and the one that does carries no transform, so its `matrix` is the identity and
is not written.

**What has changed since RFC-001, because the charter's §1.4 timing argument is about exactly this.**
That RFC counted **2** IR goldens out of 83 fixture directories, and no baseline tree at all. Today
it is **49 goldens out of 272 directories**, plus 13 emitter inputs and 5 text-front goldens, and
`spec/corpus-baseline.json` exists (empty). The blast radius of an IR change is growing at roughly
the rate the charter predicted. That is an argument for deciding this now either way, and it is not
an argument for deciding it *yes*.

---

## 7. Effect on every engine — the parity table

Filled from the source tree, per charter §9 finding 7. *"Can it produce this construct?"* means: can
it emit a picture turned or mirrored the way the source states it?

| Engine | Status (evidence, 2026-12-03) | Can it produce this construct today? | Must it change? | Impact |
|---|---|---|---|---|
| P1 Rendlio Sheets | the only lane with code. `src/Rendlio.Ir/` 21 `.cs`, `Rendlio.Layout/` 111, `Rendlio.Render.Pdf/` 26, `Rendlio.Render.Png/` 7 — the emitters that were empty scaffolds at RFC-001 are written, and `image` is the one op **neither** of them implements (`PdfSharpEmitter.cs:750` throws, `PngRasteriser.cs:381` refuses; FS-07 OPEN-7) | **No.** FS-03 §14.1's fallback reports it | **Yes, on accept** — and by the same child that first implements `image` at all, so the marginal cost is a composed matrix on a `cm` the PDF side already writes (FS-07 §3) and a `Concat` on the Skia side (§11) | the whole of §9's table |
| P3 Rendlio Words | spec-now, **no assigned team**; `docs/FS-WORDS/` = `FSW-00-scope.md` + `README.md`. Chapters 6 (floating objects) and 9 (DrawingML/theme, *shared with Slides*) are reserved and **not authored** | n/a — no code | **No, and this is the asymmetric row.** On accept it inherits the field and its chapter 6 can state a faithful rotation; on reject its chapter 6 inherits §2.7's workaround and §2.6's fallback | a rotated picture in a `.docx` is the same `a:xfrm` markup. The lane cannot sign for itself, which is §3's and §11's problem, not a technical one |
| P4 Rendlio ODS | spec-now, **no assigned team**, blocked on a counsel precondition; `docs/FS-ODS/` = `FSO-00-scope.md` + `README.md` | n/a — no code | No | ODF's `draw:frame` carries its own rotation; the same reasoning reaches it, unwritten |
| P6 Rendlio Slides | **DORMANT** (ops `docs/PROJECTS.md` §8), spec-blocked on P3's DrawingML chapters | n/a — no code | No | a rotated picture on a slide is not an edge case of PresentationML; it is ordinary. Recorded because the DrawingML module is explicitly shared, so this decision reaches a format whose lane cannot attend |

FS-08 §2 rule 4 requires parity across all implementations *"present and planned"*. **On the accept
branch that demonstration is possible but not complete today**: the one present implementation can
emit and read the field, and the three planned ones inherit it with no code to migrate — but
"inherit" is a statement about empty directories, which is exactly the structural bar RFC-001 §4.1
ground 3 identified for the op path and which applies, more weakly, to a field. It is weaker because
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

| # | Consequence | Where | Task id | Lane | Reviewer | Status |
|---|---|---|---|---|---|---|
| 1 | FS-08 spec text: op table §3.1 + semantics + §2 version table updated | engine `docs/FS/FS-08` | tasked on acceptance | P1 | the change window's review gate (§6.2: not the author) | **planned** — the exact section list is §4.4, so the task is written rather than scoped later |
| 2 | `IrOp.cs` model: new sealed record; closed-hierarchy note updated | `src/Rendlio.Ir/` | tasked on acceptance | P1 | review gate | **planned, and smaller than the row assumes** — no new record. One optional constructor parameter on `IrImageOp` and one new `readonly record struct IrMatrix` in `IrShapes.cs`. The closed hierarchy is untouched and stays nine |
| 3 | Canonical writer taught (key order, defaults-omitted, rounding for every new field) | `IrCanonicalJsonWriter` | tasked on acceptance | P1 | review gate | **planned** — one branch inside the existing `case IrImageOp` arm (`IrCanonicalJsonWriter.cs:180`), plus the write-only-when-non-default test against the identity |
| 4 | Reader taught; strictness for the new token/fields defined | `IrJsonParser` | tasked on acceptance | P1 | review gate | **planned** — `matrix` added to the `image` member set; wrong length, non-number element and nested container are hard failures; absent takes the identity |
| 5 | Validator: new rules + error codes; **version accept-set updated** (finding 2) | `IrValidator.cs` | tasked on acceptance | P1 | review gate | **planned, and it is this RFC's own debt** — §8. Two new codes (`InvalidMatrixLength`, `SingularMatrix`), the finiteness walk extended, and the `1.0` hard pin replaced by `{1.0, 1.1}` |
| 6 | `irVersion` bump recorded; accept-set decision for every tool (CLI, harness, tests) | FS-08 §2 + code | tasked on acceptance | P1 | review gate | **planned** — `IrJson.IrVersion`, the CLI's `--emit-ir` surface, the harness's golden reader, and every fixture that states a version. The 49 goldens keep `1.0` unless their producer opts in (§6) |
| 7 | PDF emitter implements the op; PDF/A implications checked; watermark + Signed Renditions unaffected | `Rendlio.Render.Pdf` | tasked on acceptance | P1 | review gate | **planned, and it is the same task as implementing `image` at all** (FS-07 OPEN-7). FS-07 §3 already writes `cm = [w 0 0 -h x (y+h)]` for an image, so the change is composing two matrices instead of building one. **PDF/A-2b is unaffected**: a `cm` is not a transparency group, a blend mode or an optional-content marker, and the watermark and Signed Renditions draw their own content |
| 8 | PNG emitter implements the op; rasterization/anti-aliasing rule specified for determinism | `Rendlio.Render.Png` | tasked on acceptance | P1 | review gate | **planned, and this is the row with real content.** FS-07 §11's row is `canvas.DrawImage(img, destRect, SKSamplingOptions(SKCubicResampler.Mitchell))`; the change is a `Save`/`Concat`/`DrawImage`/`Restore`. The resampler is already pinned, so the **rule** exists — what the row still owes is the measurement that a rotated draw agrees with the rasterised PDF within `PNG/pdf-raster-agreement`'s threshold, which is a *threshold* rather than byte equality (FS-07 Fixtures: *"pixel diff below harness threshold"*) and is where two consumers of one matrix can legitimately differ |
| 9 | New golden fixtures covering the construct (incl. edge values); all existing goldens re-run byte-identical | `spec/fixtures/IR/` | tasked on acceptance | P1 | review gate | **planned** — one new `IR/image-matrix` (identity-absent, flip, quarter turn, arbitrary angle, and the `-0` spelling of §5 item 4). The 49 existing goldens must re-run byte-identical, which is §6's additivity proof rather than a formality |
| 10 | Corpus baselines re-run; zero drift confirmed | harness | tasked on acceptance | P1 | review gate | **planned, and trivially satisfiable today** — `spec/corpus-baseline.json` carries 0 entries (§6), so the row is a real obligation whose current cost is zero. It will not stay zero |
| 11 | Feature registry / compat-report: feature ids + W-codes if the construct can be partial | `spec/features.yaml`, FS-09 | tasked on acceptance | P1 | review gate | **planned, and the construct IS partial** — FS-03 OPEN-55 leaves the flip-and-rotate composition order unstated, so a matrix-capable emitter still owes an `approximated` entry for a frame carrying both. The row is owed against FS-01 §2.1's `F-IMG-picture`; inventing the id here would be the guess CONTRIBUTING.md's first rule forbids |
| 12 | Analyzers still pass on all new code paths (determinism + banned APIs) | `Rendlio.Analyzers` | tasked on acceptance | P1 | review gate | **planned** — RENDLIO001/002 forbid clock, network and randomness; a matrix is arithmetic on doubles and reaches none of them. Named rather than blank because the *producer* side of the accept branch computes cosines, and `Math.Cos` is deterministic per IEEE-754 binary64 but its last-bit agreement across platforms is the class RE-679 belongs to — the row's real content is that the producer must round into the canonical 1e-4 before the value is compared, not after |
| 13 | Cross-platform verification: Windows and Linux CI legs render the new construct identically | CI | tasked on acceptance | P1 | review gate | **planned, and it is row 8's other half.** `PNG/pdf-raster-agreement` and the new golden must hold on both legs. The platform-sensitivity checklist (`docs/DEVELOPMENT.md` §6) is the gate the implementing diff runs |
| 14 | FAMILY-CONTRACTS row added in the same change window | ops `FAMILY-CONTRACTS.md` | tasked on acceptance | ops | review gate | **planned** — charter §6.3's register rule attaches to an accepted addition, and rung (c) is an addition. The row records IR 1.1 and the one field |
| 15 | Registered future consumers notified as tasks in *their* backlog: SVG emitter (View), Verify/diff, WASM-port conformance suite | ops handover docs | tasked on acceptance | ops | review gate | **planned, and this is the expensive row a rung-(b) outcome would not have.** RFC-001 §9 row 15 said so in advance: *"Had it been rung (c), this row would have been the expensive one."* An SVG emitter maps the matrix to a `transform` attribute for free; a WASM port must implement the same rounding; Verify/diff must know that two documents differing only by an identity-vs-absent matrix cannot exist (§6.1 rule 2 makes one spelling) |
| 16 | Docs surfaces that describe the IR (`--emit-ir` docs, public schema notes) updated | engine + site docs | `RE-1299` | P1 | `RE-1299`'s review gate (§6.2: not the author) | **DONE for this window** — this file is the only docs artifact this change produces. FS-08 §8's `--emit-ir` text describes a surface whose shape does not move, and no public schema note describes the IR (FS-08 §2 rule 4: *"never published as an external spec"*) |

Per §6.2 the reviewer on row 16 is not its author: it is carried by the review gate on
`RE-1299`, a different pass than the one that wrote it.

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
   than on none of them.
3. **A second lane is staffed and writes its floating-objects chapter.** `FSW-06` and `FSW-09` are
   reserved and unauthored (§7); a chapter that has to state what a rotated picture does will ask
   this question again, with a lane in the room that can sign.
4. **`F-PDF-images` lands without the field.** The timing argument in §1 expires the moment the
   images child ships: after it, adding the field is a change to shipped behaviour rather than a
   parameter on a seam nobody has crossed yet.

---

## 11. Decision

**Answer: recommended (c) ACCEPT as an additive, versioned change — and NOT TAKEN HERE.**

Rung (c) requires per-lane sign-off (charter §4 step 4), three of the four lanes are unstaffed (§3,
§7), and hard rule 9 forbids reading their silence as a yes. This RFC therefore **escalates to the
operator as the process problem hard rule 9 describes**, with the recommendation below as its
content. It does not accept itself, and no lane is bound by it.

**Rationale (the durable artifact).**

The construct is real and measured: 10 flips and one 270 degree turn among 150 anchored pictures in
35 vendor templates, in one workbook in six; and Excel expresses every one of them as a matrix over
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
to `save`/`restore`'s stated semantics on top. The field costs a branch in four switch arms; the op
costs a tenth arm in all of them and widens the language to text and paths, which FS-19 §2 and
FS-08 §3.2 have already solved exactly by pre-transforming coordinates. **Only a raster cannot be
pre-transformed at an arbitrary angle without resampling, because its geometry is a sampling grid
rather than a coordinate list** — that one sentence is the whole justification for the field, and it
is also why it must not be any wider.

**Three facts make the timing unusually favourable and are the reason this is filed now rather than
with the images child.** Neither back-end implements `image` at all yet (FS-07 OPEN-7), so on the
accept branch there is no rework and no shipped construct to migrate. Of 49 IR goldens exactly one
carries an `image` op and none carries a transform, so §6's "Invalidated: 0" is mechanical rather
than lucky. And the PDF side already writes a matrix for every image (FS-07 §3), so the emitter
change is composing two matrices rather than inventing one.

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
partly unmeasured (§2.7's last row), so "(b) is free" is not yet a measured claim either. **The
choice between (b) and (c) here is a judgement about a sample size, and it belongs to the escalation
rather than to the proposer.**

**Workaround — written down under hard rule 10 whatever the decision is, because the next lane
should inherit it rather than re-derive it.** For `@flipH`, `@flipV` and `@rot` at a multiple of 90
degrees, with no IR change:

1. permute the decoded sample grid — a mirror is an index reversal, a quarter turn a transpose;
2. re-encode deterministically (a first-party encoder, for FS-00 §3 R4's reason and RE-679's);
3. register the result as its own `IrImage`, with its own SHA-256, and emit an ordinary
   `image` op over the frame rectangle — the quarter-turn case over the rectangle §14.1's rotation
   about the centre produces, whose sides are swapped;
4. report nothing: this is faithful, not approximated. Excel's own output is reproduced.

Its costs are §2.7's table, and the two that decide whether it is cheap are unmeasured: the media
types of the ten flipped census pictures, and whether a producer-stage deterministic encoder is
built or borrowed. For any other angle the workaround does not exist and FS-03 §14.1's fallback
stands: the untransformed picture plus one `F-IMG-picture` occurrence at `approximated`.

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

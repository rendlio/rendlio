# PNG/pdf-raster-agreement

**Exercises:** FS-07's two agreement points — the shared `GlyphPlacement.Resolve`
(`xAbs_k = x + Σ_{i<k} adv_i + dx_k`, `yAbs_k = y + dy_k`, FS-07 §4) and the shared
`EmitterStrokeState`, whose constants §11 requires to "equal §4's PDF stroke state" — over **one**
display list that both back-ends draw.
**Features:** `F-PNG-raster`. Its row lists this directory alongside `PNG/deterministic-encode`,
`PNG/dpi-scaling` and `PNG/text-placement`.
**Owning FS section:** FS-07 §4 (op → PDF operator mapping, the `TextRun` row), §10–§11 (PNG
output and the op → Skia mapping), and the Fixtures row of the same module.

## Intent

The PDF and PNG paths render the same `DocumentIr` through two different back-ends. FS-07 makes
them agree **by construction in exactly two places** — one `GlyphPlacement.Resolve` and one set of
stroke constants — and neither is enforced by the type system. Written twice, the two would still
compile, still pass their own suites, and disagree; and the disagreement would not surface as one
bug in one emitter but as `C-TEXT-*` findings spread across the corpus (`docs/RUBRIC.md` §3.1).

This directory is the cheap, in-repo signal that fires first. Its page is chosen to be the
*disagreement surface* rather than a pretty picture: every op on it is one where the vector row and
the raster row of FS-07 say the same thing in two vocabularies, and could be made to say different
ones by an edit to either.

| the surface | why it is on this page |
|---|---|
| a text run with a glyph at `dy ≠ 0` | §4 branches on it — a run whose `dy` are all 0 is one `TJ` array, and a raised glyph starts a fresh `Tm`. §11 has no such branch: it draws every glyph out of the same resolved array. So it is exactly where the two paths could part company. |
| three `strokePath`s carrying all three `cap` and all three `join` values | FS-07's Fixtures row asks for it in those words: "the pair of tables above agrees only if the two back-ends draw each of the six the same way" (§4's `J`/`j` operands against §11's `SKStrokeCap`/`SKStrokeJoin`). |
| a dashed stroke, and a solid one | the dash phase and the miter limit are `EmitterStrokeState`'s, not either back-end's — FS-08 §3.1 puts neither on either op. |
| a `line` op | FS-08 §3.1 gives it no `cap` and no `join`, so both back-ends read `EmitterStrokeState.LineOpCap`/`.LineOpJoin` for it. The op before it on this page is the square/bevel stroke, so a back-end that inherited the previous paint writes the wrong two. |
| an even-odd `fillPath` | PDF has no operand for the winding rule — it has two operators — where Skia has an `SKPathFillType`. The path is a pentagram, so the two rules are different pixels here. |
| a nested clip | `q`/`re W n`/`Q` against `Save`/`ClipRect(Intersect)`/`Restore`. The inner clip is the left half of the outer one, and the op after the inner `Q` reaches past **both** edges, so a replace-instead-of-intersect and a failure to pop are separately visible. |
| a fill at alpha < 255 | §5's `ExtGState` and a `gs` prefix on one side; a paint colour and Skia's compositor on the other. |

## Inside the page

288 × 216 pt, white. Points, top-left origin, +y down (FS-00 §6).

| # | op | geometry | colour |
|---|---|---|---|
| 1 | `fillRect` | the whole page | `#ffffffff` |
| 2 | `save` | | |
| 3 | `clipRect` | `(186, 24)` 72 × 48 — the **outer** clip | |
| 4 | `save` | | |
| 5 | `clipRect` | `(186, 24)` 36 × 48 — the **inner** clip, the outer one's left half | |
| 6 | `fillPath` `evenodd` | a pentagram, centre `(222, 52)`, circumradius 46 | `#ed7d31ff` |
| 7 | `restore` | pops the inner clip | |
| 8 | `fillRect` | `(228, 30)` 40 × 36 | `#ffc000ff` |
| 9 | `restore` | pops the outer clip | |
| 10 | `strokePath` | chevron + cubic from `(12, 38)`, width 8, dash `[12 14]`, **butt / miter** (FS-08 §3.1's defaults, so the file carries neither key) | `#4472c4ff` |
| 11 | `strokePath` | the same path 40 pt lower, solid, **round / round** | `#c00000ff` |
| 12 | `strokePath` | the same path 80 pt lower, dash `[12 14]`, **square / bevel** | `#00b050ff` |
| 13 | `line` | `(12, 144)` → `(156, 144)`, width 2 | `#7030a0ff` |
| 14 | `text` | Carlito Regular at 32 pt, pen origin `(20, 192)` — the run below | `#1f3864ff` |
| 15 | `save` | | |
| 16 | `fillRect` | `(12, 176)` 132 × 28 — half-opaque, over the lower part of the run | `#4472c480` |
| 17 | `restore` | gives the opacity back | |

**Why the translucent fill is wrapped in `save`/`restore`.** FS-07 §4 writes a `gs` only below
alpha 255 and §5 mints no `ExtGState` for 255, so an opaque op after a translucent one **in the same
scope** would be painted translucent — a wrong page from a display list FS-08 admits. FS-07
**OPEN-13** owns that question and the emitter refuses the sequence rather than inventing a rule for
it; a `q`/`Q` pair around the translucent op restores opacity properly and is the route OPEN-13
records as accepted. This fixture takes it, so the page is one both back-ends draw rather than one
the vector side declines.

**Why the three strokes are one path three times.** Everything but the cap, the join, the dash and
the colour is held constant, so a probe behind their shared start point measures the cap alone: a
butt cap ends at the endpoint, a round one reaches 4 pt past it in a semicircle, and a square one
reaches the same distance but fills the corners the semicircle does not. Their dash gaps are 14 pt
against a square cap's 8 pt of projection — a gap narrower than the projection is closed by the caps
on either side of it and the stroke renders solid, which is not a defect but is a fixture that has
stopped testing its own subject (`PDF/dash-strokes`' README records the measurement).

**Why the clipped rectangle overhangs.** Op 8 runs from x 228 to x 268. The inner clip ends at 222,
so the rectangle is visible **at all** only if op 7 gave that clip back; the outer clip ends at 258,
so it stops there although the op itself does not — which says the outer clip is still in force.
One op, both halves of the nesting rule.

### The run

`Reno`, four glyphs of Carlito Regular at 32 pt, pen origin `(20, 192)`. One glyph is raised, one is
pulled left and one is pushed right, so §4's branch is taken once and the array is split in two.

| k | gid | char | `advPt` | `dxPt` | `dyPt` | `Σ_{i<k} adv` | **`xAbs`** | **`yAbs`** |
|---|---|---|---|---|---|---|---|---|
| 0 | 33 | R | 17.375 | 0 | 0 | 0 | **20** | **192** |
| 1 | 59 | e | 15.9219 | −2 | 0 | 17.375 | **35.375** | **192** |
| 2 | 109 | n | 16.8125 | 0 | −6 | 33.2969 | **53.2969** | **186** |
| 3 | 111 | o | 16.875 | 2.5 | 0 | 50.1094 | **72.6094** | **192** |

The last three columns are the arithmetic, not a capture: `Σ_{i<k} adv` is the running sum of the
`advPt` column **up to but not including** row `k`, `xAbs` is `20 + Σ + dx`, and `yAbs` is
`192 + dy`. That is FS-07 §4's `xAbs_k = x + Σ_{i<k} adv_i + dx_k`, `yAbs_k = y + dy_k`, and it is
the one thing in this fixture both suites are held against — the vector half compares it with what
`GlyphPlacement.Resolve` returns and with the positions it reads back out of the produced content
stream; the raster half compares it with where the ink lands.

In the content stream that is: one `TJ` array over glyphs 0 and 1, then a fresh `Tm` and a bare `Tj`
for glyph 2, then a fresh `Tm` and a new `TJ` array for glyph 3. In the raster it is four calls to
`canvas.DrawPath` at four origins, with no branch at all.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |

There is **no `input.xlsx`**: this is an *emitter* fixture, for the reason
`PNG/dpi-scaling/README.md` states at length — FS-07 §1 states the PDF emitter's contract over a
`DocumentIr` and §10 rasterises PNG from the same one, never from a workbook and never from the PDF.
The registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md` §6.5.

There is also **no golden content stream and no `expected.pdf`**. `PDF/dash-strokes` owns the golden
operator text for the stroke rows and `PDF/min-text` owns it for the text row over a real FS-06 §11
subset; what this directory asserts is read back out of the produced stream and compared with the
shared definitions, so a golden here would pin the `TJ` numbers of a handoff the vector suite
synthesises — a golden that follows the test rather than the FS.

## Provenance

The **glyph ids and advances are ground truth read out of the committed font's own binary tables**;
everything else is synthetic and chosen for the arithmetic above.

- `fonts[0].sourceSha256` is the real digest of `src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf`
  (`f6418f70…`, the one `src/Rendlio.Text/Assets/manifest.json` records), so the face this fixture
  names is the face its assertions hand to the rasteriser.
- `gid` came from that file's `cmap` and `advPt` from its `hmtx`, at `head.unitsPerEm` 2048:
  `advPt = advanceUnits × 32 / 2048`. R 1112, e 1019, n 1076, o 1080. Three of the four are exact at
  this size; `e` (15.921875) is written in FS-08 §6.1 rule 6's canonical form, which is
  round-half-to-even at 1e-4 — hence 15.9219. The four rows are the subset of
  `PNG/text-placement`'s seven that this page needs, and that fixture's README carries the same
  reading with its cross-check against `tests/Rendlio.Text.Tests/CarlitoTables.cs`.
- `dx`, `dy`, the origins, the page size, the colours, the paths and the two clips are synthetic.
  Nothing here is a claim about what a shaper would produce — only about what two back-ends must do
  with what they are given.
- The pentagram's vertices are `centre + 46 × (cos, sin)(−90° + 72°i)` — so `v0` is straight up at
  `(222, 6)` and the rest follow clockwise — drawn in the star order `v0 v2 v4 v1 v3`, each
  coordinate in FS-08 §6.1 rule 6's canonical 1e-4 form. Its core has winding number 2 and crossing
  count 4, which is what makes `nonzero` and `evenodd` different pixels rather than two spellings of
  one picture.
- `meta.sourceSha256` is the SHA-256 of the **empty** byte string (`e3b0c442…b855`) because this
  fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `images` is empty: images are `PDF/image-*`'s and are unreachable at M1 (FS-07 OPEN-7).

## The pinned page — 600 dpi, one table, both platforms

FS-07's Fixtures row takes this page at **600 dpi**, which is the top of §10.1's range and the page
the gated half below will diff. `tests/Rendlio.Render.Png.Tests/Fs07RasterAgreementFixtureTests.cs`
holds the constants; the win-x64 run and the linux-x64 run each assert against **these** values,
never against each other, for the reason `TXT/subset-determinism`'s README gives.

| dpi | surface | raw `Rgba8888` SHA-256 | encoded length | encoded PNG SHA-256 |
|---|---|---|---|---|
| 600 | 2400 × 1800 px | `99be10f35d6bfc4257faff6c4458f7386b5c543cbc5f357e1a9c96ce6c8b4843` | 80 927 bytes | `15012a7001550249907428421d55235912bb2dc050b7ac7ee997862cfd530d6f` |

**This is not an oracle.** Nothing outside this repository knows what SkiaSharp 3.119.0 should
rasterise this display list to. It is a change detector for the two things FS-07 §8 forbids — bytes
moving without a commit, and bytes that depend on the platform — and it is the one assertion here
that covers all six `cap`/`join` values at once, along with the dash phase, the nested clip and the
alpha composite. Anything that moves a pixel of this page moves it. A SkiaSharp bump moves it and is
expected to: whoever takes it replaces the constants **and this table** together (a test holds the
two in step) and re-runs the Linux leg before believing either. A move that is red on **one**
platform only is not a stale pin — it is the disagreement this directory exists to catch, and it is
reported with both digests rather than tolerated.

**The miter *limit* is the one shared constant this page cannot show, and the omission above is
deliberate.** A limit only becomes visible where a join's miter ratio exceeds it, and no join here is
close: the chevron's sharpest vertex `(48, 20)` has an interior angle of 126.87°, so its ratio is
`1/sin(63.435°)` = **1.118**, and the `L`→`C` join at `(84, 38)` is flatter still at **1.0006**. So
every limit from ~1.12 upward — 4, 10, 100 — draws this page identically, and a raster back-end that
stopped reading `EmitterStrokeState.MiterLimit` and took Skia's own default of 4 would be invisible
to the digest. That is measured, not reasoned: `StrokeMiter = 4.0f` leaves the raster suite green,
and only a gross `1.0f` moves a pixel. The gap is filed as **RE-982**. Two things it is *not*: the
constant's **value** is pinned, by the vector suite's literal `" 10 M"` beside the operand it spells
from `EmitterStrokeState.MiterLimit`; and the six **`cap`/`join` values** are covered here — at ratio
1.118 with a 4 pt half-width the miter tip stands 4.472 pt off the vertex against the bevel chord's
4 pt, a sliver about 3.9 px deep at 600 dpi, which the digest does see.

## Live and Gated — what this directory asserts today

FS-07's Fixtures row for `PNG/pdf-raster-agreement` reads: "PNG at 600 dpi vs rasterised PDF page:
pixel diff below harness threshold, over a display list carrying all three `cap` and all three
`join` values". **The rasterised-PDF side of that comparison is not written yet.** FS-13 §3 step 2
pins the renderer — pdfium through the `PDFtoImage` package, at 5.1.1, with its licence chain in
`docs/adr/012-pdfium-rasteriser-licence-chain.md`.

**What is missing is neither the rasteriser nor the number: it is the comparison.** The renderer is
reachable from the suite that owns this row — `tests/Rendlio.Harness.Pipeline` has held the
`PackageReference` since RE-1047, and RE-1099 gave `tests/Rendlio.Render.Png.Tests` a
`ProjectReference` to it, which is also what settled the licence question that edge raises (pdfium
follows it; `PdfPig` does not, so FS-12 §15.6's containment of the PDF *reader* survives). And
FS-13 §3 step 4 already states the harness threshold FS-07's row defers to — global SSIM below
**0.9700** raises `M-SSIM-FLOOR`, over an 11×11 Gaussian window with σ = 1.5, K1 = 0.01, K2 = 0.03,
L = 255, stride 1, no downsampling, on the `Y = round(0.299R + 0.587G + 0.114B)` grayscale
derivation step 2 defines. So the gated half has a number to consume and a renderer to consume it
with, and what it still owes is the diff itself — which is a different sentence from "there is no
threshold" and is why nothing here invents one.

**And it has one reconciliation to make first, which is stated here rather than left to be
discovered: step 2 rasterises at 150 dpi, while FS-07's row and this fixture are at 600.** That is
not a contradiction — step 2 is the corpus pipeline's resolution and FS-07's row is this fixture's —
but the gated half has to say which parameters it takes from where, and it is the first decision it
owes.

So this directory ships the half that needs no rasteriser, and says which half that is. RE-692
landed the fixture and the Live rows; the pixel-diff half is filed as a gated follow-up, **RE-976**,
which waited on the FS-13 front for the packaging and no longer does — RE-1099 cleared it — and
which, when it lands, flips the Gated rows and deletes this paragraph.

| state | assertion | where |
|---|---|---|
| **Live** | every glyph reaches the PDF content stream at the position `GlyphPlacement.Resolve` puts it — read back out of the `Tm` origins and `TJ` adjustments, under two deliberately different font handoffs | `tests/Rendlio.Render.Pdf.Tests/PdfRasterAgreementFixtureTests.cs` |
| **Live** | every glyph's ink lands at those same positions in the raster, compared against a reference render that takes its outlines from a second, independent decoder of the same face | `tests/Rendlio.Render.Png.Tests/Fs07RasterAgreementFixtureTests.cs` |
| **Live** | the table above is what `GlyphPlacement.Resolve` returns — asserted by both suites, so the two sides are held against one written-down answer rather than against each other | both |
| **Live** | every stroke writes §4's `J`/`j` operand for the value its op carries, read out of FS-07's own six-row table; the `line` op writes `EmitterStrokeState.LineOpCap`/`.LineOpJoin` and not the previous op's | `…/PdfRasterAgreementFixtureTests.cs` |
| **Live** | every stroke writes `EmitterStrokeState.MiterLimit` and `EmitterStrokeState.DashPhase`, spelled from the constants rather than from literals | `…/PdfRasterAgreementFixtureTests.cs` |
| **Live** | the three caps are three different pictures in the raster, separated by pixel probes behind the strokes' shared start point | `…/Fs07RasterAgreementFixtureTests.cs` |
| **Live** | the nested clip intersects and is given back; the even-odd core is unpainted; the translucent band composites over the glyphs it covers | `…/Fs07RasterAgreementFixtureTests.cs` |
| **Live** | the page at 600 dpi hashes to the table above on both platforms | `…/Fs07RasterAgreementFixtureTests.cs` |
| **Gated** | the emitted PDF's page rasterised at 600 dpi through FS-13 §3 step 2's `PDFtoImage` renderer — whose own step rasterises at 150, so which resolution and which parameters this fixture takes is RE-976's first decision | RE-976, waiting on the FS-13 front |
| **Gated** | the pixel diff of that raster against the PNG above, **below the harness threshold** — FS-13 §3 step 4's SSIM floor of 0.9700 under its own window, σ, K1, K2, L and stride, taken from the harness front and not invented here | RE-976, waiting on the FS-13 front |

Nothing in this directory stubs the diff, and the 0.9700 above is **quoted from FS-13 §3 step 4, not
chosen here** — no assertion in this directory reads it, and no tolerance of any kind is written into
one. A number invented to stand in for a threshold, or a threshold copied out of the harness and
then adjusted until a page passed, would each be the silent approximation FS-00 §10 forbids, in the
one place the whole fixture exists to make loud.

## What a red here means

- **A glyph position moved.** Either `GlyphPlacement.Resolve` changed, or one of the two back-ends
  stopped calling it. FS-07 §4 says the home of that function and why there is one of it; a
  back-end that computes its own is the defect, not the fixture.
- **A stroke operand moved.** Either FS-07 §4's six-row table was edited (the vector suite reads it
  out of the FS file, so an edit there moves the expectation with it, deliberately), or an emitter
  narrowed a `cap`/`join` — which FS-07 OPEN-5 resolved against, and for which no feature row and no
  `W7xxx` code exist, so it would be unfaithful **and** silent.
- **The pinned digest moved on one platform only.** Not a stale pin. Report it with both digests.
- **The pinned digest moved on both.** A deliberate change somewhere, or a SkiaSharp bump; re-bless
  the constants and this table together and re-run the Linux leg.

And one thing a **green** here does not mean, because a reader with a coverage question arrives at
this section: **the raster side's miter limit is not covered by this page.** No join on it has a
miter ratio above 1.118, so any limit at or above that is the same picture and a rasteriser that
stopped reading `EmitterStrokeState.MiterLimit` would pass — measured, and filed as **RE-982**.
Closing it needs a display list with a much sharper join, which is a different page from this one;
the pinned table above says the same thing where the claim is made.

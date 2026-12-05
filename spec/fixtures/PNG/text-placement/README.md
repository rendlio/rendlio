# PNG/text-placement

**Exercises:** FS-07 §4's shared `GlyphPlacement.Resolve` —
`xAbs_k = x + Σ_{i<k} adv_i + dx_k`, `yAbs_k = y + dy_k` — and FS-07 §11's `TextRun` row, which
draws a shaped run at those positions as glyph outlines; and, since FS-07 OPEN-14, §8's
cross-platform byte identity for a page of text, pinned below.
**Features:** `F-PNG-raster` (the raster path this row lands in). Its row lists this directory
alongside `PNG/dpi-scaling`.
**Owning FS section:** FS-07 §4 (the formula and where the function lives), §11 (the op → Skia
mapping and the `fontId` → face seam).

## Intent

One page, two runs of the same seven glyphs, and a rule drawn along each run's baseline. Three
things are separable here that a plainer run cannot separate, and each of them is a way an
implementation can be wrong while still producing a line of text that looks like text.

| # | The reading this fixture excludes | What it would look like |
|---|---|---|
| 1 | the pen advances **before** the glyph it belongs to | every glyph one advance too far right — a run that still reads as a word, shifted |
| 2 | `dx` / `dy` move the **pen** rather than the glyph | the arch below collapses into a descending stair, and everything after glyph 3 slides 2.5 pt right |
| 3 | `dir: "rtl"` needs handling of its own | the second run comes out mirrored, or laid out twice |

Reading 1 is what FS-07 §4's `Σ_{i<k}` says and FS-08 §3.1 restates from the other side: a glyph
"draws at `pen + (dxPt, dyPt)` and then the pen advances by `advPt`". Reading 2 is why **a fixture
whose every `dy` is 0 is not enough** — with no offsets at all, §4's formula and a naive pen walk
agree on every glyph, so a run without them cannot tell them apart. Reading 3 is FS-08 §3.1's
"glyphs are already in visual order", asserted as a case rather than as a comment.

## Inside the page

144 × 132 pt, white, with a 0.5 pt grey rule across each of the two baselines.

### The run

`Rendlio`, Carlito Regular at 32 pt in `#1f3864`, pen origin `(24, 54)`. The offsets put the word in
a shallow arch, which is what makes reading 2 visible rather than merely assertable: `dy` steps
0 → −3 → −6 → −8 → −6 → −3 → 0 (negative is up — FS-00 §6 has +y down), and two glyphs also carry a
`dx`, one negative and one positive.

| k | char | gid | `advPt` | `dxPt` | `dyPt` | `Σ_{i<k} adv` | **`xAbs`** | **`yAbs`** |
|---|---|---|---|---|---|---|---|---|
| 0 | R | 33 | 17.375 | 0 | 0 | 0 | **24** | **54** |
| 1 | e | 59 | 15.9219 | −2 | −3 | 17.375 | **39.375** | **51** |
| 2 | n | 109 | 16.8125 | 0 | −6 | 33.2969 | **57.2969** | **48** |
| 3 | d | 55 | 16.8125 | 2.5 | −8 | 50.1094 | **76.6094** | **46** |
| 4 | l | 1140 | 7.3438 | 0 | −6 | 66.9219 | **90.9219** | **48** |
| 5 | i | 98 | 7.3438 | 0 | −3 | 74.2657 | **98.2657** | **51** |
| 6 | o | 111 | 16.875 | 0 | 0 | 81.6095 | **105.6095** | **54** |

Glyphs 1 and 3 each carry a **non-zero `dx` and a non-zero `dy`**, which is the case the PDF path
handles differently — FS-07 §4 emits a run whose `dy` are all 0 as one `TJ` array and starts a fresh
`Tm` at the absolute position of any glyph with `dy ≠ 0` — so it is the one both back-ends have to
agree on through the same function rather than through the same intention.

The three columns after the offsets are the arithmetic, not a capture: `Σ_{i<k} adv` is the running
sum of the `advPt` column **up to but not including** row `k`, `xAbs` is `24 + Σ + dx`, and `yAbs` is
`54 + dy`. Every one of them is exact in binary64 — the values above are the committed ones, and
nothing here rounds.

### The second run

The same seven glyphs, the same size and colour, the same `xPt`, `dir: "rtl"`, and
`yBaselinePt: 108` — exactly 54 pt below the first. Nothing else differs, so **the two runs must
rasterise to the same pixels, translated**: at 144 dpi that is a whole 108 px, so the comparison is
exact rather than approximate. A back-end that read `dir` at all — reversing the glyph order,
mirroring the run, or laying it out from the right edge — reddens on a page that still contains
seven glyphs of the right font at the right size.

Carlito is used for a run marked `rtl` deliberately, and the fixture is honest about it: the face
covers no right-to-left script (its `cmap` maps neither U+05D0 nor U+0627 — `TXT/rtl-detect-m1`
records the same absence, as four `.notdef`s). Real Hebrew would give this row nothing to compare
against; the same glyphs under both directions give it an exact control, which is a stronger form
of the claim than a picture nobody can check.

### The baseline rules

`yBaselinePt` is the **baseline**, not the ascender (FS-00 §6, FS-08 §3.1), and the two rules are
what make that falsifiable. `Rendlio` has no descender in any of its seven letters, so on a correct
render every pixel of ink sits on or above its rule. A back-end that treated the origin as the top
of the em box would drop the whole word about 30 pt — a page of the right size, with the right
glyphs, in the wrong place, and no other assertion here would notice.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |

There is **no `input.xlsx`**: this is an *emitter* fixture, for the reason
`PNG/dpi-scaling/README.md` states at length — FS-07 §1 states the PDF emitter's contract over a
`DocumentIr` and §10 rasterises PNG from the same one, never from a workbook and never from the
PDF. The registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md` §6.5.

## Provenance

The **glyph ids and advances are ground truth read out of the committed font's own binary tables**;
everything else is synthetic and chosen for the arithmetic above.

- `fonts[0].sourceSha256` is the real digest of
  `src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf` (`f6418f70…`, the one
  `src/Rendlio.Text/Assets/manifest.json` records), so the face this fixture names is the face its
  assertions hand to the rasteriser — not a plausible-looking digest.
- `gid` came from that file's `cmap` and `advPt` from its `hmtx`, at `head.unitsPerEm` 2048:
  `advPt = advanceUnits × 32 / 2048`. R 1112, e 1019, n 1076, d 1076, l 470, i 470, o 1080.
  Five of the seven are exact at that size; `e` (15.921875) and `l`/`i` (7.34375) are written in
  FS-08 §6.1 rule 6's canonical form, which is round-half-to-even at 1e-4 — hence 15.9219 and
  7.3438. The committed numbers are the ones the arithmetic above uses, so the table and the file
  agree digit for digit.
  The same reader's numbers for other glyphs of this face are pinned independently in
  `tests/Rendlio.Text.Tests/CarlitoTables.cs` — `i` is gid 98 with advance 470 there too, and
  `maxp.numGlyphs` 2783 and `unitsPerEm` 2048 match, which is what makes this reading checkable
  rather than asserted.
- `dx`, `dy`, the origins, the page size, the colours and the two rules are synthetic. They are
  chosen so that each of the three readings in "Intent" moves a pixel, and they are not measured
  from anything — nothing here is a claim about what a shaper would produce, only about what an
  emitter must do with what it is given.
- `meta.sourceSha256` is the SHA-256 of the **empty** byte string (`e3b0c442…b855`) because this
  fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `images` is empty: images are `PDF/image-*`'s subject, and §11's raster row does not draw
  one at M1 — OPEN-7's open half, the PDF half having closed with RE-1231.

## Cross-platform pins — FS-07 OPEN-14

FS-07 §8's acceptance has the corpus sample "emitted on linux-x64 and win-x64 … and cross-compared",
and this page is where that was first found to fail. §11's `TextRun` row used to draw a positioned
`SKTextBlob`, which hands each glyph to the platform's scaler — DirectWrite on Windows, FreeType on
Linux — and the two compute anti-aliasing coverage differently. RE-679's release-shape gate hashed this
page's raw `Rgba8888` surface through that row on both platforms, on the same SkiaSharp 3.119.0:

| dpi | win-x64 (retired blob row) | linux-x64 (retired blob row) |
|---|---|---|
| 144 | `e0ca5ecdd3210169526d79ed983c255b4d2065912611eb7ffe8aa00b86daaa41` | `846f2f51ce48d6bbacc426abdf1bc53cf72f02226058952dabf53697f7180e43` |
| 300 | `acb54f083a484e9ad4801637ce5b4f85ec3c974573fb615dea4dd135aace7da6` | `a572aef0d09feef7669f69cb7bcd2b437408421f351b872a655e91ee0bd60ec9` |

The text-free `PNG/dpi-scaling` hashed the same on both, so the divergence was glyph rasterisation
alone. RE-937 answered it in two rounds. The first drew each glyph as its *outline* through
`canvas.DrawPath` — Skia's own scan converter, the same code on every platform and the converter every
other §11 row already uses — with the outline taken from the scaler (`SKFont.GetGlyphPath`) and every
coordinate snapped back onto the design grid `sizePt / (2 × unitsPerEm)`; measured the same day, the
same way, that rasterised this page to **one** digest per resolution on both platforms. The second
round walked every glyph of every vendored face and found that a scaler's outline is not always the
record's (the paragraph after the pins), so §11 now reads the outline out of the face's own `glyf`
record instead (`src/Rendlio.Render.Png/TrueTypeFace.cs`): integer decoding, one binary64 scale, no
scaler at all. On these seven glyphs the two routes are the same numbers — the snap had recovered
exactly the record's geometry — so the table below is unchanged from the first round, and it is what
the `glyf` route pins.

**The pinned values.** `tests/Rendlio.Render.Png.Tests/Fs07TextPlacementFixtureTests.cs`, over the
committed page, SkiaSharp 3.119.0 — one table that the win-x64 run and the linux-x64 run each assert
against, never against each other, for the reason `TXT/subset-determinism`'s README gives and
`PNG/deterministic-encode` already applies to a text-free page:

| dpi | surface | raw `Rgba8888` SHA-256 | encoded length | encoded PNG SHA-256 |
|---|---|---|---|---|
| 144 | 288 × 264 px | `cfa27acb9226c38962c192030b60f8893438e23ce706acd90c0e38c346ca5ca6` | 7 430 bytes | `d10e89cbe35376b532181270f432d2a610d9de73aa4093001e2b324e274e1c62` |
| 300 | 600 × 550 px | `bebccb93eed2e44323625397340afdd8c2b5ede6f12910faecb6c19135d6fab2` | 15 843 bytes | `de8ecab2e9ef238571dec68edb2199d292036384425d99c383781aff441cd8e8` |

Two resolutions, and not one, because they are different questions: at 144 dpi the canvas scale is
exactly `2f`, so a glyph origin on a quarter point lands on a half pixel and nothing else rounds; at
300 dpi the scale is `4.1666665f` and every coordinate goes through an inexact multiply before it
reaches the scan converter. A divergence that only the inexact scale could show is the one worth a pin.

**These are not an oracle.** Nothing outside this repository knows what SkiaSharp 3.119.0 should
rasterise this display list to; they are change detectors for the two things FS-07 §8 forbids —
bytes moving without a commit, and bytes that depend on the platform. A SkiaSharp bump moves them and
is expected to: whoever takes it replaces the constants **and this table** together (a test holds the
two in step), and re-runs the Linux leg before believing either. A move that is red on one platform
only is not a stale pin; it is OPEN-14 reopening, and it is reported with both hashes rather than
tolerated. The retired row's four digests above are pinned too, as values the raster must **never**
equal, so a rasteriser that drifted back to the platform's scaler fails with the cause named.

**Why the outline is read out of the record and not taken from the scaler.** The two scalers spell one
outline two ways. On these seven glyphs the difference was small: DirectWrite returns cubics Skia
converts back to quadratics, leaving a control point up to one binary32 ulp off its design coordinate
— 1.9e-6 pt at 32 pt, on 104 of the 628 coordinates, none on the line-only `l` — while FreeType lands
on the grid exactly for a 2048-unit em and emits six extra lines back to a contour's start; a snap onto
the half-design-unit grid recovered the record's numbers from both, and the unsnapped outlines happened
to rasterise alike as well. Over the whole of the vendored faces the difference is not small. For 150
of Carlito-Regular's 2754 outlines DirectWrite's cubic is one Skia's single-precision check declines
to fold back, so the glyph reaches the scan converter as a different curve than FreeType's quadratic —
and no snap of the coordinates changes that. And FreeType works in 26.6 fixed point at Skia's 64 px
canonical path size, exact for Carlito's 2048-unit em and not for Caladea's 1000, where a coordinate
lands up to half a design unit off once an implied midpoint's truncation is counted, so a snap picks
the wrong neighbour: 12, 24, 32 and 59 glyphs of the four Caladea faces rasterised differently on the
two platforms through the snapped scaler route. And the two scalers do not even spell one outline
alike: FreeType's carries a line back to each contour's start, DirectWrite's none — and Skia picks
its analytic or its supersampling anti-aliaser by the path's point count against its bounds, so the
extra point flips a small polygon from one to the other (Carlito-Regular's 'F': 98 bytes, up to 16
levels, between the two spellings of the same coordinates). The record itself has none of this. It
is integers — contour ends, flags, deltas — and decoding them, scaling once in binary64 and
spelling every contour one way (a last point that repeats the first, which is how 48 to 71 glyphs
of each Carlito face spell a closing edge, is the edge `Close` draws and not a line) gives the same
numbers to the same anti-aliaser on every host, which is also the outline FS-06 §11.2 embeds in
the PDF.
`tests/Rendlio.Render.Png.Tests/TrueTypeFaceTests.cs` pins the reader: the format's rules on records
written by hand; every glyph of the four Carlito faces pixel-identical to the scaler's outline once
snapped and spelled the reader's way, on both platforms; every glyph of all twenty-six faces spelled
verb for verb as the scaler spells it, with every coordinate within the scaler's own rounding of the
numbers the scaler reports — pinned per em in design units, 0.00025 for the 2048-unit ems, where
DirectWrite's binary32 ulps are all there is and FreeType is exact, and 0.3711 for Caladea,
FreeType's 26.6 reading of a 1000-unit em, measured on both platforms; and each face's decoded
numbers hashed to one constant both platforms assert against.

The census was eight faces until ADR-018 and is twenty-six since, re-measured 2026-11-27: the bound
held unchanged for all eighteen new faces, and two record-level spellings appeared that eight faces
could not show — a duplicate on-curve point in two glyphs, which both scalers elide and the
comparison drops from either side, and the `hmtx.leftSideBearing`/`glyf.xMin` alignment in Selawik's
gid 281, which is FS-07 OPEN-21 and is pinned at its measured shift rather than decided.

## Assertions

### The input contract

`tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs` — the four kind-wide theories every
`input.ir.json` under `spec/fixtures/` inherits (valid IR, its own canonical form, LF and no BOM,
pages that carry ops), plus this fixture's own:

- `TextPlacement_CarriesTheRunItsReadmeTabulates` — the seven glyphs, in order, with the gids,
  advances and offsets of the table above, and the origin they are measured from. Without it the
  numbers could be edited in the file and the README would go on describing the old ones.
- `TextPlacement_CarriesBothDirectionsOverIdenticalGlyphs` — two runs, `ltr` and `rtl`, whose glyph
  arrays are equal and whose origins differ only in y. That equality is the whole of the rtl
  control; a fixture whose two runs had drifted apart would still rasterise to two lines of text.
- `TextPlacement_CarriesAGlyphWithBothOffsetsNonZero` — the firing control for reading 2. A fixture
  edited down to all-zero offsets is still valid IR, still canonical, and still renders a word —
  and would leave the §4 formula indistinguishable from a naive pen walk, which is the one thing
  this directory exists to prevent.

### The resolved positions

`tests/Rendlio.Ir.Tests/GlyphPlacementTests.cs` — `GlyphPlacement.Resolve` over this run,
against the `xAbs`/`yAbs` columns above transcribed rather than re-derived, so a wrong formula
cannot agree with itself. The direction, the advance ordering and the two offsets are each their
own case there.

### The rasterised page

`tests/Rendlio.Render.Png.Tests/Fs07TextPlacementFixtureTests.cs`:

- `Every_glyph_lands_at_the_absolute_position_section_4_resolves` — the seven glyphs drawn directly
  at the `xAbs`/`yAbs` columns above, against the rasteriser playing the committed run. Pixel for
  pixel, so either wrong reading of §4 moves glyphs off the oracle rather than moving both together.
- `Each_glyphs_ink_rests_on_the_baseline_its_dy_puts_it_on` — the arch, measured: the bottom-most
  ink under each glyph's own column is that glyph's baseline, to within the fraction of a point the
  round letters overshoot by.
- `No_ink_falls_below_the_baseline_rule` — the baseline claim, which `Rendlio`'s descender-free
  spelling is what makes checkable. Measured over a page carrying the run alone, so the rules
  cannot supply the ink.
- `The_two_runs_rasterise_to_the_same_pixels_108_px_apart` — the rtl control, exactly, over every
  pixel of the band, with a firing control so two blank halves cannot agree.
- `The_page_rasterises_to_the_same_pixels_twice` — byte-stability of the raster in the sense this
  front owns (FS-00 §3 R4): nothing carried between two rasterisations changes the second, which is
  what the per-page typeface, font and outline caches — and the scratch path outlines are translated
  into — have to keep being true. The same-process half of the claim the pins make across platforms.
- `The_page_rasterises_and_encodes_to_the_bytes_both_platforms_assert_against` — the table above,
  raw surface and §10.3 encode at 144 and 300 dpi, asserted against the same constants on win-x64 and
  linux-x64. Its failure message prints the values a re-bless would need and states the one-platform
  rule.
- `The_pinned_raster_is_not_the_retired_rows_on_either_platform` — the four RE-679 digests, as values
  the raster must never come back with; a rasteriser that reached the platform's scaler again fails
  here with the cause named rather than as an unexplained moved constant.
- `The_fixtures_readme_quotes_the_same_pins_this_suite_asserts` — the pinned table above held against
  the constants, one row at a time with all four values on the line, so a re-bless that forgot the
  prose reds.
- `The_README_still_records_the_run_the_assertions_rest_on` and
  `Every_number_the_README_tabulates_is_the_number_this_suite_transcribed` — the two copies of the
  run table held against each other, row by row. Edit either and both reds; without them the table
  could be edited to whatever a wrong implementation produced.

The row's outline draw itself — that the rasteriser's page equals the same gids' outlines as the
platform's scaler reports them, drawn directly at hand-worked positions (an independent reading of
the same `glyf` records, which is what makes it an oracle), that the retired blob row is a different
picture, that the font's `Hinting`, `Subpixel` and `Edging` settings no longer reach a pixel, and that
a glyph with no contours draws nothing — and the `fontId` → face seam are pinned by
`Fs07TextRunTests`, which needs no fixture of its own: their subject is a rule per row, not a
document. The `glyf` reader is `TrueTypeFaceTests`', above.

# PNG/text-placement

**Exercises:** FS-07 §4's shared `GlyphPlacement.Resolve` —
`xAbs_k = x + Σ_{i<k} adv_i + dx_k`, `yAbs_k = y + dy_k` — and FS-07 §11's `TextRun` row, which
draws a shaped run at those positions.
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
- `images` is empty: images are `PDF/image-*`'s and are unreachable at M1 (FS-07 OPEN-7).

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
  what the per-page typeface and font caches have to keep being true. The cross-OS digest is
  `PNG/deterministic-encode`'s, with §10.3's encoder options; nothing here encodes a PNG.
- `The_README_still_records_the_run_the_assertions_rest_on` and
  `Every_number_the_README_tabulates_is_the_number_this_suite_transcribed` — the two copies of the
  table held against each other, row by row. Edit either and both reds; without them the table
  could be edited to whatever a wrong implementation produced.

The `SKFont` constants of §11's row (`Hinting = None`, `Subpixel = true`, `Edging = Antialias`) and
the `fontId` → face seam are pinned by `Fs07TextRunTests`, which needs no fixture of its own: their
subject is a rule per row, not a document.

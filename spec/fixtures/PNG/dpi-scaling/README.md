# PNG/dpi-scaling

**Exercises:** FS-07 §10.1 — `pxW = ceil(widthPt × dpi / 72)`, `pxH = ceil(heightPt × dpi / 72)`,
and the `--dpi` 96–600 range.
**Feature:** `F-PNG-dpi`.
**Owning FS section:** FS-07 §10 (PNG output), §11 (op → Skia mapping).

## Intent

Two pages, chosen so that the `ceil` in the formula is load-bearing on one of them and a no-op on
the other. A rasteriser that divided and truncated, or that rounded to nearest, agrees with page 1
at every dpi and disagrees with page 2 at all four of the dpi values below — so the pair separates
the formula from its near-misses, which one page cannot.

| page | size | why |
|---|---|---|
| 1 | 216 × 144 pt | 3 in × 2 in. Whole inches, so `widthPt × dpi / 72` is an integer at **every** dpi in range and `ceil` never fires. |
| 2 | 200 × 100 pt | Not whole inches. At 96, 150, 300 and 600 dpi both sides land on a fraction and `ceil` rounds each of them up. |

The arithmetic the fixture pins, at the range ends and at the default:

| dpi | page 1 (216 × 144 pt) | page 2 (200 × 100 pt) |
|---|---|---|
| 96 (minimum) | 288 × 192 | 266.67 → **267** × 133.33 → **134** |
| 150 (default) | 450 × 300 | 416.67 → **417** × 208.33 → **209** |
| 300 | 900 × 600 | 833.33 → **834** × 416.67 → **417** |
| 600 (maximum) | 1800 × 1200 | 1666.67 → **1667** × 833.33 → **834** |

`--dpi 601` (and `--dpi 95`) is invalid input, exit 3, with no clamping — FS-07 §10.1 and FS-10 §2.
That half of the row needs no input of its own: the run fails on its argument before it reaches a
document, and this one is the document it does not reach.

## Inside the page

Each page carries an opaque white background (PNG has no intrinsic background — FS-07 §10.2), one
filled rectangle, and one 1 pt rule across the middle. They are there so the pixel dimensions are
not the only thing a raster can be compared on:

- Page 1's rectangle is at `(36, 36)`, 144 × 72 pt — half-inch inset, 2 in × 1 in, so **its** edges
  are integral pixels at every dpi too.
- Page 2's is at `(30, 25)`, 140 × 50 pt, which is fractional at 96 dpi (`x` 40, `y` 33.33,
  `w` 186.67, `h` 66.67). Interior geometry scales with the canvas and is not snapped.
- The 1 pt rule is 1.33 px wide at 96 dpi and 4.17 px at 300: `canvas.Scale(dpi / 72f)` (FS-07
  §10.2) applies to stroke width, not only to positions.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |

There is **no `input.xlsx`**: this is an *emitter* fixture. FS-07 §1 states the PDF emitter's
contract over a `DocumentIr` and §10 rasterises PNG from the same one, never from a workbook and
never from the PDF — so the input of a fixture about that playback is a display list, and it is
committed rather than produced because what the fixture asserts is what the emitter does with an
exactly known list. The registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md`
§6.5; the decision is recorded in its §13.

## Provenance

Nothing here was measured from Excel, and nothing here needs to be — the fixture is about the
rasteriser's geometry, not about fidelity to a workbook. Every value is synthetic and chosen for
the arithmetic above.

- `meta.sourceSha256` is the SHA-256 of the **empty** byte string
  (`e3b0c442…b855`) because this fixture has no workbook. Reproduce with `printf '' | sha256sum`.
- `engineVersion` is pinned to `0.0.0` so the input does not churn on every release (FS-08 OPEN-4).
- `fonts` and `images` are empty: text and images belong to `PNG/pdf-raster-agreement` and to the
  `PDF/image-*` rows, and a font here would only add glyph ids nobody shaped.

## Assertions

`tests/Rendlio.Ir.Tests/EmitterFixtureInputTests.cs` — the input contract, which is all that can be
checked before the rasteriser exists (FS-07 §10 lands at M1).

Four of them are the *kind's* contract and run over every `input.ir.json` discovered under
`spec/fixtures/`, not over a list, so the other thirteen FS-07 rows inherit them the moment they
land:

- `Input_IsAValidIrDocument` — `IrJson` reads it and `IrValidator` reports nothing.
- `Input_IsItsOwnCanonicalForm` — read → write reproduces the file byte for byte, so the committed
  input cannot drift into a shape FS-08 §6 would not produce.
- `Input_IsCommittedWithLfEndingsAndNoBom` — LF, no BOM, one trailing newline.
- `Input_CarriesPagesThatCarryOps` — at least one page, and no page empty of ops. An emptied page is
  valid IR *and* trivially its own canonical form, so nothing above would notice it.
- `Inputs_AreDiscovered_AndIncludeTheWorkedExample` — the discovery finds a non-empty set and finds
  this fixture in it, so a renamed input slot reddens instead of quietly emptying the four theories.

The rest are this fixture's own:

- `Input_CarriesOneExactPageAndOneThatRoundsUp` — the two pages still separate the `ceil` case from
  the exact one at 96, 150, 300 and 600 dpi. Without it the sizes could be edited to two exact pages
  and the fixture would keep its name while losing its subject.
- `Input_CarriesTheGeometryItsReadmeDescribes` — the three ops of "Inside the page", per page, with
  the coordinates and colours stated there. The rasteriser's own assertions will be written against
  them, so they are pinned before it exists rather than after.
- `Input_CarriesThePinnedProvenanceItsReadmeClaims` — the Provenance section above: `engineVersion`
  still `0.0.0`, `sourceSha256` still the empty-input digest, no fonts, no images.

The pixel-dimension and exit-code assertions of FS-07 §Fixtures land with the rasteriser itself.

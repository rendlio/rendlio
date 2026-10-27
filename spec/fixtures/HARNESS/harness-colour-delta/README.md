# HARNESS/harness-colour-delta

**Exercises:** Region colour metric — FS-13 §Fixtures row 10.
**Owning FS section:** FS-13 §3 step 4 (probe regions, colour error), §3.1 (chart/CF attribution),
docs/RUBRIC.md §2 (colour error, probed region), §3.2 M4, §6 (band B).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

Two things at once, and they are separable only in a fixture:

1. **The metric.** RUBRIC M4 turns on a colour error above 5.0, where colour error is "mean CIEDE2000
   over a probed region's pixels after 1-px mask erosion, sRGB→Lab (D65)". The pair's two fills are
   **ΔE00 = 8.000** apart, so the rule fires and does so with margin on both sides — not so close to
   5.0 that a rounding difference decides it, not so far that a wrong ΔE formula would still clear
   the bar.
2. **The attribution.** FS-13 §3.1: "a finding whose `Region` intersects a chart probe box is
   chart-attributed; likewise CF." The same colour error over a CF probe region is `M-CF-VISUAL`
   (M4), and over anything else `M-COLOUR` (M7). Both are MAJOR, so the band cannot tell them apart —
   only the code can, and the scoreboard's per-area breakdown is built on it. That is why
   `M-COLOUR` is in `forbiddenCodes`.

The pair is also built so the **grayscale** rasters barely move: the two fills differ by one 8-bit
level of luminance. A colour metric measured on the colour raster is being measured, and an SSIM
computed on the grayscale one is left alone.

## The pair

Both halves are the shared front page. Below the text, at the same place in both, sits a
180 × 48 pt rectangle with its top-left corner at (72, 240) pt — the same seam the region file
declares.

| | oracle | candidate |
|---|---|---|
| fill, sRGB | **#638EC6** (99, 142, 198) | **#5C95B4** (92, 149, 180) |
| CIELAB, D65 | (58.1073, 0.9677, −33.5289) | (59.0332, −10.0603, −21.9457) |
| CIEDE2000 between them | **8.000336** | |
| grayscale `Y` per FS-13 §3 step 2 | 136 | 135 |
| geometry | left 72.0, top 240.0, 180.0 × 48.0 pt | identical |

The colours are a plausible pair for the case the rule is named after — a conditional-formatting
data bar rendered in the wrong blue — rather than an arbitrary pair at the right distance. They were
found by searching the neighbourhood of #638EC6 for a colour at ΔE00 = 8.000 ± 0.004 whose
grayscale luminance stays within one level, so the fixture could hold the colour metric and the
SSIM metric apart.

### `regions.json`

FS-13 §3 step 4 derives CF probe regions by loading the **workbook** through `Rendlio.Ooxml` +
`Rendlio.Layout`. There is no workbook here, so the region is supplied directly, in points on a
top-left origin per FS-00 §6 (a PDF's own origin is bottom-left; the conversion belongs in one
place). The file's shape is documented in `../README.md` §4.

The rectangle is **exactly** the filled one, so step 4's 1-px erosion of the mask discards the
anti-aliased boundary and leaves only interior pixels of two flat fills. The mean CIEDE2000 over
what remains is therefore the pair's own colour difference — 8.000 — rather than that number diluted
by however much white the region happened to include.

**This is a fixture-injection seam and not the workbook path.** Deriving probe regions from
`conditionalFormatting/@sqref` through grid metrics and pagination is layout work with its own
child; nothing about it is settled here.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | The committed bytes. |
| `probeRegions` `"regions.json"` | The step-4 probe-region seam, above. |
| `regionColourErrorAtLeast` `5.0` | RUBRIC §3.2 M4's threshold — the number the finding turns on. The pair's actual 8.000 is stated here rather than in the fragment, because what the pipeline must reproduce is the rule, and the exact ΔE00 is a property of the committed bytes that this README derives. |
| `majorCodes` `["M-CF-VISUAL"]` | RUBRIC §3.2 M4, attributed per FS-13 §3.1 because the finding's region is the CF probe. |
| `forbiddenCodes` `M-COLOUR` | The attribution half of the row. A colour error over a CF region reported as M7 would be indistinguishable in the band and wrong in every per-area rollup. |
| `forbiddenCodes` `M-SSIM-FLOOR` | Derived below. |
| `forbiddenCodes` `C-TEXT-MISSING` / `C-TEXT-EXTRA` | The text layer is byte-identical between the two halves. |
| `criticalCodes` `[]` | No rule of RUBRIC §3.1 has an observation. |
| `ssimPerPage` `null` | Unconstrained; the FS row states none. |
| `verdict` band B, acceptable | RUBRIC §6: 0 CRITICAL, 1 MAJOR. RUBRIC §5. This is RUBRIC §10's second counterfactual seen from the other side: one wrong CF visual is band B, and it takes a third MAJOR to reach band C. |

### Why the SSIM floor cannot be reached

- At 150 dpi the page is 1275 × 1650 px, so an 11 × 11 window at stride 1 has
  **(1275 − 10) × (1650 − 10) = 2 074 600** positions.
- The region is 375 × 100 px. **(375 − 10) × (100 − 10) = 32 850** windows lie wholly inside it and
  **(375 + 10) × (100 + 10) = 42 350** touch it at all, so **9 500** straddle its boundary — a
  fraction **f ≈ 0.00458**.
- Inside, both rasters are flat, so `σx = σy = σxy = 0` and the contrast-structure term is
  `C₂/C₂ = 1`. Only the luminance term differs: with `μx = 136`, `μy = 135` and
  `C₁ = (0.01 × 255)² = 6.50`, it is `(2·136·135 + C₁)/(136² + 135² + C₁) ≈ 0.99997`.
- Every window outside the region is pixel-identical and scores exactly 1. Charging the straddling
  windows the worst value SSIM can take gives a mean of at least
  `1 − 2f − 0.00003 ≈ **0.9908**`, against a floor of 0.9700.

## Provenance

Synthetic, per FS-13 §Fixtures. Nothing was measured from Excel: the rule under test is arithmetic
over two colours, and an oracle export would only supply a third colour to argue about.

The CIEDE2000 above was computed from the CIE definition — sRGB → linear → XYZ (D65, 2°) → Lab,
then the 2001 ΔE00 formula with `kL = kC = kH = 1` — and the intermediate Lab coordinates are
tabulated above so it can be recomputed by hand rather than taken on trust. It is a colour-science
calculation over two stated sRGB triples, not an implementation's output: no part of the
differential pipeline exists yet, and `../README.md` §3 is explicit that fragments come from the FS
and the RUBRIC.

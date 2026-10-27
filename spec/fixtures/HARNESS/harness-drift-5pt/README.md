# HARNESS/harness-drift-5pt

**Exercises:** Edge drift MAJOR — FS-13 §Fixtures row 7.
**Owning FS section:** FS-13 §3 step 5e, docs/RUBRIC.md §2 (shared edge grid line, edge drift),
§3.2 M1, §11 rule 1, §6 (band B).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

RUBRIC M1 puts the layout-drift threshold at **4.0 pt on any shared edge grid line**, and RUBRIC N2
puts the MINOR band immediately below it at `(0.5, 4.0]`. This fixture and its twin
`harness-drift-3pt` sit on the two sides of that boundary and differ in nothing but the distance:
5.0 pt here, 3.0 pt there. Read as a pair they measure the threshold itself, which neither of them
can do alone — a pipeline with the comparison inverted, or with the units confused between points
and pixels, passes either one in isolation.

The distance is applied to a **column edge line**, which FS-13 §3 step 5e defines as a cluster of
≥ 3 oracle word left-edges within 0.5 pt. Column 1 has four words at x = 72 pt, so it is one; the
edge drift is the median `|dx|` over its matched pairs, and with every pair moved by the same amount
the median is that amount exactly.

## The pair

The shared front page. The candidate draws **column 1 only** 5.0 pt further right:

| | oracle | candidate |
|---|---|---|
| column 1 left edge | 72.0 pt | **77.0 pt** |
| column 2 left edge | 216.0 pt | 216.0 pt |
| column 3 left edge | 360.0 pt | 360.0 pt |
| every baseline | 96 / 116 / 136 / 156 pt from the top | unchanged |
| every token | `Region`, `North`, `South`, `East`, … | unchanged |

`MinimalPdfTests.A_drift_pair_moves_column_one_by_exactly_the_stated_distance` measures it: four
words in the cluster on each side, each pair exactly 5.0 pt apart, the token sequence identical and
every baseline identical.

Column 1 rather than column 3 deliberately — column 3's amounts are split by their U+00A0 into two
tokens each (see `../harness-number-typo/README.md`), and a cluster whose membership depends on a
tokenisation question is a cluster this fixture would be arguing about instead of measuring.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | The committed bytes. |
| `majorCodes` `["M-EDGE-DRIFT"]` | RUBRIC §3.2 M1: 5.0 > 4.0. Exactly one cluster drifts — the other two columns and all four row lines have `dx = dy = 0`, below the 0.5 pt noise floor FS-13 §3 step 5e ignores — and the page's media box is unchanged, so the four page edges (RUBRIC §2 counts them as shared edges) contribute nothing. |
| `forbiddenCodes` `N-DRIFT` | The same observation must not also produce the MINOR. RUBRIC §11 rule 1: where several rules match one observation, record the highest severity only. A pipeline that emitted both would inflate every drifting file's MINOR count. |
| `forbiddenCodes` `M-ROW-FLOW` | Relative vertical order is untouched and no region's line count changes; a horizontal shift is not a flow change. |
| `forbiddenCodes` `M-SSIM-FLOOR` | Derived below. |
| `forbiddenCodes` `M-COLOUR` | Moving a column moves ink inside the oracle's word boxes, so a mean CIEDE2000 over those text regions would be past 5.0. RUBRIC's colour rules are scoped to fills, chart and CF regions — `../README.md` §3 "Why no text row expects a colour finding" — and this page paints no fill, strokes no path and has no workbook behind it, so it has no probed region of those kinds at all. Without the scope, the drift rows could never be anything but MAJOR and this pair's twin could not be band A. |
| `criticalCodes` `[]` | Every token matches, on the same page, in the same order. |
| `verdict` band B, acceptable | RUBRIC §6: 0 CRITICAL, 1 MAJOR. RUBRIC §5 makes 1 MAJOR acceptable — which is worth noticing, because a 5 pt column shift is a real defect that the rubric deliberately does not treat as disqualifying. |

### Why the SSIM floor cannot be reached

Not an estimate — a bound, from the geometry:

- At 150 dpi (FS-13 §3 step 2) the page is 1275 × 1650 px, so an 11 × 11 window at stride 1 has
  **(1275 − 10) × (1650 − 10) = 2 074 600** positions.
- The only pixels that differ are column 1's ink and where it moved to. Its widest word is `Region`
  at 31.68 pt (Helvetica advances 722 + 556 + 556 + 222 + 556 + 556 per 1000 em, at 10 pt); with the
  5.0 pt shift the union is **36.68 pt** wide. Vertically it spans the cap height above the first
  baseline to the descender below the last: 96 − 7.18 to 156 + 2.07, i.e. **69.25 pt**.
- That is 76.42 × 144.27 px. Windows that touch it — the only ones that can differ — number
  (76.42 + 10) × (144.27 + 10) ≈ **13 332**, a fraction **f ≈ 0.00643** of all positions.
- A window whose two rasters are pixel-identical has SSIM exactly 1 (`μx = μy`, `σx = σy = σxy`).
  Every other window is ≥ −1. So the mean is at least `1 − 2f` ≈ **0.9871**, against a floor of
  0.9700.

The bound is deliberately crude — it charges every touched window the worst value SSIM can take —
and it still clears the floor by 1.7 points. The real value is far closer to 1.

## Provenance

Synthetic, per FS-13 §Fixtures. The 5.0 pt is FS-13's own number for this row, not a measurement;
what is measured is that the pair actually carries it, and by exactly that much, in the test named
above. The Helvetica advances quoted in the derivation are the Adobe Core 14 AFM values, carried in
`MinimalPdf.HelveticaWidths` and confirmed against PdfPig's own metrics by
`MinimalPdfTests.The_garbled_pair_differs_in_the_text_layer_and_nowhere_else`, which compares
letter end-baselines computed from the two sources.

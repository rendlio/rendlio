# HARNESS/harness-drift-3pt

**Exercises:** Edge drift MINOR — FS-13 §Fixtures row 8.
**Owning FS section:** FS-13 §3 step 5e, docs/RUBRIC.md §2 (shared edge grid line, edge drift),
§3.3 N2, §6 (band A).
**Feature:** none. FS-13 contributes no `F-*` ids; the deliverable is `H-HARN-diff-pipeline`.

## Intent

The lower half of the pair `harness-drift-5pt` opens. RUBRIC N2 gives the MINOR band as
`(0.5, 4.0]` pt of edge drift, "drift ≤ 0.5 pt is measurement noise and ignored"; 3.0 pt is inside
it, and the FS-13 §Fixtures row spells out the consequence that matters: **`N-DRIFT` only, band A.**

Band A is the load-bearing half. RUBRIC §6 defines band A as 0 CRITICAL and 0 MAJOR — MINOR
findings are unlimited and do not move it — so this fixture is what says that a file can be reported
on and still be judged perfect. A pipeline that let any finding degrade a band, or that applied M1's
threshold as `>= 4.0` instead of `> 4.0` and then reached for the wrong comparison at 3.0, fails
here and passes `harness-drift-5pt`.

## The pair

The shared front page. The candidate draws **column 1 only** 3.0 pt further right:

| | oracle | candidate |
|---|---|---|
| column 1 left edge | 72.0 pt | **75.0 pt** |
| column 2 left edge | 216.0 pt | 216.0 pt |
| column 3 left edge | 360.0 pt | 360.0 pt |
| every baseline | 96 / 116 / 136 / 156 pt from the top | unchanged |
| every token | `Region`, `North`, `South`, `East`, … | unchanged |

Identical in construction to `harness-drift-5pt` in every respect but the distance — same page, same
column, same four-word cluster, same generator call with one number changed. That is what makes the
two readable as a threshold measurement rather than as two unrelated fixtures.
`MinimalPdfTests.A_drift_pair_moves_column_one_by_exactly_the_stated_distance` covers both from one
theory.

## Why the expected values hold

| fragment field | basis |
|---|---|
| `pages` 1 / 1 | The committed bytes. |
| `minorCodesAtLeast` `["N-DRIFT"]` | RUBRIC §3.3 N2: 3.0 is in `(0.5, 4.0]`. A lower bound rather than an exhaustive set, per `../README.md` §3 rule 1 — MINOR is where `N-AA` lives, and no fixture can predict an anti-aliasing judgement. |
| `forbiddenCodes` `M-EDGE-DRIFT` | The row's whole point: 3.0 is not past 4.0. |
| `forbiddenCodes` `M-ROW-FLOW` | Relative vertical order is untouched and no region's line count changes. |
| `forbiddenCodes` `M-SSIM-FLOOR` | Derived below. |
| `forbiddenCodes` `M-COLOUR` | **This is the row the scope question turns on.** Moving a column moves ink inside the oracle's word boxes, so a mean CIEDE2000 over those text regions would be past 5.0 — and M-COLOUR is MAJOR, which would make this pair band B. FS-13 §Fixtures row 8 says band A, and band A admits no MAJOR (RUBRIC §6), so the FS itself settles that a positional-only difference inside a text region raises no colour finding. `../README.md` §3 "Why no text row expects a colour finding" writes the argument out; every other row in this tree inherits it from here. |
| `majorCodes` `[]` | Follows from the four rows above. The page paints no fill, strokes no path and has no workbook behind it, so its text regions are the only probed regions there are. |
| `criticalCodes` `[]` | Every token matches, on the same page, in the same order. |
| `verdict` band A, acceptable | RUBRIC §6: 0 CRITICAL, 0 MAJOR — the MINOR does not enter. RUBRIC §5. |

### Why the SSIM floor cannot be reached

The same bound as `harness-drift-5pt`, over a slightly smaller area:

- At 150 dpi the page is 1275 × 1650 px, so an 11 × 11 window at stride 1 has
  **(1275 − 10) × (1650 − 10) = 2 074 600** positions.
- Column 1's widest word is `Region` at 31.68 pt (Helvetica advances 722 + 556 + 556 + 222 + 556 +
  556 per 1000 em, at 10 pt); with the 3.0 pt shift the union of old and new is **34.68 pt** wide and
  **69.25 pt** tall (cap height above the first baseline to descender below the last).
- That is 72.25 × 144.27 px, so the windows that can differ number
  (72.25 + 10) × (144.27 + 10) ≈ **12 689**, a fraction **f ≈ 0.00612**.
- A window whose two rasters are pixel-identical has SSIM exactly 1, and no window can be below −1,
  so the mean is at least `1 − 2f` ≈ **0.9877** against a floor of 0.9700.

## Provenance

Synthetic, per FS-13 §Fixtures. The 3.0 pt is FS-13's own number for this row; what is measured is
that the pair carries exactly that distance across all four words of the cluster.

Nothing here was taken from Excel. The threshold this fixture brackets is the RUBRIC's, signed
before any fidelity result existed (docs/RUBRIC.md header), and a fixture that had been tuned to an
observed render would be the thing that document exists to prevent.

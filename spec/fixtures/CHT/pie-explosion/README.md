# CHT/pie-explosion — what c:explosion moves a slice by, and what it does to the radius

**Exercises:** FS-05 **§3.3**. Registered on `F-CHT-pie-explosion` (M1).

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`,
Excel 16.0.20326.20144, 2026-11-29 (RE-1163). Measurements:
the unpublished oracle-probe record FS-05-m4-features §8.

## Intent

Five sheets, one pie each (35/25/22/18, `firstSliceAng` 0), in a stated 360 × 240 pt frame.

| sheet | what it is for |
|---|---|
| `none` | **the control.** Without it the radius shrink below is invisible, because there is nothing to shrink *from* |
| `all-10`, `all-25`, `all-50` | the whole series at three magnitudes, so the offset is read as a **function of N** rather than at one point |
| `one-25` | one slice only — the arm that separates "the chart's radius shrank" from "this slice moved", which the whole-series sheets cannot |

## What was measured, and what phase 2 will pin

`c:explosion` is written on the **`c:ser`** for a whole-series explosion and inside a **`c:dPt`**
(beside its `c:idx`) for a single slice, and **the two behave differently**. That is the finding the
`one-25` sheet exists for.

**Whole series — an exact law in two parts.**

| `c:explosion` | measured radius | × (1 + N/100) |
|---|---|---|
| *absent* | **99.03** | — |
| `10` | **90.03** | 99.03 |
| `25` | **79.23** | 99.04 |
| `50` | **66.03** | 99.05 |

The pie shrinks so the exploded figure occupies the radius the unexploded one would have:
`r = r_auto / (1 + N/100)`, to within 0.02 pt over three magnitudes. Each slice then moves
`(N/100) · r` along its own mid-angle ray — for slice 1 (mid-angle 63°):

| N | predicted (dx, dy) | measured |
|---|---|---|
| 10 | (8.02, −4.09) | (**8.02**, **−4.08**) |
| 25 | (17.65, −8.99) | (**17.65**, **−8.99**) |
| 50 | (29.42, −14.99) | (**29.41**, **−14.98**) |

**One slice — the law does not hold.** With `c:explosion 25` on a single `c:dPt`, the radius does
**not** shrink (all four slices stay at 99.03) and the exploded slice moves **10.88 pt**, where
`(N/100)·r` predicts 24.76.

10.88 pt is within 0.13 pt of the distance from that slice's outermost point to the chart area's
bottom edge (centre y 232.68 + r 99.03 = 331.71; chart area ends at 342.72; margin **11.01 pt**).
That is consistent with Excel moving the slice as far as it can without leaving the chart area — and
it is **one sample against one boundary**, so **Open 21** carries the question. Until it is settled a
point's own explosion is not drawn, and is reported (§3.3).

## Excel verdict: opens

An ordinary workbook; Excel wrote every `c:explosion` itself.

## Expectation at this milestone

**Drawn, the whole-series explosions included.** A conversion draws all five pies through FS-05 §3.3. On
`all-10`, `all-25` and `all-50` the radius shrinks and every slice moves out by the two laws above, which
is `rendered`. On `one-25` the slice stays in place, and `F-CHT-pie-explosion` is `approximated` with
**W4007** — one occurrence, on that chart. `none` carries **no** `c:explosion` element at all.

No label is owed: in the `c:dLbls` Excel wrote here every flag that asks for one is 0, so W4013 is not
raised. No golden IR.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where a conversion answers **exit 1**,
and the difference is stated rather than accidental (FS-09 §5). A conversion draws all five charts and
refuses nothing: it reports `one-25`'s explosion `approximated` with **W4007**. A diagnose runs no
LAYOUT, so it offers no chart part to a renderer and each of the five keeps FS-05
§12's sentence: **W4021**, and every construct §12's table keys on reported `unsupported` —
`F-CHT-data-labels`, `F-CHT-legend`, `F-CHT-pie`, `F-CHT-series-colors` and `F-CHT-title` five times
each and `F-CHT-pie-explosion` four times — with a detail that names the verb rather than implying a
render. That is FS-05 Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is
why FS-09 §4 makes a diagnose's exit 2 a statement about the file and not a forecast of a
conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
5e323fe6c664d117bfeab4fc36542590fc15fc17d8d32ca8e52b24defe861b65
```

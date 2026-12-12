# CHT/manual-layout — what a c:manualLayout fraction is a fraction OF

**Exercises:** FS-05 **§4.5**. Registered on `F-CHT-manual-layout` (M4).

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`,
Excel 16.0.20326.20144, 2026-11-29 (RE-1163). Measurements:
the unpublished oracle-probe record FS-05-m4-features §7.

## Intent

Three sheets, one clustered column chart each.

| sheet | frame | what it is for |
|---|---|---|
| `outer` | 360 × 240 pt | `PlotArea.Top/Width/Height` set — the **outer** plot-area request |
| `inner` | 360 × 240 pt | `PlotArea.InsideTop/InsideWidth/InsideHeight` set — the **inner** request. Excel writes `c:layoutTarget` for exactly one of these two, and which is the reading |
| `inner-wide` | **540** × 240 pt | the same inner request at a different frame **width** |

`inner-wide` is the sheet that carries the whole fixture. A fraction is a fraction *of* something,
and **one chart cannot tell the candidates apart** — the chart area, the inner rect and the frame all
coincide in a single sample. Two frame widths separate them: if the written fraction is the same
number in both, the denominator moved with the frame; if the same *absolute* inset comes out as two
different fractions, the denominator is the thing that changed.

## What was measured, and what phase 2 will pin

| sheet | `c:layoutTarget` | `c:x` | `c:y` | `c:w` | `c:h` |
|---|---|---|---|---|---|
| `outer` | *absent* | `3.0555555555555555E-2` | `0.16666666666666666` | `0.6` | `0.6` |
| `inner` | `inner` | `7.1868110236220473E-2` | `0.16666666666666666` | `0.6` | `0.6` |
| `inner-wide` | `inner` | `4.7912073490813646E-2` | `0.16666666666666666` | `0.6` | `0.6` |

`c:xMode` and `c:yMode` are `edge` on all three; no `c:wMode`/`c:hMode` is written.

**The denominator is the chart area.** The two inner sheets carry the *same* absolute inset as two
different fractions — 0.0718681 × 364.56 = **26.20 pt** and 0.0479121 × 546.84 = **26.20 pt** — and
every fraction reproduces the drawn axis box exactly:

| quantity | `inner` predicted → measured | `inner-wide` predicted → measured |
|---|---|---|
| left offset | 26.20 → **26.20** | 26.20 → **26.20** |
| top offset | 41.84 → **41.84** | 41.84 → **41.84** |
| width | 218.74 → **218.74** | 328.10 → **328.10** |
| height | 150.62 → **150.62** | 150.62 → **150.62** |

**`layoutTarget="inner"` means the rectangle IS the axis box**; absent, it is the outer plot area
*including* the axis-label bands. On `outer` the fractions predict (98.02, 133.52)–(316.76, 284.14)
while the drawn axis box is (118.89, 139.62)–(316.75, 264.18) — contained, with the right edges
coinciding (no right-hand band), the left (20.87) and bottom (19.96) insets being the value-label
and category-label bands, and the top inset — 6.10 pt — unaccounted for. One sheet cannot say
whether that 6.10 is half a label's height, a fixed pad or a fraction of the band, so FS-05 §4.5
states no rule for it and keeps the `outer` arm `approximated` with W4005; FS-05 **Open 24** carries
the measurement that would close it.

**A limitation, recorded rather than hidden.** `PlotArea.Left` and `PlotArea.InsideLeft` **cannot be
set** through COM in this Excel build — both raise `Unexpected HRESULT`, and the driver records the
refusal instead of dying. So the *x* in the table is Excel's own choice rather than a requested
value. That costs nothing here: the denominator conclusion rests on the same inset appearing at two
frame widths, which does not depend on who chose the inset.

## Excel verdict: opens

An ordinary workbook; Excel wrote the `c:manualLayout` itself.

## Expectation at this milestone

**Drawn, with the manual layout ignored.** All three charts are clustered column charts, which
`ChartRenderer` draws, so a conversion reports `F-CHT-manual-layout` at `approximated` with **W4005**
(`info`) per chart — §4's automatic layout is used in its place — and `F-CHT-data-labels` at
`approximated` with **W4013**, the labels not being drawn; no golden IR. A diagnose still reports
every construct at `unsupported` under FS-05 §12's W4021 (below). When §4.5 lands, W4005 is retired
to the M1S arm and the predicted/measured table above is what the assertions pin.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where a conversion answers **exit 1**,
and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT, so it
offers no chart part to a renderer and each of the three keeps FS-05 §12's sentence: **W4021**, and
every construct §12's table keys on reported `unsupported`, three times — `F-CHT-axis-category`,
`F-CHT-axis-numfmt`, `F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-data-labels`,
`F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-manual-layout`, `F-CHT-series-colors` and
`F-CHT-title` — with a detail that names the verb rather than implying a render. That is FS-05 Open
32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a
diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
af6ef8c3dc074b2edc38034540602c3217ad08e5a16102db9a248eb4398b3ae2
```

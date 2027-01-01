# CHT/manual-layout — what a c:manualLayout fraction is a fraction OF

**Exercises:** FS-05 **§4.5**. Registered on `F-CHT-manual-layout` (M1).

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
and category-label bands, and the top inset, **6.10 pt**, being half the height of the topmost label,
which rises over the plot. FS-05 §4.5 states both arms, and **Open 24**, which asked about those 6.10 pt,
is settled.

**A limitation, recorded rather than hidden.** `PlotArea.Left` and `PlotArea.InsideLeft` **cannot be
set** through COM in this Excel build — both raise `Unexpected HRESULT`, and the driver records the
refusal instead of dying. So the *x* in the table is Excel's own choice rather than a requested
value. That costs nothing here: the denominator conclusion rests on the same inset appearing at two
frame widths, which does not depend on who chose the inset.

## Excel verdict: opens

An ordinary workbook; Excel wrote the `c:manualLayout` itself.

## Expectation at this milestone

**Drawn, with the manual layout honoured.** All three charts are clustered column charts, and a
conversion puts each plot in the rectangle its `c:manualLayout` states: the axis box itself on the two
`inner` sheets, the rectangle that includes the axis labels on `outer` (FS-05 §4.5). That is `rendered`,
so W4005 is not raised and a `convert` report carries no `F-CHT-manual-layout` row. Every `c:show…` flag
of every `c:dLbls` here is 0, which asks for no label, so W4013 is not raised either. The run ends at
exit 1 for its font: the text is Aptos Narrow, which has no metric-compatible open substitute (W5001,
`warn`). No golden IR.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
af6ef8c3dc074b2edc38034540602c3217ad08e5a16102db9a248eb4398b3ae2
```

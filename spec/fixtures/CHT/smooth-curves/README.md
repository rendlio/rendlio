# CHT/smooth-curves — the curve Excel actually draws through a stated set of points

**Exercises:** FS-05 **§3.6** (reached from §3.2 and §3.5). Registered on `F-CHT-smooth` (M4).

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`,
Excel 16.0.20326.20144, 2026-11-29 (RE-1163). Measurements:
the unpublished oracle-probe record FS-05-m4-features §6.

## Intent

Four sheets, one chart each, in a stated 360 × 240 pt frame.

| sheet | what it is for |
|---|---|
| `line-smooth` | a line chart over the stated points with `Smooth = True` |
| `line-straight` | **the same points, unsmoothed** — the control. Its vertices are the spline's knots, read independently rather than derived |
| `scatter-smooth` | `xlXYScatterSmooth` over evenly spaced x |
| `scatter-uneven` | the same y values over x = 1, 1.5, 4, 4.4, 9, 12 |

The values are 10, 40, 25, 70, 55, 90 — **asymmetric by construction, with one interior reversal**. A
symmetric set cannot separate a Catmull-Rom tangent from its mirror, and a monotone one hides the
overshoot a tension parameter controls. `scatter-uneven`'s unequal spacing is the only arm that can
separate a chord-length-parameterised spline from a uniform one: the two agree on equal spacing and
nowhere else.

## What was measured, and what phase 2 will pin

**Uniform Catmull-Rom, converted to Bézier with the classic ⅙ factor.** For the segment
`P_i → P_i+1`:

```
C1 = P_i   + (P_i+1 − P_i−1) / 6
C2 = P_i+1 − (P_i+2 − P_i)   / 6
```

Fitted on the second segment by solving for the divisor in each coordinate separately: 1/6.00 and
1/5.93 for `C1`, 1/5.99 and 1/6.03 for `C2`. Predicted forward onto the third segment of
`line-smooth`, `C1` comes out (250.84, 262.60) against (250.84, 262.55) measured.

`line-smooth`'s five `C1` control points, which are what the phase-2 assertions pin, predicted from
`line-straight`'s vertices — worst residual **0.06 pt**:

| segment | predicted `C1` | measured `C1` |
|---|---|---|
| 1 | (156.96, 280.97) | (156.95, 280.95) |
| 2 | (203.93, 239.61) | (203.90, 239.55) |
| 3 | (250.84, 262.60) | (250.84, 262.55) |
| 4 | (297.76, 179.80) | (297.79, 179.75) |
| 5 | (344.69, 210.46) | (344.74, 210.42) |

That residual is the ≤0.05 pt by which `line-straight`'s vertices differ from `line-smooth`'s own
segment endpoints, not slack in the rule: taking the knots off the smoothed path itself, all five
`C1` and all five `C2` come out exact to the printed digit. An assertion may pin either, provided it
says which knots it used — the two differ by more than a tolerance of 0.01 pt would forgive.

**The endpoints are closed by reflection.** Measured, the first segment's `C1` is `P_0 + (P_1 −
P_0)/3` (0.3331 in x, 0.3336 in y) and the last segment's `C2` is `P_n − (P_n − P_n−1)/3` — which is
what the interior rule gives with `P_−1 = 2·P_0 − P_1` and `P_n+1 = 2·P_n − P_n−1`. One rule covers
the whole curve.

**The parameter is the point index, not the chord length.** On `scatter-uneven` the divisor is still
6.000 in both coordinates despite x steps of 0.5, 2.5, 0.4, 4.6 and 3.0 (19.76 pt per x unit on the
page), and the forward prediction again lands exactly: that chart's own segment-3 `C1` is
(206.41, 262.55) predicted and (206.41, 262.55) measured. **That pair is `scatter-uneven`'s, not
`line-smooth`'s** — the two charts share their y values, so a shared `262.55` is expected and a
shared x would not be. A chord-length spline would have put those control points tens of points away.
**This is the sheet that makes §3.6's parameterisation sentence a measurement rather than a guess.**

**The curve interpolates every knot**, so markers sit on it: each smoothed segment's endpoints equal
`line-straight`'s vertices to within 0.05 pt.

Markup: `xlXYScatterSmooth` was written as `c:scatterStyle val="smoothMarker"` with `c:smooth
val="1"` on the series; `line-straight` wrote `c:smooth val="0"`.

## Excel verdict: opens

An ordinary workbook — four charts over two small tables.

## Expectation at this milestone

**All four charts drawn straight.** `line-smooth` and
`line-straight` are line charts, which `ChartRenderer` draws, so a conversion draws `line-smooth`
through its points with straight segments and reports `F-CHT-smooth` at `approximated` with **W4004**
(`info`) — §3.2's M1S arm — and both charts' `F-CHT-data-labels` at `approximated` with W4013 and
`F-CHT-markers` at `approximated` (each plot sets the show-markers flag and its series states no
`c:marker`, FS-05 `OPEN-35`(a)). `scatter-smooth` and `scatter-uneven` are drawn through their
points the same way, each with its own W4004 (§3.5's M1S arm). No golden IR. When §3.6 lands, W4004 is
retired to the M1S arm and the control points above are what the assertions pin — including the
`line-straight` control, which is what keeps "the curve passes through the points" honest.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where a conversion answers **exit 1**, and
the difference is stated rather than accidental (FS-09 §5): a diagnose runs no LAYOUT, so it offers no
chart part to a renderer and each keeps FS-05 §12's sentence — **W4021**, one per part, and every
construct `unsupported` — which is FS-05 Open 32 (l)'s documented fallback. The row is
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs`', and it asserts that the two verbs differ.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
62e2d8f7c3113c23cf0b6b49fdfb7bc7295097132e8619b0581e819ce5e4f7fe
```

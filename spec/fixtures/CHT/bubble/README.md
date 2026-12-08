# CHT/bubble — the size law is exact, the scale is not

**Exercises:** FS-05 **§3.10**'s bubble refusal, and the half of the family that IS measured.
Registered on `F-CHT-other` (M6) — the id FS-05's "M6 registry split" section decides to replace with
per-family ids when the implementation children land.

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m6`,
Excel 16.0.20326.20144, 2026-12-04 (RE-1246). Measurements:
[`docs/internal/oracle-probes/FS-05-m6-families.md`](../../../../docs/internal/oracle-probes/FS-05-m6-families.md) §6.

## Intent

Five sheets, one chart each, in a stated 360 × 240 pt frame. x = 1, 2, 3, 4; y = 20, 35, 25, 45; and
sizes **4, 16, 36, 64**.

| sheet | what it is for |
|---|---|
| `bubble` | the default — `c:bubbleScale` 100, `c:sizeRepresents` absent |
| `bubble-scale50` | `c:bubbleScale` 50 |
| `bubble-scale200` | `c:bubbleScale` 200 |
| `bubble-width` | `c:sizeRepresents` `w` |
| `bubble-neg` | sizes 16, −16, 36, −36 with `c:showNegBubbles` 1 |

**The sizes are perfect squares by construction, and that is the whole design.** Under
`sizeRepresents` area the radii go as √size — 2, 4, 6, 8 — and under `w` as size itself — 4, 16, 36,
64. Four points on that ladder separate the two laws outright; a smooth ramp of sizes would not, and
neither would three points.

## What was measured, and what phase 2 will pin

**Markup.** `c:bubbleScale` is written with its default `100`; `c:sizeRepresents` is written **only**
for `w`, so its default reaches a reader as an absent element; `c:showNegBubbles` and `c:bubble3D` are
written `0` by default.

**The size → radius law, normalised on the largest bubble:**

| sheet | radii | ratio to the largest | law |
|---|---|---|---|
| `bubble` (area) | 6.955, 13.905, 20.860, **27.815** | 0.250, 0.500, 0.750, 1 | `√(s/s_max)` |
| `bubble-width` (`w`) | 1.735, 6.950, 15.645, **27.815** | 0.0625, 0.250, 0.5625, 1 | `s/s_max` |

The largest bubble is the same radius under both, which is what identifies the normaliser. Confirmed
on a second data set: `bubble-neg`'s 16 and 36 give 18.545 and 27.810, and `27.810 × √(16/36) = 18.54`.
A negative size plots at `|s|` as an unfilled hatched circle.

**What is NOT measured, and it is the half a renderer needs.** `r_max` is not a function of
`c:bubbleScale`: 50, 100 and 200 give 15.72, 27.82 and 45.20 pt, and the axes move with the scale
(x 0 … 6 at 1 for the first two, −2 … 8 at 2 for the third; y −10 … 60, −10 … 50, −20 … 60), none of
which is FS-05 §5's scale for this data. Excel inflates the axes to make room for the bubbles and then
sizes the bubbles against the result, so the two are solved together. That is **Open 29**, and it is
why §3.10 refuses the family rather than approximating it.

## Excel verdict: opens

An ordinary workbook — five charts over two small tables. Probed with
`tools/fixture-verdicts -- probe` on the committed bytes; Excel opened it without a repair prompt.

## Expectation at this milestone

**Not met, and it will stay unmet until Open 29 runs.** Nothing renders a chart at M1, and
`c:bubbleChart` is one of the five constructs §3.10 keeps at `unsupported` past M6.
`tests/Rendlio.Charts.Tests/ChartM6FixtureTests.cs` pins the markup the measured half rests on, so a
later run that settles `r_max` starts from a fixture whose other constants are already gated.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
3c54ccf862ad5b9907c4c4b05d282f70f0ad47824f98956f9a448dc379428fce
```

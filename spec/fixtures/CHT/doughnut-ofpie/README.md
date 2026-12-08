# CHT/doughnut-ofpie — the hole, the rings, and the two-plot layout the file does not state

**Exercises:** FS-05 **§3.7** (doughnut, which renders at M6) and **§3.10**'s ofPie refusal.
Registered on `F-CHT-other` (M6) — the id FS-05's "M6 registry split" section decides to replace with
per-family ids when the implementation children land.

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m6`,
Excel 16.0.20326.20144, 2026-12-04 (RE-1246). Measurements:
[`docs/internal/oracle-probes/FS-05-m6-families.md`](../../../../docs/internal/oracle-probes/FS-05-m6-families.md) §4.

## Intent

Seven sheets, one chart each, in a stated 360 × 240 pt frame.

| sheet | data | what it is for |
|---|---|---|
| `doughnut` | 35/25/22/18 | the default `c:holeSize` and the auto radius |
| `doughnut-rings` | two series, 35/25/22/18 and 10/40/30/20 | **the ring order** — which series is the inner ring |
| `doughnut-angle` | 35/25/22/18 | `c:firstSliceAng` 90 |
| `doughnut-hole25` | 35/25/22/18 | an **explicit** hole size, so the default is separable from the geometry the number produces |
| `pieofpie` | 40/30/15/8/5/2 | `c:ofPieType` `pie`, and what the defaults draw |
| `barofpie` | the same | `c:ofPieType` `bar` |
| `pieofpie-split` | the same | an explicit `c:splitType`/`c:splitPos`/`c:secondPieSize` |

**Why the two rings carry different totals.** `varyColors` is 1 on a doughnut, so both rings use the
same per-point colour cycle and a ring cannot be identified by colour. It can be identified by its
**sweeps** — 126°/90°/79.2°/64.8° against 36°/144°/108°/72° — which is why the two series are not
proportional to each other.

**Why the ofPie data has a long tail.** An ofPie chart only has a second plot when some points are
small enough to be split out, and the default split is by position (the last N). Six points falling
40 → 2 give the default something to move.

## What was measured, and what phase 2 will pin

**`c:holeSize` is a percentage of the outer radius, default 50.** Centres and radii were recovered by
intersecting each sector's two radial edges and clustering the on-curve distances:

| sheet | centre | inner | outer | `holeSize`% × outer |
|---|---|---|---|---|
| `doughnut` | (245.98, 232.68) | **49.52** | 99.03 | 49.52 |
| `doughnut-hole25` | (245.98, 232.68) | **24.76** | 99.03 | 24.76 |

**Rings are equal width and series 1 is the innermost.** `doughnut-rings` has three bands — 57.26,
85.89, 114.52 pt — so the hole is `0.50 × 114.52` and the remaining 57.26 pt annulus is two equal
rings of 28.63 pt; the inner one carries series 1's sweeps.

**`c:firstSliceAng` is §3.3's rule.** At 90 the sector boundaries are 90°, 216°, 306°, 25.2°, 90°.

**ofPie's markup, and the layout that is not in it.** `c:ofPieType` `pie`/`bar`, `c:gapWidth` 150,
`c:secondPieSize` 75, `c:serLines` — and `c:splitType` **absent** unless asked for, so the default
reaches a reader as an absent element (the object model resolves it to split-by-position, value 2, and
the drawn page agrees: five primary sectors including a grey *Other* wedge, two in the second plot).
The connectors reach the page as two straight 1.00 pt black segments. Neither plot's centre, neither
radius, the *Other* wedge's position in the point order and the four connector endpoints appear
anywhere in the part — which is why §3.10 refuses the family and **Open 30** carries the measurement
that would lift it.

## Excel verdict: opens

An ordinary workbook — seven charts over three small tables. Probed with
`tools/fixture-verdicts -- probe` on the committed bytes; Excel opened it without a repair prompt.

## Expectation at this milestone

**Not met.** Nothing renders a chart at M1: the whole report contribution is FS-05 §12's one W4021 per
part with every construct `unsupported`. What this package is for is §3.7's text, every sentence of
which is backed by a sheet here, and §3.10's ofPie paragraph, whose claim is a **negative** — that the
part states no layout — which only a real Excel-written `c:ofPieChart` can support.
`tests/Rendlio.Charts.Tests/ChartM6FixtureTests.cs` pins the markup both rest on.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
4967fd8ae644028b85270fc5a97e58514791a2827a67b830295ac6d8db696ba8
```

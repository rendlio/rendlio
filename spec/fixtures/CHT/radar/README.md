# CHT/radar — the polar plot, measured on six spokes

**Exercises:** FS-05 **§3.8**. Registered on `F-CHT-radar`.

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m6`,
Excel 16.0.20326.20144, 2026-12-04 (RE-1246). Measurements:
the unpublished oracle-probe record FS-05-m6-families §5.

## Intent

Four sheets, one chart each, in a stated 360 × 240 pt frame, over six categories A…F with values
30, 45, 20, 50, 35, 25.

| sheet | what it is for |
|---|---|
| `radar` | `xlRadar` — the unmarked arm, and the sheet that shows what this build actually writes for it |
| `radar-markers` | `xlRadarMarkers` |
| `radar-filled` | `xlRadarFilled` — a FillPath through the same vertices |
| `radar-two` | two series, so overpaint order and the shared radial scale are both visible |

**Six categories, not four or five.** Six puts the spokes 60° apart, where every one of the six
vertices lands at a different pair of coordinates and no two are mirror images — so the direction the
first category points in and the sense of rotation are both readable from one chart. A four-category
radar puts vertices on the axes and cannot distinguish clockwise from anticlockwise.

## What was measured

**This build writes `c:radarStyle val="marker"` for the UNMARKED radar**, with
`<c:marker><c:symbol val="none"/></c:marker>` on the series. The schema's `standard` token is not what
`xlRadar` produces here; a radar that states it is drawn like one that states `marker` (FS-05 §3.8).

**The geometry, exact on six vertices.** Plot rect `[150.72, 143.73, 328.62, 321.63]` — **square**,
177.90 × 177.90 pt — centre (239.6, 232.7), `r_max` 89.0 pt = half the side. Value axis 0 … 50 at unit
10, so 1 unit = 1.78 pt. Category i at `i × 360°/6` clockwise from 12 o'clock:

| category | value | angle | predicted | measured |
|---|---|---|---|---|
| A | 30 | 0° | (239.6, 179.3) | (239.6, 179.3) |
| B | 45 | 60° | (309.0, 192.7) | (309.0, 192.6) |
| C | 20 | 120° | (270.4, 250.5) | (270.5, 250.4) |
| D | 50 | 180° | (239.6, 321.7) | (239.6, 321.6) |
| E | 35 | 240° | (185.7, 263.9) | (185.8, 263.8) |
| F | 25 | 300° | (201.1, 210.5) | (201.1, 210.5) |

Worst residual 0.1 pt. The series is one **closed** path — vertex F joins vertex A.

**Major gridlines are n-gons, not circles.** A 30-segment stroked path in the axis grey: five regular
hexagons, one per major unit, each vertex on a spoke at that unit's radius. The category axis is a
separate 7-segment path — the six spokes drawn centre → tip and back. Category labels sit just outside
each tip (`A` at (237.1, 136.2) against the tip (239.6, 143.7)).

**The series line is 3.00 pt here**: three times the first line of the workbook's theme (FS-05 §7).

## Excel verdict: opens

An ordinary workbook — four charts over two small tables. Probed with
`tools/fixture-verdicts -- probe` on the committed bytes; Excel opened it without a repair prompt.

## Expectation

All four are drawn, `F-CHT-radar` `rendered`:
`tests/Rendlio.Charts.Tests/ChartFamilyFixtureTests.cs` reads the circle, the polygons and the vertices of the table above
off the pages. `tests/Rendlio.Charts.Tests/ChartM6FixtureTests.cs` pins the markup.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
71e761b93a22b810a32e025bee4b2997e709ff1cb7fa440dcb70d5720dedef56
```

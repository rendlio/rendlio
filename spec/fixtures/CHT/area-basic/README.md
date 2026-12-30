# CHT/area-basic

**Exercises:** FS-05 **§3.4** — one filled polygon per contiguous run of numeric points, closed down
to the value axis's zero baseline, later series painted over earlier — over **§3**'s slot positions,
**§5**'s value-axis ladder with its include-zero step, **§6**'s `gap` rule splitting a series, **§7**'s
accent cycle and **§9**'s legend; and **§1**'s combo rule, an area plot and a line plot on one axis
pair. Two sheets, one chart each.

**Registered under:** `F-CHT-area` — the id RE-1163 moved from M1S to M1 with this fixture.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden.** The pattern is `CHT/column-clustered-basic`'s: a golden alone pins arithmetic without
saying which rule produced it, so §3.4's polygon and §5's ladder are worked through here, and
`ChartRenderFixtureTests.Areas.cs` asserts §11's area rows F1–F6 off the drawn polygons.

### The workbook

| sheet | grid | chart | what it is for |
|---|---|---|---|
| `Regions` | months `Jan`…`Jul`, series `Plan` and `Actual` | an area chart, two series | F1–F4, F6; S3, S4 |
| `Combo` | weeks `W1`…`W5`, series `Capacity` and `Demand` | an area plot and a line plot on one axis pair | F5; §1's combo |

| | Jan | Feb | Mar | Apr | May | Jun | Jul |
|---|---|---|---|---|---|---|---|
| Plan | 30 | 45 | 20 | 35 | 50 | 40 | 25 |
| Actual | −15 | 25 | *blank* | 40 | −10 | *blank* | 20 |

| | W1 | W2 | W3 | W4 | W5 |
|---|---|---|---|---|---|
| Capacity (area) | 24 | 30 | 36 | 30 | 33 |
| Demand (line) | 18 | 27 | 34 | 26 | 31 |

A blank is a point the cache does **not state** — `Actual`'s cache declares `c:ptCount val="7"` and
carries five `c:pt`, so March and June are §2's missing idx. The grid and the caches agree, and only
the **caches** are rendered from: FS-05 §2's `c:f` is never evaluated.

### The chart parts

`chart1.xml`: a `c:areaChart`, grouping `standard`, `c:varyColors val="0"`, two `c:ser` with cached
names, categories and values and **no `c:spPr`** — so the colours are §7's cycle — a `c:title`, a
`c:legend` at `r`, a `c:catAx` and a `c:valAx` carrying `c:majorGridlines`, and
`c:dispBlanksAs val="gap"`.

`chart2.xml`: the same shell with a `c:title` and **no legend**, and two chart-type children in this
document order: a `c:areaChart` (`Capacity`) and a `c:lineChart` (`Demand`, `c:marker` with
`c:symbol val="none"`, `c:smooth val="0"`), both naming the one `c:catAx`/`c:valAx` pair. No legend is
deliberate: a legend's reserve depends on how many plots draw an entry, so without one the plot
rectangle does not depend on whether the line plot is drawn — which is why the area half of this
golden did not move when the line family began to draw beside it (below).

## What FS-05 says the output is

### §4 steps 1–5 — the rectangles

The frames are anchored below each sheet's grid, six default columns by sixteen default rows
(`ChartFixtures.RenderPackages.cs`): **288 × 240 pt**, at **(50.4, 189)** on the first page and
**(50.4, 159)** on the second (the second grid is two rows shorter). Step 1 insets 6 pt: the inner
rect is 276 × 228.

| band | §4 | chart 1 | chart 2 |
|---|---|---|---|
| title, top | step 2: `1.2 × 14 + 6` | 22.8 | 22.8 |
| legend, right | step 3: `4.94 + 2.15 + widest + 8` | `Actual` is 23.1328 → **38.2228** | none |
| value labels, left | step 4: `widest + 2 + 2.25` | `-20` is 11.8784 → **16.1284** | `40` is 9.123 → **13.373** |
| category labels, bottom | step 4: `1.2 × 9 + 2 + 2.25` | 15.05 | 15.05 |

    chart 1: rect_plot = (72.5284, 217.8)  221.6488 × 190.15     P.bottom = 407.95
    chart 2: rect_plot = (69.773,  187.8)  262.627  × 190.15     P.bottom = 377.95

`276 − 38.2228 − 16.1284 = 221.6488` and `276 − 13.373 = 262.627`; `228 − 22.8 − 15.05 = 190.15` for
both. (The IR prints each glyph's advance to four places, so `Actual`'s printed advances sum to
23.1327; the reserve the golden draws is the shaper's 23.1328. **The golden is the authority** — the
same caveat `CHT/column-clustered-basic` states.)

### §5 — the two value axes

**Chart 1.** The plotted data spans **−15 … 50** (the blanks contribute nothing under `gap`). Step 3
changes nothing — the data crosses zero. Step 4 pads both ends, `0.05 × 65 = 3.25`, to **−18.25 …
53.25**. Step 5: `span = 71.5`, `rough = 7.15`, `k = 0`, `f = 7.15 > 5`, so `u =` **10**. Step 6 snaps
to **[−20, 60]**, `d = 8`, inside step 7's band.

| axisMin | axisMax | unit | labels (General) |
|---|---|---|---|
| −20 | 60 | 10 | `-20`, `-10`, `0`, `10`, `20`, `30`, `40`, `50`, `60` |

**Chart 2 — §11's F5, the forced zero.** The area's data spans **24 … 36**, all positive, so step 3's
include-zero sets `dMin = 0`; step 4 pads only the end that is not zero, `0.05 × 36 = 1.8`, to
**37.8**; step 5: `rough = 3.78`, `f = 3.78 ≤ 5`, `u =` **5**; step 6: `ceil(37.8 / 5) = 8`, so
**[0, 40]**, `d = 8`. The line's 18 … 34 lies inside the area's range, so the union over both plots
gives the same axis: whether or not the line plot is drawn, the scale is **0 … 40 by 5**.

### §3.4 — the polygons

`x_i = P.left + (i + 0.5)·S` with `S = W/n`; `y(v) = P.bottom − (v − axisMin)/(axisMax − axisMin) ×
H`; the baseline is `yb = y(clamp(0, axisMin, axisMax))`.

**Chart 1.** `n = 7`, `S = 221.6488 / 7 = 31.664114`, and `y(v) = 407.95 − (v + 20) × 2.376875`.

| i | month | `x_i` | Plan | `y` | Actual | `y` |
|---|---|---|---|---|---|---|
| 0 | Jan | 88.3605 | 30 | 289.1062 | −15 | 396.0656 |
| 1 | Feb | 120.0246 | 45 | 253.4531 | 25 | 300.9906 |
| 2 | Mar | 151.6887 | 20 | 312.875 | *blank* | — |
| 3 | Apr | 183.3528 | 35 | 277.2219 | 40 | 265.3375 |
| 4 | May | 215.0169 | 50 | 241.5688 | −10 | 384.1812 |
| 5 | Jun | 246.681 | 40 | 265.3375 | *blank* | — |
| 6 | Jul | 278.3451 | 25 | 300.9906 | 20 | *not drawn* |

and `yb = y(0) = 407.95 − 47.5375 =` **360.4125**, a quarter of the way up the plot — **F4**: 0 is a
quarter of −20 … 60.

- **F1 / F6 — Plan is one polygon**: `(88.3605, 360.4125)` → the seven `(x_i, y_i)` → `(278.3451,
  360.4125)` → close. Its first and last vertices are the baseline corners under the first and last
  points, and every `x_i` is a slot centre.
- **F2 — Actual is two polygons.** §6's `gap` ends a run at every blank, so March and June cut
  Actual into **Jan–Feb**, **Apr–May** and **Jul**:
  - `(88.3605, 360.4125)` → `(88.3605, 396.0656)` → `(120.0246, 300.9906)` → `(120.0246, 360.4125)`
    → close;
  - `(183.3528, 360.4125)` → `(183.3528, 265.3375)` → `(215.0169, 384.1812)` → `(215.0169, 360.4125)`
    → close;
  - and **July draws nothing**: a run of one point is `(x, yb) → (x, y) → (x, yb)`, a polygon with
    no area, so §3.4's rule paints nothing for it and the renderer writes no op for it.
- **F4 — negatives hang below the baseline.** Each of Actual's two polygons crosses zero: Jan (−15)
  and May (−10) lie below `yb` (larger `y`), Feb and Apr above it. A run that crosses the baseline is
  a figure of two lobes, one either side; each is enclosed once, so the non-zero rule the op carries
  fills both.
- **F3 — overpaint.** Plan's polygon is painted first and Actual's two after it, all inside §4 step
  7's one `save` / `clipRect(rect_plot)` / `restore`: where they overlap, Actual is what shows.

**Chart 2.** `n = 5`, `S = 262.627 / 5 = 52.5254`, `y(v) = 377.95 − v × 4.75375`, and
`yb = y(0) =` **377.95** — the plot's bottom edge, because 0 is `axisMin`:
`(96.0357, 377.95)` → `(96.0357, 263.86)` → `(148.5611, 235.3375)` → `(201.0865, 206.815)` →
`(253.6119, 235.3375)` → `(306.1373, 221.0762)` → `(306.1373, 377.95)` → close.

### §1 — the combo, and the line half

Both chart-type children name the same `c:axId` pair, so §1 renders both in document order on those
axes: the area first, then the line over it. FS-05 §3.2's line family draws (RE-1163), so the line
is §3.2's polyline through its five numeric points, at the same slot centres `x_i` as the area's
vertices and on the same `y(v)`, **2.25 pt** in the series colour — accent2, the part's second series
— with no marker, its `c:marker` stating `c:symbol val="none"`:

    (96.0357, 292.3825) → (148.5611, 249.5988) → (201.0865, 216.3225) → (253.6119, 254.3525) → (306.1373, 230.5838)

— `y = 377.95 − v × 4.75375` at `v` = 18, 27, 34, 26 and 31, where 249.59875 and 230.58375 print to
four places as 249.5988 and 230.5838. It is one `strokePath`, painted after the area's polygon inside
the same `save` / `clipRect(rect_plot)` / `restore`, which is §4 step 7's series in document order.
The golden was first written while the line family was not yet drawn, with the line plot omitted
(W4002); it was re-baselined when the two families met, and the whole of that delta is this one op:
the chart has no legend and the line's values lie inside the area's range, so nothing else on the
page moved.

### §7 and §9

No series states a fill, so §7's `j` — the series' position among every `c:ser` in its part, which
is FS-05 `OPEN-35`(c)'s reading for a combo — picks the theme's accents: Plan **`4472C4`**, Actual
**`ED7D31`**; Capacity `4472C4`, Demand `ED7D31`. Chart 1's legend is §9's `r` column:
two **4.94 pt** squares at x **298.1772** and y 309.4925 and 326.3675 (one 16.875 pt pitch apart,
centred in the band), Plan above Actual, the text 2.15 pt after each square, and the widest entry
ending 10 pt inside the chart area's right edge (`338.4 − 10 = 328.4`).

## Expected report

FS-05 contributes nothing: every construct the two area plots and the line plot draw is `rendered`,
and FS-09 §6 keeps `rendered` out of a `convert` report, so neither `F-CHT-area` nor `F-CHT-line` has
a row at all and no W40xx is raised; `ChartRendererTests.Areas.cs` reads the statuses themselves off
an accumulator the renderer was handed. The run carries the font front's W5002 and, unlicensed,
W9001; its terminal condition is FS-09 §4's `warnings`, exit 1.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.AreaBasic.cs` over the area markup in
`ChartFixtures.AreaChartMarkup.cs` and the shared render-package builder in
`ChartFixtures.RenderPackages.cs` — the same `ZipBuilder`, the same fixed entry order and the same
1980-01-01 timestamps as every other generated fixture in this tree.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the committed
bytes to the generator. The package carries `xl/theme/theme1.xml` and `xl/styles.xml`, for the
reason `CHT/column-clustered-basic`'s README gives: §7's colours come out of the theme's accents.

Every element of every chart part is written in its `CT_*` sequence order — `CT_AreaChart`,
`CT_AreaSer`, `CT_LineChart`, `CT_LineSer` — because desktop Excel refuses a whole workbook over one
out-of-order series child (measured on `CHT/detect-families`' first draft), and every `c:f` names
the sheet's own cells.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row. Nothing in this package is meant to be refused: it is an
ordinary two-sheet workbook with an area chart and an area-and-line combo.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs` and `ChartRenderFixtureTests.Areas.cs`:

- `The_committed_golden_is_the_canonical_IR_of_the_conversion` — the whole document, byte for byte.
- `S8_two_runs_of_one_workbook_produce_identical_IR` — §11 S8.
- `Area_F1_…` to `Area_F6_…` — §11's area rows, each read off the drawn polygons: the baseline
  corners, the gap's two polygons and July's none, the paint order inside the one clip, the baseline
  at a quarter of the plot with the negatives below it, the forced zero under chart 2, and the slot
  centres.
- `Area_S3_S4_…` — the legend's two squares and chart 1's −20 … 60 ladder.
- `The_combo_draws_its_area_and_then_its_line_over_it` — §1's combo: the polygon, then the
  polyline's five hand-computed vertices, and no W40xx.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers neither chart part to a renderer and each keeps FS-05 §12's sentence: **W4021**
twice, one per part, and the constructs §12's pass keys on reported `unsupported` — `F-CHT-area`,
`F-CHT-axis-category`, `F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-series-colors` and
`F-CHT-title` twice each, `F-CHT-legend` once (only chart 1 states a legend) and `F-CHT-line` once
(only chart 2 has a line plot) — with a detail that names the verb rather than implying a render.
That is FS-05 Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09
§4 makes a diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.
The two verbs only came to differ when the line family began to draw: while chart 2's line plot was
omitted with W4002, the conversion refused it too and both verbs answered exit 2.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

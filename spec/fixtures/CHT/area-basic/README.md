# CHT/area-basic

**Exercises:** FS-05 **§3.4** — one filled polygon per contiguous run of numeric points, closed down
to the value axis's zero baseline, later series painted over earlier — over **§3**'s slot positions,
**§5**'s value-axis ladder with its include-zero step, **§6**'s `gap` rule splitting a series, **§7**'s
accent cycle and **§9**'s legend; and **§1**'s combo rule, an area plot and a line plot on one axis
pair. Two sheets, one chart each.

**Registered under:** `F-CHT-area` — the id RE-1163 moved from M1S to M1 with this fixture.

## Intent

**The scales and the shapes below are worked out by hand from the section that states them; the
coordinates are the golden's.** A golden alone pins numbers without saying which rule produced them,
so §3.4's polygon and §5's ladder are worked through here, and `ChartRenderFixtureTests.Areas.cs`
asserts §11's area rows F1–F6 off the drawn polygons.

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
rectangle does not depend on whether the line plot is drawn.

## What FS-05 says the output is

### §4 steps 1–5 — the rectangles

The frames are anchored below each sheet's grid, six default columns by sixteen default rows
(`ChartFixtures.RenderPackages.cs`): **312.48 × 232.32 pt**, at **(50.4, 184.68)** on the first page and
**(50.4, 155.64)** on the second (the second grid is two rows shorter).

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

| chart | left | top | right | bottom | `rect_plot` |
|---|---|---|---|---|---|
| 1 | 29.0 | 40.8 | 59.7 | 11.1 | (79.3982, 225.4782) 223.6786 × 180.5218 |
| 2 | 25.9 | 40.8 | 11.0 | 25.1 | (76.3367, 196.4382) 275.5433 × 166.4647 |

Chart 1 has no band under its plot: its category axis lies at zero, inside the plot, and the month
labels stand under that line (§4 step 4).

### §5 — the two value axes

**Chart 1.** The plotted data spans **−15 … 50** (the blanks contribute nothing under `gap`). Step 3
changes nothing — the data crosses zero. Step 4 pads both ends, `0.05 × 65 = 3.25`, to **−18.25 …
53.25**. Step 5: `span = 71.5`, `rough = 7.15`, `k = 0`, `f = 7.15 > 5`, so `u =` **10**. Step 6 snaps
to **[−20, 60]**, `d = 8`.

| axisMin | axisMax | unit | labels (General) |
|---|---|---|---|
| −20 | 60 | 10 | `-20`, `-10`, `0`, `10`, `20`, `30`, `40`, `50`, `60` |

**Chart 2 — §11's F5, the forced zero.** The area's data spans **24 … 36**. That span, 12, is more than
a sixth of 36, so step 3 sets `dMin = 0`; step 4 pads the other end to **37.8**; step 5:
`rough = 3.78`, `f = 3.78 ≤ 5`, `u =` **5**; step 6: `ceil(37.8 / 5) = 8`, so **[0, 40]**, `d = 8`. The
union with the line's 18 … 34 gives the same axis.

### §3.4 — the polygons

`x_i = P.left + (i + 0.5)·S` with `S = W/n`; `y(v) = P.bottom − (v − axisMin)/(axisMax − axisMin) ×
H`; the baseline is `yb = y(clamp(0, axisMin, axisMax))`.

**Chart 1.** `n = 7`, `S = 31.9541`, and `yb = y(0) =` **360.8696**, a quarter of the way up the plot —
**F4**: 0 is a quarter of −20 … 60.

- **F1 / F6 — Plan is one polygon**: from the baseline under January, through the seven points, each at
  its slot's centre, down to the baseline under July, and closed.
- **F2 — Actual is two polygons.** §6's `gap` ends a run at every blank, so March and June cut Actual
  into **Jan–Feb**, **Apr–May** and **Jul**. **July draws nothing**: a run of one point is a polygon with
  no area, and the renderer writes no op for it.
- **F4 — negatives hang below the baseline.** Jan (−15) and May (−10) lie below `yb`, Feb and Apr above
  it. Each of the two polygons is a figure of two lobes, and the non-zero rule the op carries fills
  both.
- **F3 — overpaint.** Plan's polygon is painted first and Actual's two after it, all inside §4 step 7's
  one clip: where they overlap, Actual is what shows.

**Chart 2.** `n = 5`, `S = 55.1087`, and `yb` is the plot's bottom edge, **362.9029**, because 0 is
`axisMin`. The highest point, 36, stands at nine tenths of the plot's height.

### §1 — the combo, and the line half

Both chart-type children name the same `c:axId` pair, so §1 renders both on those axes: the area
first, then the axes, then the line over both (§4 step 7). The line is §3.2's polyline through its five points, at
the slot centres the area's vertices sit at and on the same scale, **1.5 pt** wide — three times the
theme's first line style of 0.5 pt (§7) — in the second series' accent. Its `c:marker` states
`c:symbol val="none"`, so it has no marker, although the plot's show-markers flag is set. It is painted
in a clip of its own, to the same rectangle.

### §7 and §9

No series states a fill, so §7's `j` — the series' own `c:idx` — picks the theme's accents: Plan
**`4472C4`**, Actual **`ED7D31`**; Capacity `4472C4`, Demand `ED7D31`. Chart 1's legend is §9's `r`
column: two squares of **5.5 pt**, Plan above Actual, the text 2.5 pt after each, the widest entry ending
10.1 pt inside the chart area's right edge.

The title is 18 pt regular Arial: its run's paragraph states no `a:defRPr`, which leaves it on
DrawingML's own defaults (§7). Every other text of the chart is 10 pt.

## Expected report

FS-05 contributes nothing: every construct the two area plots and the line plot draw is `rendered`,
and FS-09 §6 keeps `rendered` out of a `convert` report, so neither `F-CHT-area` nor `F-CHT-line` has
a row and no W40xx is raised; `ChartRendererTests.Areas.cs` reads the statuses themselves off an
accumulator the renderer was handed. The run carries the font front's W5002, which is `info`, so its
terminal condition is FS-09 §4's `success`, exit 0.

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
  polyline's five vertices, and no W40xx.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 0**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers neither chart part to a renderer and each keeps FS-05 §12's sentence: **W4021**
twice, one per part, and the constructs §12's pass keys on reported `unsupported` — `F-CHT-area`,
`F-CHT-axis-category`, `F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-series-colors` and
`F-CHT-title` twice each, `F-CHT-legend` once (only chart 1 states a legend) and `F-CHT-line` once
(only chart 2 has a line plot) — with a detail that names the verb rather than implying a render.
That is FS-05 Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09
§4 makes a diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

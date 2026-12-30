# CHT/series-color-cycle

**Exercises:** FS-05 **§7**'s series colours in a chart with no style part — six accents at three steps
between dark and light — on an eighteen-series line chart; **§8**'s `auto` symbol
cycle past its eighth series; and **§9**'s `r` legend with more entries than its one column holds: the
clip and **W4012**.

**Registered under:** `F-CHT-series-colors`, `F-CHT-line`, `F-CHT-markers` and `F-CHT-legend`.

## Intent

**One assertion per series colour.** §7 spreads the cycle over the number of series a chart has, and this
one has eighteen, so all three groups are drawn six times and
`ChartRenderFixtureTests.S6_series_j_takes_section_7s_colour_for_j` is one row per series. Every colour
below is computed from §7's own rule, then checked against the golden.

### The workbook

One sheet, `Cycle`: a header row (the shared generator's `region`, then the names `1` … `18`) and four
category rows, `Q1` … `Q4`. Series `j` (1-based) holds **`j, j + 1, j + 0.5, j + 2`** — one unit
apart per series, so the eighteen lines stack without crossing. The grid is nineteen columns wide, so
the sheet prints a second page carrying the cells the first could not hold; the chart is on the first.

The chart is anchored below the grid, from column A row 6 to column G row 16 (zero-based anchor
rows): six default columns by **ten** default rows, 288 × 150 pt. Ten rather than the sixteen every
other render fixture takes — a shorter column is what makes §9 reach its overflow arm.

### The chart part

`c:lineChart`, `grouping standard`, eighteen `c:ser`, each with a cached name, the shared `c:strCache`
of categories, a `c:numCache` and a **`c:marker` naming no `c:symbol`** (size 5). **No series states a
colour** — no `c:spPr` anywhere — so every colour drawn is §7's cycle and every symbol §8's. The
plot-level show-markers flag, a `c:catAx` at `b`, a `c:valAx` at `l` with `c:majorGridlines`, a
`c:legend` at `r`, `c:autoTitleDeleted val="1"`, `c:dispBlanksAs val="gap"`.

## What FS-05 says the output is

### §7 — the colours

Series `j` (0-based) takes accent `k + 1` of the theme, `k = j mod 6`, at the step of its group
`c = floor(j / 6)`. The part has no chart-style part, so with `n = 18` and `g = floor(18 / 6) = 3` the step
is `s = 1.4·(c + 1)/(g + 2) − 0.7`: **−0.42**, **−0.14** and **0.14**. A negative step is an `a:shade` of
`1 + s`, a positive one an `a:tint` of `1 − s`, in FS-01 §6.7.2's linear light.

| j (1-based) | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|
| accent | `4472C4` | `ED7D31` | `A5A5A5` | `FFC000` | `5B9BD5` | `70AD47` |
| 1 – 6, shade 0.58 | `355999` | `B96226` | `818181` | `C79600` | `4779A6` | `578737` |
| 7 – 12, shade 0.86 | `3F6AB7` | `DD752E` | `9A9A9A` | `EEB300` | `5591C7` | `69A242` |
| 13 – 18, tint 0.86 | `7790CE` | `F09870` | `B5B5B5` | `FFCA68` | `83ADDB` | `8FBB78` |

Excel's own colours for the same series are within two levels of each (read from its PDF on 29 December
2026, build 16.0.20625): it linearises by the sRGB curve and FS-01 by a 2.2 power. Each series' polyline,
its markers and its legend sample are drawn in its colour — §7's "marker fill = line colour".

### §8 — the symbols

A `c:marker` with no `c:symbol` takes §8's cycle by series index, with **period 8** for a ninth
series — §8's own decision, since the rig authored eight:

| j (1-based) | 1, 9, 17 | 2, 10, 18 | 3, 11 | 4, 12 | 5, 13 | 6, 14 | 7, 15 | 8, 16 |
|---|---|---|---|---|---|---|---|---|
| symbol | diamond | square | triangle | x | star | circle | plus | dot |

At size 5: the triangle's side is 5 and its height `5 × √3/2 = 4.3301`, its box centred on the
point; the dot is a filled bar 2.5 × 0.95 (`0.5 × size` by `0.19 × size`). A filled shape has an edge in
its own colour; x, star and plus are strokes alone. Edge and pen are the theme's first line width, 0.5 pt.

### §4 steps 1–5 — the rectangles

`rect_chart` is **(50.4, 144) → (338.4, 294)**, 288 × 150 pt. No title.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

Here they are **25.9** left, **11.1** top, **57.1** right and **25.1** bottom, which leaves

    rect_plot = (76.3367, 155) 204.5266 × 113.943 pt

### §9 — the legend, past one column

A legend beside a plot is **one column, always**: Excel opens no second one, however many entries are left
over. This frame's height holds seven rows of 18.077 pt, so

- **`1` … `7` are drawn**, top to bottom;
- **`8` … `18` are clipped**, and the occurrence is **W4012** (`Legend entries clipped after 7`)
  with `F-CHT-legend` `approximated`.

Every clipped series is still plotted. The column is as wide as its widest entry, drawn or not, so a
two-digit name would end 10.1 pt inside the chart area's right edge.

### §5 and §3.2 — the axis and the vertices

Plotted data spans **1 … 20**: step 3 pulls the floor to 0, step 4 pads `0.05 × 20 = 1` → 21, step 5
gives `u = 5`, step 6 snaps to **0 … 25** at `d = 5`: labels `0`, `5`, `10`, `15`, `20`, `25`, six
gridlines. With `S = W / 4`, each vertex is at its slot's centre and at `y(v) = P.bottom − v/25 × H`. Every
series is one run of four, `gap` having nothing to break, drawn **1.5 pt** wide, three times the theme's
first line style (§7).

## Expected report

From FS-05's table, **one `info` W4012**, `Legend entries clipped after 7`, located on the frame
(`Cycle!A7!Cycle 1`), and one `features[]` entry, **`F-CHT-legend` `approximated`**. Everything else is
`rendered` and so absent from a `convert` report (FS-09 §6). The run also carries the font front's
W5002; its terminal condition is FS-09 §4's `warnings`, exit 1.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.SeriesColorCycle.cs`, over the line markup in
`ChartFixtures.LineChartMarkup.cs` and the shared builder in `ChartFixtures.RenderPackages.cs`, whose
`RenderSheet` takes this fixture's ten-row frame. `FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces`
holds the committed bytes to the generator. The theme and style parts are the render fixtures'
(`STY/theme-sysclr-no-lastclr`'s shape, `spec/fixtures/README.md` §3), whose six accents are the
`a:srgbClr` values in the accent row of the table above, and every chart element is written in its
`CT_*` sequence order.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in it is meant to be refused.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.Lines.cs`:

- `S6_series_j_takes_section_7s_colour_for_j` — eighteen rows, one per series: its polyline's colour
  in paint order, and its four markers in the same colour.
- `F1_the_cycles_vertices_are_at_their_slot_centres_and_values`.
- `The_symbol_less_markers_take_section_8s_cycle_with_period_eight`.
- `S3_W4012_the_legend_is_one_column_and_clips_the_entries_past_its_end` — the seven names in one
  column at one pitch, W4012 and its entry.
- `S4_the_cycles_value_axis_is_zero_to_twenty_five_by_five`.

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs` holds the golden and §11 S8 for it with the
other render fixtures.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers the chart part to no renderer and the part keeps FS-05 §12's sentence:
**W4021**, and the constructs §12's pass keys on reported `unsupported` — `F-CHT-axis-category`,
`F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-line` and `F-CHT-series-colors`, one
each — with a detail that names the verb rather than implying a render. W4012 is a conversion's
alone: it is raised by the legend the renderer packs, which a diagnose never reaches. That is FS-05
Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a
diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.

`F-CHT-markers` is not in that list, although every series carries a `c:marker` and the conversion
draws §8's cycle. §12's markers row has two arms — a `c:symbol` that is not `none`, or a `c:marker`
under `c:ser` with no `c:symbol` child — and every marker here is the second; the pass keys on the
first alone, which `tests/Rendlio.Charts.Tests/ChartPartsTests.cs` pins as a negative arm.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

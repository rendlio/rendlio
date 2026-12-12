# CHT/series-color-cycle

**Exercises:** FS-05 **§7**'s series colour cycle over its whole period — the six accents, the six
darker variants and the six lighter ones — on an eighteen-series line chart; **§8**'s `auto` symbol
cycle past its eighth series; and **§9**'s `r` legend past one column: a second column under the 0.30
cap, then the clip and **W4012**.

**Registered under:** `F-CHT-series-colors`, `F-CHT-line`, `F-CHT-markers` and `F-CHT-legend`.

## Intent

**One assertion per series colour.** §7's cycle is one formula with three arms, and a chart with
fewer than thirteen series never reaches the third; this one has eighteen, so every arm is drawn six
times and `ChartRenderFixtureTests.S6_series_j_takes_section_7s_colour_for_j` is one row per series.
Every colour below is computed by hand from §7's own rule, and the legend's packing from §4 step 3 and
§9 — then checked against the golden.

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

Series `j` (0-based) takes `k = j mod 6` — accent `k + 1` of the theme — and the arm
`r = floor(j / 6) mod 3`: `r = 0` the accent itself, `r = 1` HSL `L' = 0.60 × L` (darker), `r = 2`
`L' = 0.80 × L + 0.20` (lighter), hue and saturation kept, each channel rounded to the nearest
integer, no linearisation. Worked once, for accent 1 = `#4472C4` = (68, 114, 196):

- `max = 196/255 = 0.768627`, `min = 68/255 = 0.266667`, so `L = 0.517647`,
  `S = 0.501961 / (1 − |2L − 1|) = 0.520325`, and `H = 60 × ((r − g)/(max − min) + 4) = 218.4375°`.
- `r = 1`: `L' = 0.60 × 0.517647 = 0.310588`; back through HSL that is (37.99, 67.61, 120.41) →
  **`#264478`**.
- `r = 2`: `L' = 0.80 × 0.517647 + 0.20 = 0.614118` → (105.40, 142.20, 207.80) → **`#698ED0`**.

The same for each accent:

| j (1-based) | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|
| accent | `4472C4` | `ED7D31` | `A5A5A5` | `FFC000` | `5B9BD5` | `70AD47` |
| **j (1-based)** | **7** | **8** | **9** | **10** | **11** | **12** |
| darker, `L × 0.60` | `264478` | `9E480E` | `636363` | `997300` | `255E91` | `43682B` |
| **j (1-based)** | **13** | **14** | **15** | **16** | **17** | **18** |
| lighter, `L × 0.80 + 0.20` | `698ED0` | `F1975A` | `B7B7B7` | `FFCD33` | `7CAFDD` | `8CC168` |

Accent 3 is a grey (`S = 0`), so its two variants are greys too: `L = 0.647059` → `0.388235`
(`#636363`) and `0.717647` (`#B7B7B7`). Each series' polyline, its markers and its legend sample are
drawn in its colour — §7's "marker fill = line colour".

### §8 — the symbols

A `c:marker` with no `c:symbol` takes §8's cycle by series index, with **period 8** for a ninth
series — §8's own decision, since the rig authored eight:

| j (1-based) | 1, 9, 17 | 2, 10, 18 | 3, 11 | 4, 12 | 5, 13 | 6, 14 | 7, 15 | 8, 16 |
|---|---|---|---|---|---|---|---|---|
| symbol | diamond | square | triangle | x | star | circle | plus | dot |

At size 5: the triangle's side is 5 and its height `5 × √3/2 = 4.3301`, its box centred on the
point; the dot is a filled bar 2.5 × 0.95 (`0.5 × size` by `0.19 × size`); x, star and plus are
stroked at §8's 0.75 pt pen.

### §4 steps 1–5 — the rectangles

`rect_chart` is **(50.4, 144) → (338.4, 294)**, 288 × 150 pt; the inner rect is (56.4, 150) 276 × 138.
No title. The bands are step 4's value labels on the left — `10`…`25` at 9 pt are 9.1230, so
`9.1230 + 2 + 2.25 = 13.373` — and the category labels at the bottom, `1.2 × 9 + 2 + 2.25 = 15.05`;
the legend's is below. They leave

    rect_plot = (69.773, 150) 185.6809 × 122.95 pt

### §9 — the legend, past one column

Every name is one or two digits, `1`…`9` at **4.5615** pt and `10`…`18` at **9.1230**, so one entry is
`19.20 + 2.15 + 9.1230 = 30.4730` wide and §4 step 3's column `30.4730 + 8 = 38.4730`. The cap is
`0.30 × 276 = 82.8`, which holds `floor(82.8 / 38.4730) = 2` columns. The column's height is the inner
rect's 138 pt at §9's pitch of **16.875**: eight rows are 135 pt, nine would be 151.875, so

- **column 1** holds `1` … `8`, **column 2** holds `9` … `16`, and a third column does not fit the cap;
- **`17` and `18` are clipped**, and the occurrence is **W4012** (`Legend entries clipped after 16`)
  with `F-CHT-legend` `approximated`.

The reserve is the two columns' **76.9461** pt, not the cap's 82.8, so the box's outer edge stands
§9's **10 pt** from the chart area's: the second column's two-digit names end at
`319.277 + 9.1230 = 328.4` against the right edge at 338.4 (FS-05 `OPEN-32`(r)). The box is
`8 × 16.875 = 135` pt tall, centred in the inner rect, so the rows centre at
`y = 159.9375 + 16.875·m`, and the columns' samples start at x **259.4539** and **297.927** — one
column width apart.

### §5 and §3.2 — the axis and the vertices

Plotted data spans **1 … 20**: step 3 pulls the floor to 0, step 4 pads `0.05 × 20 = 1` → 21, step 5
gives `u = 5`, step 6 snaps to **0 … 25** at `d = 5`: labels `0`, `5`, `10`, `15`, `20`, `25`, six
gridlines. With `S = 185.6809 / 4 = 46.4202`, the slots centre at **x = 92.9832, 139.4034, 185.8236,
232.2438**, and `y(v) = 272.95 − v/25 × 122.95 = 272.95 − 4.918·v` — series 1's four vertices are
`(92.9832, 268.032)`, `(139.4034, 263.114)`, `(185.8236, 265.573)`, `(232.2438, 258.196)`. Every
series is one run of four, `gap` having nothing to break.

## Expected report

From FS-05's table, **one `info` W4012**, `Legend entries clipped after 16`, located on the frame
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
`a:srgbClr` values in the first row of the table above, and every chart element is written in its
`CT_*` sequence order.

**Why the Office 2013 accents rather than the ones the rig measured.** FS-05 §7's variants were
measured on a chart whose theme's accents are `#156082 #E97132 …`
(the unpublished oracle-probe record FS-05-open-1-13 §6); this fixture applies the same rule to its own
theme's accents, so it pins the rule and not that theme's twelve bytes — which is the half a rendering
engine owns.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in it is meant to be refused.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.Lines.cs`:

- `S6_series_j_takes_section_7s_colour_for_j` — eighteen rows, one per series: its polyline's colour
  in paint order, and its four markers in the same colour.
- `F1_the_cycles_vertices_are_at_their_slot_centres_and_values`.
- `The_symbol_less_markers_take_section_8s_cycle_with_period_eight`.
- `S3_W4012_the_legend_takes_a_second_column_and_clips_the_last_two_entries` — the sixteen names in
  two columns of eight at the 16.875 pt pitch, the 10 pt edge, W4012 and its entry.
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

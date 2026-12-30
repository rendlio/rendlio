# CHT/axis-explicit

**Exercises:** FS-05 **§5 step 8** — an explicit `c:min`, `c:max` and `c:majorUnit` each on its own,
two bounds together and all three together, with step 8's "others recomputed around them"; step 8's
`c:orientation maxMin`; **§4 step 4**'s deleted value axis, whose scale is still computed; and step 8's
`c:logBase`, drawn linear with **W4016**. Eight clustered column charts over one data set, so every
difference between them is the axis's.

**Registered under:** `F-CHT-axis-value` — the id every chart here is about — and the drawn
`F-CHT-column-clustered`, `F-CHT-axis-category`, `F-CHT-gridlines`, `F-CHT-title` and
`F-CHT-series-colors`, each `rendered`.

## Intent

**The scales below are worked out by hand from the section that states them; the coordinates are the
golden's.** The single overrides are chosen so that keeping the computed companions would draw a
visibly different axis, which is what makes step 8's "others recomputed around them" observable.

### The workbook

Four sheets — `Bounds`, `Units`, `Stated`, `Furniture` — each a header row and three category rows,
`A`, `B`, `C`, holding **20, 55, 80**. `Furniture` carries a second column, `log value`, holding
**5, 50, 500** for its logarithmic chart. Two frames per sheet, each six default columns by sixteen
default rows (312.48 × 232.32 pt): the first anchored at row 6 (0-based 5, one row clear of the grid), the
second seventeen rows further down, so on every page the frames are **(50.4, 126.6) → (362.88, 358.92)** and
**(50.4, 373.44) → (362.88, 605.76)** — the page's 0.7 in and 0.75 in margins plus `5 × 14.52` and `22 × 14.52` pt
of default rows.

### The chart parts

Each a `c:barChart`, `barDir="col"`, `grouping="clustered"`, `c:gapWidth val="150"`, one series with a
cached name (`value`, or `log value`), the shared `c:strCache` of categories, a `c:numCache`, a
`c:title` of one run naming the case, **no legend**, a `c:catAx` at `b` and a `c:valAx` at `l` with
`c:majorGridlines` and the case's own markup:

| chart | title | `c:scaling` (in `CT_Scaling` order) | `c:majorUnit` | `c:delete` |
|---|---|---|---|---|
| `Bounds 1` | `min -40` | `orientation minMax`, `min −40` | — | 0 |
| `Bounds 2` | `max 200` | `orientation minMax`, `max 200` | — | 0 |
| `Units 1` | `majorUnit 25` | `orientation minMax` | 25 | 0 |
| `Units 2` | `min -100, max 150` | `orientation minMax`, `max 150`, `min −100` | — | 0 |
| `Stated 1` | `min 10, max 95, majorUnit 15` | `orientation minMax`, `max 95`, `min 10` | 15 | 0 |
| `Stated 2` | `maxMin` | `orientation maxMin` | — | 0 |
| `Furniture 1` | `deleted value axis` | `orientation minMax` | — | **1** |
| `Furniture 2` | `logBase 10` | `logBase 10`, `orientation minMax` | — | 0 |

No `c:spPr` anywhere, so every bar is §7's first accent, `4472C4`.

## What FS-05 says the output is

### §4 steps 1–5 — what every chart shares

The upper frame is `(50.4, 126.6) 312.48 × 232.32` and the lower one `(50.4, 373.44) 312.48 × 232.32`. There is no legend.

The title is 18 pt regular Arial: its run's paragraph states no `a:defRPr`, which leaves it on
DrawingML's own defaults (§7). Every other text of the chart is 10 pt.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

### §5 steps 1–7 — the data's own scale

Over 20 … 80: step 3 pulls the floor to **0**; step 4 pads the end that is not zero,
`0.05 × 80 = 4` → **84**; step 5, `span = 84`, `rough = 8.4`, `k = 0`, `f = 8.4 > 5` → `u = 10`; step 6
snaps to **0 … 90** at `d = 9`. That is what `Stated 2` and `Furniture 1`, which state no bound and no
unit, draw.

### §5 step 8 — case by case

Step 8 says each explicit value "overrides its computed value (others recomputed around them)" and
states no procedure for the recomputation. It is read as **steps 5–7 run again with the stated values
held** (FS-05 `OPEN-36`(a)): a stated bound replaces the padded data bound it stands for and is used as
stated, not snapped; a unit the file does not state comes out of step 5 over the span the bounds now
make, with step 7's walk; a bound the file does not state is snapped by step 6 to that unit. Steps 1–4
are the data's, so the 0 … 84 above is what an unstated bound starts from.

| chart | recomputed over | `u` | `axisMin` … `axisMax` | labels |
|---|---|---|---|---|
| `min -40` | −40 … 84: `span 124`, `rough 12.4`, `f = 1.24` → **20**; `ceil(84/20) = 5` | 20 | **−40 … 100**, `d = 7` | `-40`, `-20`, `0`, `20`, `40`, `60`, `80`, `100` |
| `max 200` | 0 … 200: `rough 20`, `f = 2` → **20**; `floor(0/20) = 0` | 20 | **0 … 200**, `d = 10` | `0`, `20`, … `200` — eleven |
| `majorUnit 25` | 0 … 84 at the stated 25: `ceil(84/25) = 4` | 25 | **0 … 100** | `0`, `25`, `50`, `75`, `100` |
| `min -100, max 150` | −100 … 150: `rough 25`, `f = 2.5` → **50** | 50 | **−100 … 150**, `d = 5` | `-100`, `-50`, `0`, `50`, `100`, `150` |
| `min 10, max 95, majorUnit 15` | nothing — all three stated | 15 | **10 … 95** | `10`, `25`, `40`, `55`, `70`, `85` |

The all-stated row is the one where nothing moves to meet anything: its unit does not divide its span,
so the ticks are `10 + 15i` up to and not past 95 — **85** is the top label, and 95, the plot's top edge,
carries no gridline.

### §4 step 4 — the left band, chart by chart

| chart | left | top | right | bottom |
|---|---|---|---|---|
| `min -40` | 31.0 | 40.8 | 11.0 | 11.1 |
| `max 200` | 31.0 | 40.8 | 11.0 | 25.1 |
| `majorUnit 25` | 31.0 | 40.8 | 11.0 | 25.1 |
| `min -100, max 150` | 34.0 | 40.8 | 11.0 | 11.1 |
| `min 10, max 95, majorUnit 15` | 25.9 | 40.8 | 11.0 | 25.1 |
| `maxMin` | 25.9 | 54.8 | 11.0 | 11.1 |
| `deleted value axis` | 11.0 | 40.7 | 11.0 | 25.1 |
| `logBase 10` | 31.0 | 40.8 | 11.0 | 25.1 |

The left margin follows the widest value label. The bottom one is the category labels' band, and only
labels outside the plot take one: on `min -40` and `min -100, max 150` the category axis lies at zero,
inside the plot, and its labels with it; on `maxMin` it lies on the plot's top edge, so the band is
there. `logBase 10` is the engine's own number: Excel draws that axis logarithmic, with other labels,
5 pt wider.

### §3.1 — the bars

`m = 1`, `g = 1.5`, `o = 0`: `b = S / 2.5` with `S = W / 3`, each bar centred in its slot. The extent runs
from `y(clamp(0))` to `y(clamp(v))` with `y(v) = P.bottom − (v − axisMin)/(axisMax − axisMin) × H`:

- **`min -40`** — the zero line is a gridline in mid-plot, at y 296.3423. The category axis's own line
  lies on it (§5, "at the value-axis zero crossing") and the bars stand on it.
- **`min 10, max 95, majorUnit 15`** — zero is below `axisMin`, so `clamp(0) = 10` and every bar stands
  on the plot's bottom edge: the bar of 20 is `10/85` of the plot, **19.5841** pt.
- **`maxMin`** — §3's preamble, "orientation maxMin mirrors": `y(0)` is the plot's **top** edge and each
  bar hangs down from it, the bar of 80 `80/90` of the plot, **147.9686** pt long.
- **`deleted value axis`** — the same 0 … 90 scale as `maxMin`, over a wider plot: the bar of 80 is again
  147.9686 pt.
- **`logBase 10`** — linear: the bars of 5, 50 and 500 are 1.3872, 13.8721 and 138.7206 pt, each ten
  times the last, where a logarithmic axis would have put them one decade apart.

### §4 step 4 — the deleted value axis

`c:delete val="1"` omits the axis's line, ticks and labels and **drops its reserve**, and its scale is
still computed — so the plot starts 11 pt inside the frame, at **61.4**, and the bars still stand on
0 … 90. Its `c:majorGridlines` are still drawn, and a title of its own would be: §4 step 4 drops the line,
the ticks and the labels. So the chart carries ten gridlines and no value label.

### W4016 — and why it is the one `unsupported` here

Step 8: "`c:logBase` → linear scale used, W4016, occurrence unsupported". So `Furniture 2`'s
`F-CHT-axis-value` is **`unsupported`**, with the detail naming step 8, and the axis is the linear
0 … 600 of steps 1–7 over 5 … 500 (`pad = 25` → 525, `rough = 52.5`, `u = 100`, `d = 6`).

It is the only rule §5 states with that outcome. Every other arm here — an override, a recomputation, a
mirror, a deleted axis — is drawn as the section says, so it reports `rendered`, which FS-09 §6 keeps
out of a `convert` report.

## Expected report

One **`warn` W4016**, `Logarithmic axis unsupported; linear scale used`, located on its frame
(`Furniture!A23!Furniture 2`), and one `features[]` entry: **`F-CHT-axis-value` `unsupported`**, count
1, at the same location. Every other construct is `rendered` and absent from a `convert` report. The
run also carries the font front's W5002, which is not this fixture's subject. The terminal condition is
FS-09 §4's **`unsupported-content`, exit 2**.

`diagnose` over the same bytes also answers exit 2 — every chart part keeps §12's sentence there — so
the two verbs agree on the rung and this fixture is not a row of
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs`.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.AxisExplicit.cs` over the cross-family markup in
`ChartFixtures.CrossFamilyMarkup.cs` and the shared builder in `ChartFixtures.RenderPackages.cs` — the
same `ZipBuilder`, fixed entry order and 1980-01-01 timestamps as every other generated fixture, packed
stored. `FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the
committed bytes to the generator. Like every render fixture it carries `xl/theme/theme1.xml` and
`xl/styles.xml` in `STY/theme-sysclr-no-lastclr`'s shape (`spec/fixtures/README.md` §3), and every
chart element is written in its `CT_*` sequence order, because desktop Excel refuses a whole workbook
over one out-of-order series child.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in it is meant to be refused — eight ordinary clustered column
charts, one of them on a logarithmic axis, which is a construct Excel draws and this engine does not:
a rendering difference, not a loading one.

## Assertions

`tests/Rendlio.Charts.Tests/ChartSharedAssertionTests.cs` holds all eight charts to §11's S1–S8, with
the margins, scales and labels above (`ChartFixtureCharts.AxisExplicit`).
`tests/Rendlio.Charts.Tests/ChartCrossFamilyFixtureTests.cs`:

- `A_single_stated_bound_or_unit_has_the_others_recomputed_around_it` — the four single-override
  charts end on a gridline of their own unit at both plot edges, inside step 7's ten divisions; the
  all-stated chart's top edge carries none.
- `A_deleted_value_axis_keeps_its_scale_and_gridlines_and_drops_its_band`.
- `A_maxMin_value_axis_hangs_every_column_from_the_top`.
- `The_logarithmic_axis_is_the_one_unsupported_occurrence_and_it_is_drawn_linear`.

`tests/Rendlio.Charts.Tests/ValueScaleTests.cs`'s
`Step_8_recomputes_what_the_file_does_not_state_around_what_it_does` holds the four recomputed rows
of the table above to `ValueScaleFactory` directly, and `ChartRenderFixtureTests` holds the golden.

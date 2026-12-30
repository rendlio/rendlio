# CHT/pie-firstsliceang

**Exercises:** FS-05 **§3.3** — the pie: first series only, slice sweeps `|v_i|/Σ|v| × 360°`
clockwise from `c:firstSliceAng`, the plot's centre and the `min(W,H)/2` radius, each arc split
into segments of at most 90° drawn as cubics with `k = 4/3 × tan(θseg/4)`, and one point's own
explosion, which is reported and not drawn — over **§4** steps 1–3 and 7 with the axis steps skipped,
**§7**'s per-point colour cycle and its `c:dPt` overrides, and **§9**'s per-category legend at `r` and at
`b`. Three charts, one per sheet.

**Registered under:** `F-CHT-pie`, `F-CHT-pie-explosion`, `F-CHT-series-colors`, `F-CHT-legend`,
`F-CHT-title` — the ids this fixture draws or, for the explosion, reports.

## Intent

**The angles below are worked out by hand from §3.3; the coordinates are the golden's.** A golden alone
pins numbers without saying which rule produced them, and `ChartPieFixtureTests` asserts §11's pie row —
F1 to F7 — off the drawn paths.

### The workbook

Three sheets. Each holds a small grid the chart's caches quote, and a chart frame anchored below it
from column A to column G — six default columns by sixteen default rows, **312.48 × 232.32 pt** — which a
Letter page holds whole, so the golden carries one copy of each chart.

| sheet | grid | the chart |
|---|---|---|
| `Angles` | North 40, East 20, South 25, West 15 | **A**: `c:firstSliceAng val="90"`; a `c:dPt` `a:srgbClr` on point 1 (`7030A0`) and on point 3 (`00B050`); a `c:dPt` `c:explosion val="25"` on point 2; a title, `Share by region`; a legend at `r` |
| `Signs` | Alpha 30, Beta **−20**, Gamma **0**, Delta **`#N/A`**, Epsilon 50, and a second column `budget` of five tens | **B**: no `c:firstSliceAng`; two `c:ser`, the second of them the tens; no title; a legend at `b` |
| `Whole` | Only 42 | **C**: one value; `c:firstSliceAng val="0"`; no title and no legend |

The grids and the caches agree, and only the **caches** are rendered from — FS-05 §2's `c:f` is
never evaluated. Delta's cached value is the text `#N/A`, which is what a cache quoting an error cell
holds, and its grid cell is that error.

### The chart parts

`c:pieChart` with `c:varyColors val="1"`, children in `CT_PieChart` / `CT_PieSer` / `CT_DPt`
sequence order. **No series carries a `c:spPr`**, so every slice the two `c:dPt` fills do not colour
takes §7's per-point cycle. No `c:dLbls` anywhere: data labels are §4 step 8's arm, which
`CHT/detect-families`' chart1 reaches.

## What FS-05 says the output is

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

Excel reports a pie's plot as the square the circle fills; the rectangles here are what that square is
centred in.

| chart | left | top | right | bottom | `rect_plot` | centre | radius |
|---|---|---|---|---|---|---|---|
| A | 11.0 | 40.7 | 57.8 | 11.0 | (61.4, 181.9182) 243.5616 × 180.5218 | (183.1808, 272.1791) | 90.2609 |
| B | 11.0 | 11.0 | 11.0 | 35.1 | (61.4, 166.64) 290.48 × 186.263 | (206.64, 259.7715) | 93.1315 |
| C | 11.0 | 11.0 | 11.0 | 11.0 | (61.4, 108.56) 290.48 × 210.32 | (206.64, 213.72) | 105.16 |

Each radius is half the plot's shorter side, which is its height on all three.

### Chart A — `Angles`

**§3.3's sweeps.** Σ|v| = 100, so `θ = |v|/100 × 360°`, drawn clockwise in point order from
`A0 = 90°` (3 o'clock):

| point | value | sweep | from → to | segments, `k = 4/3·tan(θseg/4)` | colour |
|---|---|---|---|---|---|
| 0 North | 40 | **144°** | 90° → 234° | two of 72°, `k = 0.4332262616` | `4472C4` — accent 1, the cycle |
| 1 East | 20 | **72°** | 234° → 306° | one of 72° | **`7030A0`** — its `c:dPt` |
| 2 South | 25 | **90°** | 306° → 396° (36°) | **one** of 90°, `k = 0.5522847498` | `A5A5A5` — accent 3, the cycle |
| 3 West | 15 | **54°** | 36° → 450° (90°) | one of 54°, `k = 0.3201050121` | **`00B050`** — its `c:dPt` |

South's 90° is the row worth reading twice: `⌈90/90⌉ = 1`, so it is one quarter-turn and never a
quarter-turn plus an empty remainder. And the last boundary is 450°, which ChartMath reduces to 90°
exactly — the pie closes on the point it started from.

**A point's own explosion.** Point 2's `c:explosion val="25"` is not drawn: South is a slice of the
same centre and the same radius as the other three, the occurrence is reported `approximated` on
`F-CHT-pie-explosion`, and **W4007** says so. What Excel does with one is **Open 21**.

**§9's legend.** One entry per **category**, in point order, each swatch the point's colour: a column
of four squares of 5.5 pt, centred between the title and the chart area's bottom edge.

The title is 18 pt regular Arial: its run's paragraph states no `a:defRPr` (§7).

### Chart B — `Signs`

**§3.3**, from `A0 = 0` — the element is absent, and §3.3's default is 0. The first series' points read:

| point | cached | §3.3 | slice |
|---|---|---|---|
| 0 Alpha | 30 | numeric | 108°, 0° → 108°, two of 54°, `4472C4` |
| 1 Beta | **−20** | a negative plots at its **magnitude**, and raises nothing | 72°, 108° → 180°, `ED7D31` |
| 2 Gamma | **0** | draws no slice, keeps its colour slot — **W4008** idx 2 | — |
| 3 Delta | **`#N/A`** | not a number: draws no slice, keeps its colour slot — **W4008** idx 3 | — |
| 4 Epsilon | 50 | numeric | 180°, 180° → 360°, two of 90°, **`5B9BD5`** |

Σ|v| = 30 + 20 + 50 = 100. Epsilon's colour is the row that says the slot is **kept**: it is point 4,
so accent 5 — not the accent 3 a cycle counted over the drawn slices would give it. Had the negative
been skipped instead, Σ would be 80 and Alpha alone would sweep 135°.

**The second series** — the five tens — is §3.3's "extra series → W4006, skipped": **W4006** reads
`Pie chart has 1 extra series; only the first rendered`, and no slice of it is drawn.

**§9's legend** lists all five categories, the two with no slice in their own slots' colours: one row
under the pie, centred on the chart, left to right `4472C4`, `ED7D31`, `A5A5A5`, `FFC000`, `5B9BD5`.

### Chart C — `Whole`

**One value is a 360° slice.** `⌈360/90⌉ = 4` quarter-turns, `k·r = 0.5522847498 × 105.16 = 58.0783`,
and the path is exactly:

    M 206.64 213.72
    L 206.64 108.56
    C 264.7183 108.56    311.8 155.6417      311.8 213.72
    C 311.8 271.7983     264.7183 318.88     206.64 318.88
    C 148.5617 318.88    101.48 271.7983     101.48 213.72
    C 101.48 155.6417    148.5617 108.56     206.64 108.56
    Z

The fourth cubic ends on `(206.64, 108.56)` — the arc start — to the last bit: its angle is 360°, which
ChartMath reduces to 0° exactly before taking its sine and cosine. The `L` from the centre lies inside
the fill and draws nothing a filled path can show, so the disc has **no seam**. Its colour is
accent 1, `4472C4`.

## Expected report

`features[]` carries **one** `F-CHT-*` row: `F-CHT-pie-explosion`, `approximated`, count 1, located on
chart A's frame. Everything else the three charts carry — `F-CHT-pie`, `F-CHT-series-colors`,
`F-CHT-legend`, `F-CHT-title` — is `rendered`, and FS-09 §6 keeps `rendered` out of a `convert`
report.

The chart warnings are four: **W4006** (warn) and two **W4008** (warn), on chart B's frame
(`Signs!A8!Signs 1`), and **W4007** (info) on chart A's (`Angles!A7!Angles 1`). No **W4021**: all
three parts are drawn, so §12's sentence is written for none of them. The run also carries the font
front's W5002. The terminal condition is FS-09 §4's `warnings`, **exit 1**.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers none of the three chart parts to a renderer and each keeps FS-05 §12's
sentence: **W4021** three times, and every construct §12's table keys on reported `unsupported` —
`F-CHT-pie` and `F-CHT-series-colors` three times each, `F-CHT-legend` twice, and
`F-CHT-pie-explosion` and `F-CHT-title` once each — with a detail that names the verb rather than
implying a render. W4006, W4007 and W4008 are a conversion's alone: they are raised by the renderer
that reads the series, which a diagnose never reaches. That is FS-05 Open 32 (l)'s documented
fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a diagnose's exit 2 a
statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.PieFirstSliceAng.cs` over the shared builder in
`ChartFixtures.RenderPackages.cs` — the same `ZipBuilder`, the same fixed entry order, the same
stored (uncompressed) entries and the same 1980-01-01 timestamps as every other generated fixture
in this tree. `FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the
committed bytes to the generator.

Like the other render fixtures it carries **`xl/theme/theme1.xml` and `xl/styles.xml`**: §7's
per-point colours come out of the theme's accent slots, and a pie with no theme would exercise FS-05
`OPEN-32`'s grey fallback instead.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row. Nothing in this package is meant to be refused: three
ordinary sheets with three ordinary pie charts.

## Assertions

`tests/Rendlio.Charts.Tests/ChartPieFixtureTests.cs` — §11's pie row over the conversion:

- `F1_every_sweep_is_its_share_of_the_turn_and_the_sweeps_make_a_full_turn`
- `F2_the_first_slice_starts_at_firstSliceAng_and_at_twelve_oclock_without_it`
- `F3_slices_run_clockwise_in_point_order_and_share_their_edges`
- `F4_slices_take_the_per_point_cycle_unless_their_dPt_says_otherwise` — and the legend's swatches
- `F5_the_extra_series_is_skipped_and_W4006_says_how_many`
- `F6_a_negative_plots_at_its_magnitude_and_a_zero_and_an_error_keep_their_slots`
- `F7_the_radius_and_the_centre_are_section_3_3s`
- `A_pie_of_one_value_is_four_quarter_turns_closing_on_its_start`,
  `The_exploded_point_is_drawn_unexploded_and_reported`,
  `The_convert_report_carries_the_explosion_and_the_four_pie_warnings_and_nothing_else_of_the_charts`,
  `S2_the_pie_title_is_drawn_at_section_7s_size`

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs` holds the golden byte for byte and §11's S8,
and `ChartConversionInvariantTests` the IR contract, the one font table and the PDF's determinism.

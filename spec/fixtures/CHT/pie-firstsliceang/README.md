# CHT/pie-firstsliceang

**Exercises:** FS-05 **§3.3** — the pie: first series only, slice sweeps `|v_i|/Σ|v| × 360°`
clockwise from `c:firstSliceAng`, the centre and the `min(W,H)/2 − 11 pt` radius, each arc split
into segments of at most 90° drawn as cubics with `k = 4/3 × tan(θseg/4)`, and the M1S explosion
arm — over **§4** steps 1–3 and 7 with the axis steps skipped, **§7**'s per-point colour cycle and
its `c:dPt` overrides, and **§9**'s per-category legend at `r` and at `b`. Three charts, one per
sheet.

**Registered under:** `F-CHT-pie`, `F-CHT-pie-explosion`, `F-CHT-series-colors`, `F-CHT-legend`,
`F-CHT-title` — the ids this fixture draws or, for the explosion, reports.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden.** A golden alone pins arithmetic without saying which rule produced it, so §3.3's angles,
radius and control points are worked through here and `ChartPieFixtureTests` asserts §11's pie row
— F1 to F7 — off the drawn paths.

### The workbook

Three sheets. Each holds a small grid the chart's caches quote, and a chart frame anchored below it
from column A to column G — six default columns by sixteen default rows, **288 × 240 pt** — which a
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

**Carry the full quotient, not the printed one.** Every operand below is shown at the IR's 1e-4 pt
and computed at full precision; where the last place of a printed sum disagrees with the golden, the
printed operand is the approximate one — **the golden is the authority, and the tests read it.**

### Chart A — `Angles`

**§4 steps 1–3.** `rect_chart` is **(50.4, 144) → (338.4, 384)**. Step 1 insets 6 pt: the inner rect
is (56.4, 150) 276 × 228. Step 2's title band is `1.2 × 14 + 6 =` **22.8**, so the inner rect's top
moves to **172.8** and its height to **205.2**. Step 3's `r` legend reserves the widest entry plus its
sample, its gap and the 8 pt pad — `4.94 + 2.15 + 21.4365 + 8 =` **36.5265**, `North` at 9 pt being
the widest — well under the cap of `0.30 × 276 = 82.8`. Steps 4–6 are skipped for a pie, so

    rect_plot = (56.4, 172.8) 239.4735 × 205.2

which is the `clipRect` §4 step 7 wraps the slices in.

**§3.3's radius and centre.** The plot is wider than it is tall, so `r = 205.2/2 − 11 =` **91.6**,
about the plot's centre **(176.1367, 275.4)**.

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

North's path, in full: `M 176.1367 275.4`, `L 267.7367 275.4` (the arc start at 90°,
`(cx + r, cy)`), then two cubics with `k·r = 0.4332262616 × 91.6 = 39.6835`:

    C 267.7367 315.0835   242.1840 350.2539   204.4427 362.5168      (90° → 162°)
    C 166.7014 374.7797   125.3562 361.3458   102.0308 329.2411      (162° → 234°)

— the first control point being `p0 + k·r·(cos 90°, sin 90°) = (267.7367, 275.4 + 39.6835)`, the
tangent under the clockwise-from-12 convention, and each end point `(cx + r·sin α, cy − r·cos α)`.

**§3.3's explosion, M1S arm.** Point 2's `c:explosion val="25"` is not drawn: South is a slice of the
same centre and the same radius as the other three, the occurrence is reported `approximated` on
`F-CHT-pie-explosion`, and **W4007** says so.

**§9's legend.** One entry per **category**, in point order, each swatch the point's colour: a column
of four 4.94 pt squares at x **299.8735** — §9's last row puts the box 10 pt inside the chart area's
right edge — stepping 16.875 pt from y **247.6175**, the column centred on the 205.2 pt band.

### Chart B — `Signs`

**§4 steps 1–3.** `rect_chart` is **(50.4, 159) → (338.4, 399)**; inner (56.4, 165) 276 × 228; no
title. The `b` legend is one row of five entries — they fit the inner width — so its reserve is one
pitch plus the 4 pt pad, `16.875 + 4 =` **20.875**, and the plot is **(56.4, 165) 276 × 207.125**.

**§3.3.** `r = 207.125/2 − 11 =` **92.5625** about **(194.4, 268.5625)**, from `A0 = 0` — the element
is absent, and §3.3's default is 0. The first series' points read:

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

**§9's legend** lists all five categories, the two with no slice in their own slots' colours: a row
of squares at y **378.0925**, left to right `4472C4`, `ED7D31`, `A5A5A5`, `FFC000`, `5B9BD5`.

### Chart C — `Whole`

`rect_chart` is **(50.4, 99) → (338.4, 339)**; no title and no legend, so the plot is the inner rect,
**(56.4, 105) 276 × 228**, `r = 228/2 − 11 =` **103** about **(194.4, 219)**.

**One value is a 360° slice.** `⌈360/90⌉ = 4` quarter-turns, `k·r = 0.5522847498 × 103 = 56.8853`,
and the path is exactly:

    M 194.4 219
    L 194.4 116
    C 251.2853 116       297.4 162.1147      297.4 219
    C 297.4 275.8853     251.2853 322        194.4 322
    C 137.5147 322       91.4 275.8853       91.4 219
    C 91.4 162.1147      137.5147 116        194.4 116
    Z

The fourth cubic ends on `(194.4, 116)` — the arc start — to the last bit: its angle is 360°, which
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
three parts are drawn, so §12's sentence is written for none of them. The run's own warnings beside
them are the unlicensed run's W9001 and the Calibri → Carlito substitution's W5002, neither a
chart's. The terminal condition is FS-09 §4's `warnings`, **exit 1**.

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
  `S2_the_pie_title_is_drawn_at_fourteen_points`

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs` holds the golden byte for byte and §11's S8,
and `ChartConversionInvariantTests` the IR contract, the one font table and the PDF's determinism.

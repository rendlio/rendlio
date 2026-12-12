# CHT/line-markers-gaps

**Exercises:** FS-05 **§3.2** (vertices at slot centres, one polyline per run, the M1S smooth arm),
**§6**'s three blank rules — `gap`, `zero` and `span` — **§8**'s markers (an explicit symbol, a
`c:dPt` override, the symbol-less `c:marker` that takes the `auto` cycle, a stroked shape),
**§9**'s line-family legend sample, and §4, §5 and §7 as the line family reaches them. The same
three-series line chart three times, once per `c:dispBlanksAs` value, so every difference between
the three pages is §6's.

**Registered under:** `F-CHT-line`, `F-CHT-markers`, `F-CHT-series-colors` and `F-CHT-legend` —
and it raises **W4004** on `F-CHT-smooth`, the M4 id whose M1S arm it exercises.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden** — the rule `CHT/column-clustered-basic` set for the render fixtures. A golden alone pins
arithmetic without saying which rule produced it; `ChartRenderFixtureTests.Lines.cs` asserts the
same numbers from the formulas, reading only the plot rectangle off the document.

### The workbook

Three sheets, `Gap`, `Zero` and `Span`, with the same grid: a header row (the shared generator's
`region`, then the three series names) and six category rows. A blank cell is an empty inline string
in the grid and is **absent from the cache** — §2's "missing idx = blank point".

| | A | B (`north`) | C (`south`) | D (`east`) |
|---|---|---|---|---|
| 2 | Mon | 12 | 8 | 5 |
| 3 | Tue | 15 | | 7 |
| 4 | Wed | | 10 | 6 |
| 5 | Thu | 18 | | 9 |
| 6 | Fri | 16 | 9 | 8 |
| 7 | Sat | 20 | 11 | 10 |

Each sheet's chart is anchored below the grid, from column A row 8 to column G row 24 (zero-based
anchor rows) — six default columns by sixteen default rows, 288 × 240 pt, one page each. Only the
caches are rendered from; FS-05 §2's `c:f` is never evaluated.

### The chart part

`c:lineChart`, `grouping standard`, `c:varyColors val="0"`, three `c:ser` with cached names, a shared
`c:strCache` of categories and a sparse `c:numCache` each:

| series | `c:marker` | `c:dPt` | `c:smooth` |
|---|---|---|---|
| `north` | `circle`, size 5 | idx 5 (`Sat`): its own `c:marker`, `diamond`, size 8 | 0 |
| `south` | size 5 and **no `c:symbol`** | — | 0 |
| `east` | `x`, size 5 | — | **1** |

Then the plot-level `<c:marker val="1"/>` — the show-markers flag Excel writes beside per-series
symbols — and the axis pair; a `c:catAx` at `b`, a `c:valAx` at `l` with `c:majorGridlines`, a
`c:legend` at `r`, `c:autoTitleDeleted val="1"`, and `c:dispBlanksAs` set to the sheet's rule.
**No `c:spPr` anywhere**, so every colour drawn is §7's cycle.

## What FS-05 says the output is

### §4 steps 1–5 — the rectangles

`rect_chart` is **(50.4, 174) → (338.4, 414)**, 288 × 240 pt; step 1 fills it with bg1, strokes its
border at 0.75 pt sRGB(217,217,217) and insets 6 pt, leaving the inner rect (56.4, 180) 276 × 228.
There is no title — `c:autoTitleDeleted` is 1, and three named series would not give an auto-title
anyway. The bands:

| band | §4 | arithmetic | pt |
|---|---|---|---|
| legend, right | step 3 | widest entry + 8 under the 0.30 × 276 = 82.8 cap — `19.20 + 2.15 + 20.7377 + 8` | 50.0877 |
| value labels, left | step 4 | widest label + 2 + 2.25 — `10`…`25` at 9 pt are 9.1230 | 13.373 |
| category labels, bottom | step 4 | `1.2 × 9 + 2 + 2.25` | 15.05 |

so

    rect_plot = (69.773, 180) 212.5392 × 212.95 pt

which is the `clipRect` §4 step 7 wraps the series in. The widest legend text is `south` at
**20.7377** pt (`north` 20.3554, `east` 15.2225), and the legend sample is §9's **19.20 pt line**
rather than the 4.94 pt square — which is the whole difference between this reserve and a bar
chart's with the same names.

### §5 — the value axis

Plotted data spans **5 … 20** on `Gap` and `Span`, and **0 … 20** on `Zero`, whose substituted zeros
are plotted values. Step 3's include-zero pulls the floor to 0 on all three — §5's "on **every**
family", which is §11's line **F7**: no value on two of the three pages is below 5, and the axis still
starts at 0. Step 4 pads the non-zero end: `0.05 × 20 = 1` → **21**. Step 5: `rough = 2.1`, `k = 0`,
`f = 2.1 > 2`, so `u =` **5**; step 6 snaps to `[0, 25]` at `d = 5`.

| axisMin | axisMax | unit | labels |
|---|---|---|---|
| 0 | 25 | 5 | `0`, `5`, `10`, `15`, `20`, `25` |

The same on every page. Six gridlines, 0.75 pt sRGB(217,217,217), at
`y = 392.95, 350.36, 307.77, 265.18, 222.59, 180` — and `y(v) = 392.95 − v/25 × 212.95
= 392.95 − 8.518·v` throughout.

### §3.2 — the vertices

`n = 6`, `S = 212.5392 / 6 = 35.4232`, `x_i = 69.773 + (i + 0.5) × 35.4232`:

| i | category | x_i |
|---|---|---|
| 0 | Mon | 87.4846 |
| 1 | Tue | 122.9078 |
| 2 | Wed | 158.3310 |
| 3 | Thu | 193.7542 |
| 4 | Fri | 229.1774 |
| 5 | Sat | 264.6006 |

and the values each series plots, through `y(v)`:

| v | 0 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 15 | 16 | 18 | 20 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| y(v) | 392.95 | 350.36 | 341.842 | 333.324 | 324.806 | 316.288 | 307.77 | 299.252 | 290.734 | 265.18 | 256.662 | 239.626 | 222.59 |

Every polyline is a `strokePath` of `M` then one `L` per further vertex, **2.25 pt** (§3.2, §7) in
the series' colour.

### §6 — the runs, page by page

| page | `north` (12, 15, _, 18, 16, 20) | `south` (8, _, 10, _, 9, 11) | `east` (5, 7, 6, 9, 8, 10) |
|---|---|---|---|
| `Gap` | **two** runs: Mon–Tue, Thu–Sat | **one** run, Fri–Sat; Mon and Wed alone | one run of six |
| `Zero` | one run of six, Wed at `y(0)` | one run of six, Tue and Thu at `y(0)` | one run of six |
| `Span` | one run of five, Tue joined straight to Thu | one run of four: Mon, Wed, Fri, Sat | one run of six |

So `Gap`'s north is `M 87.4846,290.734 L 122.9078,265.18` and `M 193.7542,239.626 L 229.1774,256.662
L 264.6006,222.59`, and its south is the single `M 229.1774,316.288 L 264.6006,299.252`. **A run of
one point draws no segment and keeps its marker** — south's Mon and Wed — because §8's markers are
per numeric point (FS-05 `OPEN-35`(b)). Under `zero` each substituted 0 is a point of value 0 and takes
the marker any point takes (`OPEN-35`(h)); its vertex is on the plot's bottom edge, so half of each
such marker is outside §4 step 7's clip.

### §8 — the markers

Drawn after the polyline of the same series, centred on each vertex, filled in the series' colour —
§7's "marker fill = line colour":

- **`north`** — `circle` at size 5: radius 2.5 and four cubic Béziers whose control points sit
  `k·r = 0.5523 × 2.5 = 1.38075` pt along the tangents; Mon's is `M 89.9846,290.734 C 89.9846,292.1147
  …`. Its `Sat` point carries a `c:dPt` whose own `c:marker` says `diamond` at size 8, which overrides
  the series' symbol and size there alone: vertices `(264.6006, 218.59)`, `(268.6006, 222.59)`,
  `(264.6006, 226.59)`, `(260.6006, 222.59)`.
- **`south`** — its `c:marker` names no symbol, so §8's cycle by series index gives the second
  series a **square**, 5 × 5: Mon's is `(84.9846, 322.306)` to `(89.9846, 327.306)`.
- **`east`** — `x`, one of §8's four stroked shapes: the two diagonals of the 5 × 5 box as one
  `strokePath` at §8's **0.75 pt** pen in the series colour.

### §3.2's smooth flag

`east` states `c:smooth val="1"`. §3.6's curve is M4, so at this milestone it is drawn through the same
points with **straight segments** — its `strokePath` holds no `C` — and each chart raises **W4004**
once, with `F-CHT-smooth` reported `approximated`.

### §7 — the colours

No series states a colour, so `k = j mod 6` of the theme's accents: **`4472C4`**, **`ED7D31`**,
**`A5A5A5`**, for line and markers alike. The theme part is the generator's (see Provenance).

### §9 — the legend

`c:legendPos val="r"`: a single column, one entry per series in document order. Each sample is a
horizontal line **19.20 pt** long at the series' 2.25 pt and colour, from x **286.3122** to
**305.5122**, with **the series' own marker** centred on it at x **295.9122** — `north`'s is the circle,
not the diamond its one `c:dPt` asks for, because the sample describes the series. The text starts
**2.15 pt** after the line, at **307.6622**. Rows pitch **16.875 pt**, and the three-row box (50.625
pt) is centred in the inner rect, so the entries centre at `y = 277.125, 294, 310.875`.

The box's outer edge is §9's **10 pt** from the chart-area edge: `south`, the widest entry, ends at
`307.6622 + 20.7377 = 328.3999` against the chart area's right edge of 338.4 (FS-05 `OPEN-32`(r)).

## Expected report

From FS-05's table, **three `info` W4004**, one per chart, located on each frame (`Gap!A9!Gap 1`,
`Zero!A9!Zero 1`, `Span!A9!Span 1`), and one `features[]` entry, **`F-CHT-smooth` `approximated`**,
count 3. Every other construct is `rendered` — the line, the markers, the colours, the axes, the
gridlines, the legend — and FS-09 §6 keeps `rendered` out of a `convert` report. The run also carries
the font front's W5002 (Calibri → Carlito), which is not this fixture's subject; its terminal condition is FS-09 §4's `warnings`, exit 1.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.LineMarkersGaps.cs`, over the line markup in
`ChartFixtures.LineChartMarkup.cs` and the shared builder in `ChartFixtures.RenderPackages.cs` — the
same `ZipBuilder`, the same fixed entry order and the same 1980-01-01 timestamps as every other
generated fixture in this tree. `FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces`
holds the committed bytes to the generator.

Like the other render fixtures it carries **`xl/theme/theme1.xml` and `xl/styles.xml`** in
`STY/theme-sysclr-no-lastclr`'s shape (`spec/fixtures/README.md` §3), so §7's colours come out of the
theme's accent slots. Every element of the chart part is written in its `CT_*` sequence order —
`CT_LineChart`, `CT_LineSer`, `CT_Marker`, `CT_DPt` — because desktop Excel refuses a whole workbook
over one out-of-order series child, measured on `CHT/detect-families`' first draft.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in this package is meant to be refused — three ordinary sheets,
each with an ordinary line chart.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.Lines.cs`:

- `F1_F2_F5_F6_every_vertex_is_at_its_slot_centre_and_value_in_its_rules_runs` — per page, the runs
  of the table above, each vertex at `x_i` and `y(v)`, each polyline 2.25 pt in its series' colour.
- `F2_a_point_alone_between_blanks_draws_its_marker_and_no_segment` — `Gap`'s south.
- `F3_each_marker_is_section_8s_symbol_at_its_size_on_its_vertex` — per page, every marker's shape,
  size and centre, the `c:dPt` diamond and the substituted zeros' markers included.
- `F4_the_smoothed_series_is_drawn_straight_and_each_chart_raises_W4004`.
- `F7_S4_the_value_axis_is_section_5s_zero_to_twenty_five_by_five` — per page.
- `S5_a_gridline_is_drawn_at_each_of_the_six_ticks`.
- `S3_each_legend_sample_is_a_line_with_the_series_marker_centred_on_it`.
- `The_line_fixtures_report_carries_the_smooth_flag_and_nothing_else_from_FS_05`.

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs` holds the golden and §11 S8 for it with the
other render fixtures.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers no chart part to a renderer and each of the three keeps FS-05 §12's sentence:
**W4021**, and every construct §12's table keys on reported `unsupported`, three times —
`F-CHT-axis-category`, `F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-line`,
`F-CHT-markers`, `F-CHT-series-colors` and `F-CHT-smooth` — with a detail that names the verb rather
than implying a render. W4004 is a conversion's alone: it is raised by the renderer that draws the
smoothed series straight, which a diagnose never reaches. That is FS-05 Open 32 (l)'s documented
fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a diagnose's exit 2 a
statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

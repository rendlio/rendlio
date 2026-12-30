# CHT/line-markers-gaps

**Exercises:** FS-05 **§3.2** (vertices at slot centres, one polyline per run) and **§3.6**'s curve for
`c:smooth`, **§6**'s three blank rules — `gap`, `zero` and `span` — **§8**'s markers (an explicit symbol, a
`c:dPt` override, the symbol-less `c:marker` that takes the `auto` cycle, a stroked shape),
**§9**'s line-family legend sample, and §4, §5 and §7 as the line family reaches them. The same
three-series line chart three times, once per `c:dispBlanksAs` value, so every difference between
the three pages is §6's.

**Registered under:** `F-CHT-line`, `F-CHT-markers`, `F-CHT-series-colors` and `F-CHT-legend`.

## Intent

**The scale and the runs below are worked out by hand from the section that states them; the coordinates
are the golden's.** `ChartRenderFixtureTests.Lines.cs` computes every vertex from the formulas, reading
only the plot rectangle off the document.

### The workbook

Three sheets, `Gap`, `Zero` and `Span`, with the same grid: a header row (the shared generator's
`region`, then the three series names) and six category rows. A blank cell is not written
in the grid and is **absent from the cache** — §2's "missing idx = blank point". It holds no empty text
either: desktop Excel plots a text as zero.

| | A | B (`north`) | C (`south`) | D (`east`) |
|---|---|---|---|---|
| 2 | Mon | 12 | 8 | 5 |
| 3 | Tue | 15 | | 7 |
| 4 | Wed | | 10 | 6 |
| 5 | Thu | 18 | | 9 |
| 6 | Fri | 16 | 9 | 8 |
| 7 | Sat | 20 | 11 | 10 |

Each sheet's chart is anchored below the grid, from column A row 8 to column G row 24 (zero-based
anchor rows) — six default columns by sixteen default rows, 312.48 × 232.32 pt, one page each. Only the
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

`rect_chart` is **(50.4, 170.16) → (362.88, 402.48)**, 312.48 × 232.32 pt. There is no title — `c:autoTitleDeleted` is
1, and three named series would not give an auto-title anyway.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

On all three pages they are **25.9** left, **11.1** top, **70.0** right and **25.1** bottom, so

    rect_plot = (76.3367, 181.16) 216.4513 × 196.263 pt

which is the `clipRect` §4 step 7 wraps the series in.

### §5 — the value axis

Plotted data spans **5 … 20** on `Gap` and `Span`, and **0 … 20** on `Zero`, whose substituted zeros
are plotted values. The data is not far from zero, so step 3's include-zero pulls the floor to 0 on all
three, which is §11's line **F7**. Step 4 pads the non-zero end: `0.05 × 20 = 1` → **21**. Step 5:
`rough = 2.1`, `k = 0`, `f = 2.1 > 2`, so `u =` **5**; step 6 snaps to `[0, 25]` at `d = 5`.

| axisMin | axisMax | unit | labels |
|---|---|---|---|
| 0 | 25 | 5 | `0`, `5`, `10`, `15`, `20`, `25` |

The same on every page: six gridlines, and `y(v) = P.bottom − v/25 × H`.

### §3.2 — the vertices

`n = 6`, `S = W / 6 =` **36.0752**, `x_i = P.left + (i + 0.5) × S`. Every straight polyline is a
`strokePath` of `M` then one `L` per further vertex, **1.5 pt** wide — three times the theme's first line
style of 0.5 pt (§7) — in the series' colour.

### §6 — the runs, page by page

| page | `north` (12, 15, _, 18, 16, 20) | `south` (8, _, 10, _, 9, 11) | `east` (5, 7, 6, 9, 8, 10) |
|---|---|---|---|
| `Gap` | **two** runs: Mon–Tue, Thu–Sat | **one** run, Fri–Sat; Mon and Wed alone | one run of six |
| `Zero` | one run of six, Wed at `y(0)` | one run of six, Tue and Thu at `y(0)` | one run of six |
| `Span` | one run of five, Tue joined straight to Thu | one run of four: Mon, Wed, Fri, Sat | one run of six |

**A run of one point draws no segment and keeps its marker** — `Gap`'s south on Mon and Wed — because
§8's markers are per numeric point (FS-05 `OPEN-35`(b)). Under `zero` each substituted 0 is a point of
value 0 and takes the marker any point takes (`OPEN-35`(h)); its vertex is on the plot's bottom edge, and
the marker is whole, over the axis: no marker is clipped (§8).

### §8 — the markers

Drawn after the polyline of the same series and outside its clip, centred on each vertex, filled in the series' colour with an
edge of the same colour at the theme's first line width, **0.5 pt**:

- **`north`** — `circle` at size 5, four cubic Béziers at `k = 0.5523`. Its `Sat` point carries a `c:dPt`
  whose own `c:marker` says `diamond` at size 8, which overrides the series' symbol and size there alone.
- **`south`** — its `c:marker` names no symbol, so §8's cycle by series index gives the second
  series a **square**, 5 × 5.
- **`east`** — `x`, one of §8's four stroked shapes: the two diagonals of the 5 × 5 box as one
  `strokePath` with the same 0.5 pt pen.

### §3.2's smooth flag

`east` states `c:smooth val="1"`, so its line is §3.6's curve: one `M` and five `C` through the same six
vertices a straight line would join, at the same width and colour, with its markers on it. That is
`rendered`, and nothing is reported.

### §7 — the colours

No series states a colour, so `k = j mod 6` of the theme's accents: **`4472C4`**, **`ED7D31`**,
**`A5A5A5`**, for line and markers alike. The theme part is the generator's (see Provenance).

### §9 — the legend

`c:legendPos val="r"`: a single column, one entry per series in document order. Each sample is a
horizontal line **19.20 pt** long at the series' 1.5 pt and colour, with **the series' own marker** centred
on it — `north`'s is the circle, not the diamond its one `c:dPt` asks for, because the sample describes
the series. The text starts **2.1 pt** after the line. The widest entry, `south`, ends **10.1 pt** inside
the chart area's right edge, and with no title the column is centred in the chart area's height.

## Expected report

**Nothing from FS-05**: the lines, the curve, the markers, the colours, the axes, the gridlines and the
legend are all `rendered`, and FS-09 §6 keeps `rendered` out of a `convert` report. No W40xx is raised.
The run carries the font front's W5002 (Calibri → Carlito), which is `info` and not this fixture's
subject; its terminal condition is FS-09 §4's `success`, exit 0.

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
bytes at Excel 16.0.20625. Nothing in this package is meant to be refused — three ordinary sheets,
each with an ordinary line chart.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.Lines.cs`:

- `F1_F2_F5_F6_every_vertex_is_at_its_slot_centre_and_value_in_its_rules_runs` — per page, the runs
  of the table above, each vertex at `x_i` and `y(v)`, each polyline 1.5 pt in its series' colour.
- `F2_a_point_alone_between_blanks_draws_its_marker_and_no_segment` — `Gap`'s south.
- `F3_each_marker_is_section_8s_symbol_at_its_size_on_its_vertex` — per page, every marker's shape,
  size and centre, the `c:dPt` diamond and the substituted zeros' markers included.
- `F4_the_smoothed_series_is_one_curve_through_its_points`.
- `F7_S4_the_value_axis_is_section_5s_zero_to_twenty_five_by_five` — per page.
- `S5_a_gridline_is_drawn_at_each_of_the_six_ticks`.
- `S3_each_legend_sample_is_a_line_with_the_series_marker_centred_on_it`.
- `The_line_fixtures_report_carries_nothing_from_FS_05`.

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs` holds the golden and §11 S8 for it with the
other render fixtures.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 0**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers no chart part to a renderer and each of the three keeps FS-05 §12's sentence:
**W4021**, and every construct §12's table keys on reported `unsupported`, three times —
`F-CHT-axis-category`, `F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-line`,
`F-CHT-markers`, `F-CHT-series-colors` and `F-CHT-smooth` — with a detail that names the verb rather
than implying a render. That is FS-05 Open 32 (l)'s documented fallback for a verb that runs no LAYOUT,
and it is why FS-09 §4 makes a diagnose's exit 2 a statement about the file and not a forecast of a
conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

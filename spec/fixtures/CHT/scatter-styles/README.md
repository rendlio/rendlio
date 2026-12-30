# CHT/scatter-styles

**Exercises:** FS-05 **§3.5** — the XY scatter family over the **§4** layout pipeline: x from
`c:xVal` and y from `c:yVal` on two value axes scaled by **§5** steps 1–8 (step 3's include-zero on
both), points joined in document `idx` order, the six `c:scatterStyle` values, §3.5's ordinal
fallback with **W4009**, the smooth styles over series that state `c:smooth` 0, **§8**'s marker
constructions with **W4014** for a name §8 does not list, **§6**'s `gap`, **§9**'s line/scatter
legend sample, and §5's axis number formats through FS-02 on a workbook stating `date1904`.

**Registered under:** `F-CHT-scatter` and `F-CHT-markers` (FS-05).

## Intent

**The scales and the shapes below are worked out by hand from the section that states them; the
coordinates are the golden's.** `tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.Scatter.cs` computes
every point from the formulas.

**Two sentences of FS-05 are easy to read the other way.** §3.5 applies §5 step 3's include-zero to
**both** axes ("measured on both of them"), so §11's scatter F2 is the forced zero and not its absence;
and a series whose symbol is `auto` or absent takes §8's **cycle** by §3.5's own decision, not a circle.

### The two workbooks

Two packages in one directory, for the reason `CHT/detect-families` gives its malformed and dialect
workbooks: **desktop Excel refuses one of the six styles**, and a fixture whose other seven charts are
meant to open must not be refused with it.

- **`input.xlsx`** — seven sheets, one chart each, on a workbook stating
  `<workbookPr date1904="1"/>`: `Marker`, `Line`, `LineMarker`, `Smooth`, `SmoothMarker` (five of the
  six styles over the same two series), `TextX` (the ordinal fallback twice, beside a series with no
  y cache) and `Dates` (a date-valued x axis, and an axis title on each axis).
- **`none.xlsx`** — one sheet, `None`, carrying the sixth style, `<c:scatterStyle val="none"/>`, over
  the same two series as the five above.

The two series the six style sheets draw, as their caches state them:

| `idx` | `alpha` x | `alpha` y | `beta` x | `beta` y |
|---:|---:|---:|---:|---:|
| 0 | 1 | 2 | 1.5 | 1 |
| 1 | 3 | 3 | 2.5 | 2.5 |
| 2 | 2 | 5 | 3.5 | 1.5 |
| 3 | 5 | 4 | 4.5 | *(no point)* |
| 4 | 4 | 6 | 5.5 | 3.5 |
| 5 | | | 6.5 | 2 |

`alpha`'s x values **double back** — 1, 3, 2, 5, 4 — so §3.5's "points sorted by document idx (not by
x)" draws a line that doubles back with them, where an x-sorted one would run left to right. `beta`'s
`c:yVal` has no point at `idx` 3, so that point is blank (FS-05 OPEN-39(l): a point is plotted only
where both its values are numbers) and §6's `gap` — the chart's `c:dispBlanksAs` — breaks the line
there. No series states a fill or a line, so §7's cycle colours them: `alpha` accent1 `4472C4`,
`beta` accent2 `ED7D31`, and `TextX`'s third series accent3 `A5A5A5`. Every series states
`c:smooth val="0"`.

| sheet | `c:scatterStyle` | `alpha`'s marker | `beta`'s marker |
|---|---|---|---|
| `Marker` | `marker` | `diamond`, `c:size` 9 | no `c:marker` |
| `None` (`none.xlsx`) | `none` | `circle` | `plus`, `c:size` 7 |
| `Line` | `line` | no `c:marker` | no `c:marker` |
| `LineMarker` | `lineMarker` | `triangle`, and a `c:dPt` at `idx` 2 stating `circle` at `c:size` 8 | `picture` |
| `Smooth` | `smooth` | no `c:marker` | no `c:marker` |
| `SmoothMarker` | `smoothMarker` | `x` | `star` |
| `TextX` | `lineMarker` | `dot` | `c:marker` stating `c:size` 6 and no symbol |
| `Dates` | `lineMarker` | `square`, `c:size` 7 | `diamond` |

`Marker` alone writes `c:majorGridlines` on its horizontal axis too; every sheet writes it on the
vertical one.

## What FS-05 says the output is

### §4 steps 1–5 — the rectangles

Every frame is the anchor's **(50.4, 174) → (338.4, 414)**, 288 × 240 pt: six default columns by
sixteen default rows, anchored one row below each sheet's seven-row grid (a header row and up to six
points), which a Letter page holds whole.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

| sheet | left | top | right | bottom | `rect_plot` |
|---|---|---|---|---|---|
| the five style sheets and `None` | 20.8 | 40.8 | 71.9 | 25.1 | (71.2684, 214.7982) 194.8146 × 174.1447 |
| `TextX` | 20.8 | 40.8 | 79.8 | 25.1 | (71.2684, 214.7982) 187.1193 × 174.1447 |
| `Dates` | 50.5 | 40.8 | 83.0 | 54.8 | (101.0166, 214.7982) 154.3853 × 144.3965 |

`TextX`'s legend holds a wider name, `gamma`. `Dates` carries an axis title on each axis. Its right margin
is the engine's own number: Excel labels that axis from the cells, which carry no date format, and half
of the last label stands outside the plot.

### §5 — both axes

Over the style sheets' plotted points — `beta`'s `idx` 3 is not one, so its x of 4.5 is no part of
the horizontal scale:

| axis | data | step 3 | step 4 | step 5 | steps 6–7 | ticks |
|---|---|---|---|---|---|---|
| horizontal | 1 … 6.5 | floor to **0** | `6.5 + 0.325 = 6.825` | `rough = 0.6825`, `k = −1`, `f = 6.825` → `u = 1` | seven divisions where the axis has room for five, so `u = 2`: 0 … 8, `d = 4` | 0, 2, 4, 6, 8 |
| vertical | 1 … 6 | floor to **0** | `6 + 0.3 = 6.3` | `rough = 0.63` → `u = 1` | 0 … 7, `d = 7` | 0, 1, …, 7 |

**This row is §11's scatter F2, and it is the forced zero.** Both data ranges start at 1 and neither
axis starts there: step 3 pulls each floor to 0, on the horizontal axis exactly as on the vertical,
because §3.5 says it was measured on both. The axes cross at each other's zero, which here is the plot's
bottom-left corner.

### §3.5 — the points, in `idx` order

`x(v) = P.left + v/8 × W` and `y(v) = P.bottom − v/7 × H` on the style sheets.

Where a style draws a line it is one 1.5 pt polyline for `alpha`, through its five points in `idx` order —
x along it reads 1, 3, 2, 5, 4, doubling back twice — and two for `beta`, `idx` 0–2 and `idx` 4–5, the
blank between them breaking the run (§6's `gap`). 1.5 pt is three times the theme's first line style (§7).

### §3.5's style matrix

| sheet | line | markers | what decides it |
|---|---|---|---|
| `Marker` | no | 10 | `marker` → markers only |
| `None` | no | 10 | `none` → markers only, **as §3.5 reads** (FS-05 OPEN-39(a)) |
| `Line` | 3 polylines | none | `line` → line only; neither series states a marker, so nothing is withheld |
| `LineMarker` | 3 | 10 | `lineMarker` → both |
| `Smooth` | 3, **straight** | none | `smooth` → line only, and each series' own `c:smooth` 0 keeps it straight |
| `SmoothMarker` | 3, straight | 10 | `smoothMarker` → line and markers (ECMA-376 §21.2.3.40 states the markers; OPEN-39(b)), straight for the same reason |

The `Smooth` and `SmoothMarker` polylines are the `Line` sheet's vertex for vertex: **the curve is the
series' own `c:smooth`**, not the style's, and desktop Excel draws these sheets with straight segments
too. The curve itself is in `CHT/line-markers-gaps` and `CHT/smooth-curves`.

**`none` is the row to read twice.** §3.5 puts it beside `marker` under "markers only". ECMA-376 Part 1
§21.2.3.40 defines it as "the points on the scatter chart shall not be connected with straight lines
and markers shall not be drawn". The section is the requirement and is what is drawn; the
disagreement is FS-05 OPEN-39(a), and the one measurement available cannot settle it, because
**desktop Excel refuses the workbook** — see the verdicts below.

### §8 — the markers

Every marker is centred on its point. A filled shape is a `fillPath` in the series colour and an edge of
the same colour; a stroked one is a `strokePath`. Edge and pen are the theme's first line width, 0.5 pt,
and a marker with no `c:size` is 1 pt and eight times that, **5 pt**.

- `Marker`: `alpha`'s **diamond at `c:size` 9**. `beta` states **no `c:marker`**, so §3.5's "symbol is
  `auto`/absent" takes §8's cycle at series index 1 — a **square**, at the default 5 (FS-05 OPEN-39(e)).
- `None`: `alpha`'s circle at the default 5, four Béziers at `k = 0.5523`; `beta`'s **plus at
  `c:size` 7**, two stroked lines spanning 7 × 7.
- `LineMarker`: `alpha`'s **triangle**, equilateral at side 5 — height `5·√3/2 = 4.3301` — its box
  centred on the point (OPEN-39(o)). Its `c:dPt` at `idx` 2 states `circle` and `c:size` 8 and no paint,
  so that one point is an 8 pt circle in the series colour — a point's own marker overriding the series'
  field by field. `beta`'s **`picture`** is a name §8 does not list: a **circle**, and **W4014** naming it.
- `SmoothMarker`: `alpha`'s **x** — two crossed strokes — and `beta`'s **star**, the x plus a vertical.
- `TextX`: `alpha`'s **dot**, a bar `0.5 × 5 = 2.5` long and `0.19 × 5 = 0.95` tall; `beta`'s
  `c:marker` states a size and no symbol, so §8's cycle at index 1 — a square — at **6**.
- `Dates`: `alpha`'s square at 7, `beta`'s diamond at 5.

### The ordinal fallback — `TextX`

`alpha`'s `c:xVal` is a **string** cache (`a` … `e`) and `beta` has **no `c:xVal`** at all, so both
take §3.5's ordinals: point `idx` is placed at x = `idx + 1`, and **W4009** is raised once per series
— twice. The horizontal scale is §5's over the ordinals, 1 … 6 (beta's `idx` 5 is 6), so 0 … 8 at 2 as
on the style sheets.

`gamma`'s `c:yVal` carries a `c:f` and no cache: §2's no-data series, **W4001**. It keeps its legend
entry — a line sample and §8's cycle at index 2, a triangle, in accent3 — and plots nothing.

### §5's number formats — `Dates`

The x cache carries `c:formatCode` `d-mmm` and the axis `c:numFmt formatCode="d-mmm"
sourceLinked="1"`, so §5's `sourceLinked` arm takes the cache's code (FS-05 OPEN-39(q)) and FS-02
formats each tick with it — on the **1904** date system, because the workbook says so. The data
2 … 22 (beta's `idx` 3, 16, is not plotted) runs 0 … 25 at 5 — `rough = 2.31`, `u = 5`:

| tick | serial | label |
|---:|---:|---|
| 0 | 0 | `1-Jan` |
| 1 | 5 | `6-Jan` |
| 2 | 10 | `11-Jan` |
| 3 | 15 | `16-Jan` |
| 4 | 20 | `21-Jan` |
| 5 | 25 | `26-Jan` |

On the 1900 system the same ticks would read `0-Jan` — FS-02 §10.1 rule 2's fictitious 1900-01-00 —
then `5-Jan`, `10-Jan`, …, so the labels are what says the workbook's epoch reached the chart. The
vertical axis's title is drawn turned, as an outline, with **W4022** (§10).

### §9 — the legends

At `r`, one column, centred between the title and the chart area's bottom edge, each sample the series'
own look: its 19.20 pt line where the style draws one, and its marker, centred on the sample, where the
style draws markers (OPEN-39(d)). A sample's marker is at most 6 pt, so `Marker`'s 9 pt diamond is drawn
smaller there.

## Expected report

`input.xlsx`, converted: **W4014** once (`LineMarker 1`, `'picture'`), **W4009** twice and **W4001** once
(`TextX 1`), and **W4022** once (`Dates 1`) — beside the face substitution's W5002. `features[]`
carries `F-CHT-markers` `approximated` (W4014), `F-CHT-scatter` `approximated` (W4009's coercion) and
`F-CHT-series-colors` `approximated` (W4001); everything else is `rendered`, which FS-09 §6 keeps out of a
convert report. Nothing is `unsupported`, so the run ends at FS-09 §4's `warnings`, exit 1.

`none.xlsx`, converted: no W40xx code and no `F-CHT-*` row — everything it carries is drawn — exit 0.

## Provenance

Hand-authored OPC packages, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.ScatterStyles.cs` and `ChartFixtures.ScatterChartMarkup.cs`
over the shared builder in `ChartFixtures.RenderPackages.cs` — the same `ZipBuilder`, fixed entry order
and 1980-01-01 timestamps as every other generated fixture, a complete theme and a minimal style table
as the other render fixtures carry, and every chart element in its `CT_*` sequence order.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds both workbooks to
the generator. The goldens are `expected.ir.json` (`input.xlsx`) and `none.expected.ir.json`.

### Desktop Excel verdicts

`spec/excel-verdicts.json` carries both rows, probed at Excel 16.0.20430:

| workbook | verdict | why |
|---|---|---|
| `input.xlsx` | `opens` | seven ordinary scatter charts; nothing in it is meant to be refused |
| `none.xlsx` | `refuses-by-design` | `<c:scatterStyle val="none"/>` — Excel refuses the workbook |

**The refusal is measured, and it was found rather than designed.** The first draft held all eight
sheets in one workbook, and the ledger probe reported it refused. Swapping one chart part at a time for
a known-good one reproduced the refusal with the `None` chart alone, and the same part with `marker` in
place of `none` opens — so the token itself is what Excel declines, although ECMA-376 enumerates it.
That is evidence for FS-05 OPEN-39(a) — no Excel output shows what `none` draws — and the reason the
style has a workbook of its own: an Excel that opened `none.xlsx` would mean the token had stopped
being refused.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.Scatter.cs`, every row read off a whole conversion:

- `F1_every_point_sits_at_its_x_and_its_y_on_the_two_value_scales` — both series, marker by marker.
- `F2_both_axes_take_section_5s_forced_zero` — 0 … 8 across and 0 … 7 up, on every style sheet.
- `F3_the_style_matrix` and `F3_the_none_style_draws_markers_and_no_line_as_section_3_5_reads`.
- `F4_a_smooth_style_over_series_that_state_c_smooth_0_draws_straight_segments`.
- `F5_string_and_missing_x_take_the_ordinals_with_W4009_each`.
- `F6_the_points_are_joined_in_idx_order_not_x_order`.
- `F7_every_marker_is_section_8s_construction`.
- `A_blank_point_breaks_the_line_under_section_6s_gap`, `S3_a_scatter_legend_sample_is_a_line_with_the_series_marker_on_it`,
  `S7_a_series_with_no_y_cache_keeps_its_legend_entry_and_plots_nothing`,
  `A_date_valued_x_axis_is_labelled_through_FS_02_on_the_1904_date_system`.
- `The_committed_golden_is_the_canonical_IR_of_the_conversion` and `S8_two_runs_of_one_workbook_produce_identical_IR`
  over `input.xlsx`; `The_none_workbook_matches_its_golden_and_is_deterministic` over `none.xlsx`.

## Both verbs

`rendlio sheets diagnose` over `input.xlsx` answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5's "A chart a conversion
draws"). A diagnose runs no LAYOUT, so it offers the seven chart parts to no renderer and each keeps
FS-05 §12's sentence: **W4021** seven times, and every construct §12's table keys on `unsupported` —
`F-CHT-scatter`, `F-CHT-axis-value`, `F-CHT-axis-numfmt`, `F-CHT-gridlines`, `F-CHT-legend`,
`F-CHT-markers`, `F-CHT-series-colors`, `F-CHT-smooth` and `F-CHT-title` — with a detail naming the
verb. That is FS-05 Open 32 (l)'s documented fallback.
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

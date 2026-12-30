# CHT/legend-positions

**Exercises:** FS-05 **§4 step 3**'s legend reserve and **§9**'s two layouts at every `c:legendPos` —
`r`, `l`, `t`, `b`, `tr` — then `c:overlay val="1"`, entry names too wide for a side legend's column, and
more entries than that column holds (**W4012**). Six of the eight charts plot one data set, so between
them only the legend moves.

**Registered under:** `F-CHT-legend` — the id every chart here is about — and the drawn
`F-CHT-column-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`, `F-CHT-gridlines`, `F-CHT-title`
and `F-CHT-series-colors`.

## Intent

**Only the legend moves.** The rules are §9's; the coordinates are the golden's. Long names wrap and are
never shortened: Excel draws no ellipsis (§9).

### The workbook

Five sheets. `Sides`, `Rows` and `Corner` share one grid — a header row and four regions, `North` …
`West` — over three series, **`Alpha`** (30, 45, 25, 50), **`Beta`** (40, 20, 35, 30) and **`Gamma`**
(15, 30, 45, 40), and carry two charts each, anchored at rows 7 and 24 (0-based 6 and 23): frames
**(50.4, 144) → (338.4, 384)** and **(50.4, 399) → (338.4, 639)**. `Long` carries the same values under
names too wide for the reserve, in one chart at row 7. `Overflow` carries sixteen series,
`Store number 01` … `Store number 16`, series `s` holding `10 + 3s + 5c` in category `c` — its grid runs
the other way, a row per series, so that seventeen columns do not carry it onto a second page across —
and one chart at row 19: **(50.4, 324) → (338.4, 564)**.

### The chart parts

Each a `c:barChart`, `barDir="col"`, `grouping="clustered"`, `c:gapWidth val="150"`, one `c:ser` per
series with a cached name, a one-run `c:title` naming the case, a `c:catAx` at `b`, a `c:valAx` at `l`
with `c:majorGridlines`, and a `c:legend`:

| chart | title | `c:legendPos` | `c:overlay` |
|---|---|---|---|
| `Sides 1` | `legend r` | `r` | 0 |
| `Sides 2` | `legend l` | `l` | 0 |
| `Rows 1` | `legend t` | `t` | 0 |
| `Rows 2` | `legend b` | `b` | 0 |
| `Corner 1` | `legend tr` | `tr` | 0 |
| `Corner 2` | `legend r, overlay` | `r` | **1** |
| `Long 1` | `long names` | `r` | 0 |
| `Overflow 1` | `sixteen entries` | `r` | 0 |

No legend `c:txPr`, so every entry is §7's 10 pt; no `c:spPr` anywhere, so every sample is §7's cycle.

## What FS-05 says the output is

### What every chart shares

§5 over the shared data's 15 … 50: step 3 → 0, step 4 → 52.5, `u = 10`, **0 … 60** at `d = 6`; over
`Overflow`'s 10 … 70: → 73.5, `u = 10`, **0 … 80**.

§9's sizes at 10 pt text (§4.9): a square sample of **5.5 pt**, **2.5 pt** to the text, a row pitch of
**18.077 pt**, and between the three entries of a row **(0.2019·Σ + 3.5·3 + 3.2) / 4 pt**, Σ the width of
the three.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

| chart | left | top | right | bottom |
|---|---|---|---|---|
| `Sides 1` (`r`) | 25.9 | 40.8 | 65.9 | 25.1 |
| `Sides 2` (`l`) | 80.8 | 40.8 | 11.0 | 25.1 |
| `Rows 1` (`t`) | 25.9 | 64.9 | 11.0 | 25.1 |
| `Rows 2` (`b`) | 25.9 | 40.8 | 11.0 | 49.1 |
| `Corner 1` (`tr`) | 25.9 | 95.1 | 65.9 | 31.1 |
| `Corner 2` (overlay) | 25.9 | 40.8 | 11.0 | 25.1 |
| `Long 1` | 25.9 | 40.8 | 113.9 | 25.1 |
| `Overflow 1` | 25.9 | 40.8 | 102.5 | 25.1 |

`Long 1`'s right margin is the engine's own number. A legend whose names wrap is as wide as its widest
line (§9), and Excel's frame, a little wider than this one, breaks one name elsewhere: it keeps 124.2 of
312.5 pt, and so does the engine at that width, to a point and a half.

### `r` — `Sides 1`

One column on the right. Its widest text, `Gamma`, ends **10.1 pt** inside the chart area's right edge, and
the plot gives way by the widest entry and 15.1 pt. The column is centred between the title's band and
the chart area's bottom edge: the first sample is at **(288.4348, 258.0221)**.

### `l` — `Sides 2`

The same column on the left, its samples starting **11 pt** inside the chart area's edge, at x **61.4**, and
the plot moved right by the same reserve.

### `t` and `b` — `Rows 1` and `Rows 2`

One row, left to right, centred on the chart: the first sample is at x **139.186** in both. At `t` the
row stands under the title, at y **185.9468**, and the plot starts below it. At `b` it ends 6.05 pt above
the chart area's bottom edge, at y **621.1615**, under the category labels.

### `tr` — `Corner 1`

The column of `r`, starting right under the title: the first sample is at **(288.4348, 185.9468)**. The
plot gives way in **height as well as in width**, as Excel's does.

### overlay — `Corner 2`

`c:overlay val="1"` → no reserve; drawn last over the plot. The plot takes the whole width, and the legend
is placed exactly where `r` would place it, over the bars. It is painted after everything else in the
frame: the last op of the chart is `Gamma`'s text.

### Long names — `Long 1`

A side legend's text may be **0.2935** of the chart area's width, 84.5 pt here, and a wider name wraps at
its break opportunities (§9):

| entry | lines |
|---|---|
| `Northern region, all channels` | `Northern region, all` / `channels` |
| `Southern region, retail only` | `Southern region,` / `retail only` |
| `Eastern region, online and retail` | `Eastern region,` / `online and retail` |

Every entry takes the height of the tallest, two lines, and each sample stands beside its entry's
**first** line.
Nothing is shortened and no `…` is drawn. The occurrence is `F-CHT-legend` `approximated`, because where
exactly Excel breaks such a line is not settled (**Open 40**(b)).

### Too many entries — `Overflow 1`

Sixteen entries in one column, and Excel opens no second one beside a plot (§9). So:

- **ten entries are drawn** — `Store number 01` … `Store number 10`, top to bottom, as many as desktop Excel
  draws in the same frame (§9);
- **six are clipped**, and the occurrence is **W4012**, `Legend entries clipped after 10`, with
  `F-CHT-legend` `approximated`.

The ten samples are §7's colours for sixteen series: the accents one step dark — `385EA1`, `C36728`, `888888`,
`D29E00`, `4B7FAF`, `5C8E3A` — then the accents themselves. All sixteen series are plotted, the last four one step
light: a clipped entry is the legend's loss, not the plot's.

## Expected report

One **`info` W4012**, `Legend entries clipped after 11`, located on `Overflow!A19!Overflow 1`, and one
`features[]` entry: **`F-CHT-legend` `approximated`**, **count 2**, located on `Long!A7!Long 1` and
`Overflow!A19!Overflow 1`. One entry, not two: the report aggregates by `(id, status)` and keeps the first
detail recorded (FS-09 §6), so the entry carries the wrap's detail for both — the several-rules-one-pair
question FS-09 **OPEN-7** records. Everything else is `rendered` and absent from a `convert` report. The
run also carries the font front's W5002; its terminal condition is FS-09 §4's `warnings`, **exit 1**.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.LegendPositions.cs` over the cross-family markup in
`ChartFixtures.CrossFamilyMarkup.cs` — whose `CrossSeriesByRow` quotes `Overflow`'s row-per-series grid —
and the shared builder in `ChartFixtures.RenderPackages.cs`.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the committed bytes
to the generator: stored entries, fixed order, 1980-01-01 timestamps. The theme and style parts are the
render fixtures' (`STY/theme-sysclr-no-lastclr`'s shape, `spec/fixtures/README.md` §3), and every
chart element is written in its `CT_*` sequence order — `CT_Legend`'s `c:legendPos`, `c:overlay`,
`c:txPr` among them.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in it is meant to be refused — eight ordinary clustered column
charts with ordinary legends.

## Assertions

`tests/Rendlio.Charts.Tests/ChartSharedAssertionTests.cs` holds all eight charts to §11's S1–S8 —
S3 is each legend's side, entry order, text and sample colours (`ChartFixtureCharts.LegendPositions`).
`tests/Rendlio.Charts.Tests/ChartCrossFamilyFixtureTests.cs`:

- `Each_position_puts_its_first_sample_on_its_own_side` — six rows, the first sample's x and y above.
- `An_overlaid_legend_takes_no_reserve_and_is_painted_over_the_plot`.
- `A_name_wider_than_the_reserve_wraps_and_draws_no_ellipsis` — the six lines, no `…` anywhere, and
  the one `F-CHT-legend` entry at both frames.
- `Sixteen_entries_in_a_column_that_holds_ten_clip_after_ten`.

`ChartRenderFixtureTests` holds the golden.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT,
so it offers none of the eight chart parts to a renderer and each keeps FS-05 §12's sentence:
**W4021**, and every construct §12's table keys on reported `unsupported`, eight times —
`F-CHT-axis-category`, `F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-gridlines`,
`F-CHT-legend`, `F-CHT-series-colors` and `F-CHT-title` — with a detail that names the verb rather
than implying a render. W4012 is a conversion's alone: it is raised by the legend the renderer packs,
which a diagnose never reaches. That is FS-05 Open 32 (l)'s documented fallback for a verb that runs no
LAYOUT, and it is why FS-09 §4 makes a diagnose's exit 2 a statement about the file and not a forecast
of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

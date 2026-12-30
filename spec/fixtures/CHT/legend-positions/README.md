# CHT/legend-positions

**Exercises:** FS-05 **§4 step 3**'s legend reserve and **§9**'s two layouts at every `c:legendPos` —
`r`, `l`, `t`, `b`, `tr` — then `c:overlay val="1"`, entry names too wide for the 0.30 cap, and more
entries than one column holds (**W4012**). Six of the eight charts plot one data set, so between them
only the legend moves.

**Registered under:** `F-CHT-legend` — the id every chart here is about — and the drawn
`F-CHT-column-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`, `F-CHT-gridlines`, `F-CHT-title`
and `F-CHT-series-colors`.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden** — the rule `CHT/column-clustered-basic` set for the render fixtures. Where §4 and §9 state
a width and not a position, the reading `OPEN-32`(r) records is applied and named.

**What this fixture does not draw: an ellipsis.** The task that commissioned it asked for long names to
be shortened with one. §9, as RE-1240 measured it, says the opposite — "an entry too wide for the
reserve **wraps onto further lines rather than being truncated** (measured: a 39-character name … no
ellipsis is drawn)" — and FS-05 at this head is the requirement, so the long-name chart pins the wrap.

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

No legend `c:txPr`, so every entry is §7's 9 pt sRGB(89,89,89); no `c:spPr` anywhere, so every sample
is §7's cycle.

## What FS-05 says the output is

### What every chart shares

Inner rect `(56.4, 150) 276 × 228` (255 pt lower for the second frame, 180 for `Overflow`); step 2's
title band `1.2 × 14 + 6 = 22.8`, so the band the legend and the plot divide is
**(56.4, 172.8) 276 × 205.2**. §5 over the shared data's 15 … 50: step 3 → 0, step 4 → 52.5, `u = 10`,
**0 … 60** at `d = 6`; over `Overflow`'s 10 … 70: → 73.5, `u = 10`, **0 … 80**. The value labels' widest
is `10` at 9.1230, so the left band is **13.373**; the bottom band is `1.2 × 9 + 4.25 =` **15.05**.

§9's metrics, all at 9 pt: a **4.94** pt square sample, **2.15** pt to the text, a row pitch of
**16.875** pt, **2.87** pt between entries in a row, and the box **10 pt** from the chart-area edge it
stands against — 4 pt inside the inner rect, which step 1 put 6 pt in. The names' advances in the
bundled Carlito, kerning applied: `Alpha` **21.0410**, `Beta` **16.5410**, `Gamma` **28.6787**.

### `r` — `Sides 1`

Step 3: `min(maxEntryWidth + 8, 0.30 × inner.width)`. The widest entry is `Gamma`,
`4.94 + 2.15 + 28.6787 = 35.7687`, so the reserve is `min(43.7687, 82.8) =` **43.7687**. The box stands
4 pt into it — its left edge at `332.4 − 43.7687 + 4 =` **292.6313** — and `Gamma`'s text ends 10 pt from
the chart area's right edge, at 328.4. Three entries are `3 × 16.875 = 50.625` pt tall, centred in the
band (`OPEN-32`(h)): top `172.8 + (205.2 − 50.625)/2 = 250.0875`, and each 4.94 pt square centred on its
row, at **y = 256.055, 272.93, 289.805**. So

    rect_plot = (69.773, 172.8) 218.8582 × 190.15       276 − 43.7687 − 13.373 = 218.8582

### `l` — `Sides 2`

The same reserve on the left: the box's left edge 4 pt inside the inner rect, **60.4**, the samples at
**y = 511.055, 527.93, 544.805** on the lower frame, and the plot moved right by the reserve:
`56.4 + 43.7687 + 13.373 =` **113.5418**, the same 218.8582 wide.

### `t` and `b` — `Rows 1` and `Rows 2`

One row, left to right with 2.87 pt between entries: the entries are 28.1310, 23.6310 and 35.7687 wide,
so the samples start at **x = 56.4, 87.401, 113.902** — `56.4 + 28.131 + 2.87`, and again. The row is
16.875 pt tall, and step 3 reserves `min(16.875 + 4, 0.30 × 205.2 = 61.56) =` **20.875**. At `t` the row
stands 4 pt below the band's top (`OPEN-32`(r)), so its samples are at **y = 182.7675** and the plot
starts below the reserve:

    rect_plot = (69.773, 193.675) 262.627 × 169.275      205.2 − 20.875 − 15.05 = 169.275

At `b` the row's bottom edge stands 4 pt above the band's, `633 − 4 − 16.875 = 612.125`, its samples at
**y = 618.0925**, and the plot is the band's top 169.275 pt: **(69.773, 427.8) 262.627 × 169.275**. §9
states no centring for a row, so it starts at the inner rect's left edge.

### `tr` — `Corner 1`

"Same reserve as `r`, legend box anchored to the top of the band": the plot is `Sides 1`'s, and the box's
top is the band's, 172.8, so the samples are at **y = 178.7675, 195.6425, 212.5175**, x 292.6313.

### overlay — `Corner 2`

`c:overlay val="1"` → "no reserve; drawn last over the plot". The plot takes the band's whole width,
**(69.773, 427.8) 262.627 × 190.15**, and the legend is placed exactly where `r` would place it —
samples at x **292.6313**, y 511.055, 527.93, 544.805 — over the bars, and painted after everything else
in the frame: the last op of the chart is `Gamma`'s text.

### Long names — `Long 1`

The widest name, `Eastern region, online and retail`, is **116.2705** pt — wider than the whole cap. An
entry's text may take `0.30 × 276 − 8 − 7.09 = 67.71` pt, and §9 **wraps** every name to it at its break
opportunities (FS-03 §8.5's fill):

| entry | lines | widest line |
|---|---|---|
| `Northern region, all channels` | `Northern region,` / `all channels` | 61.3345 |
| `Southern region, retail only` | `Southern region,` / `retail only` | 61.2510 |
| `Eastern region, online and retail` | `Eastern region,` / `online and retail` | 59.4448 |

`Northern region, all` would be 71.811 and `Eastern region, online` 79.6377 — both past 67.71, which is
where each line breaks. The column is `min(4.94 + 2.15 + 61.3345 + 8, 82.8) =` **76.4245**, each entry
two pitches tall (`OPEN-32`(r)'s "one pitch per line"), the box `6 × 16.875 = 101.25` pt centred in the
band, and each sample beside its entry's **first** line: x **259.9755**, y **230.7425, 264.4925,
298.2425**. The plot narrows to make room — `276 − 76.4245 − 13.373 =` **186.2025**. Nothing is
shortened and no `…` is drawn; the deviation reported is the wrap, `F-CHT-legend` `approximated`.

### Too many entries — `Overflow 1`

Sixteen entries, each `4.94 + 2.15 + 61.4883 = 68.5783` wide, so one column is **76.5783** and the
cap's 82.8 holds `floor(82.8 / 76.5783) = 1` of them. A column is the band's 205.2 pt tall: twelve rows
are `12 × 16.875 = 202.5`, thirteen would be 219.375. So:

- **twelve entries are drawn** — `Store number 01` … `Store number 12`, top to bottom;
- **four are clipped**, and the occurrence is **W4012**, `Legend entries clipped after 12`, with
  `F-CHT-legend` `approximated`;
- the reserve is the one column that holds them, **76.5783**, not the cap: the box stands at
  `332.4 − 76.5783 + 4 =` **259.8217**, its twelve rows `202.5` pt tall centred in the band, the first
  sample at y **360.1175**, and the plot is **(69.773, 352.8) 186.0487 × 190.15**.

The twelve samples are §7's cycle: the six accents, then the six darker variants (`L × 0.60`) —
`264478`, `9E480E`, `636363`, `997300`, `255E91`, `43682B`, derived in `CHT/series-color-cycle`'s README.
All sixteen series are plotted, the last four in the lighter variants `698ED0`, `F1975A`, `B7B7B7` and
`FFCD33`: a clipped entry is the legend's loss, not the plot's.

## Expected report

One **`info` W4012**, `Legend entries clipped after 12`, located on `Overflow!A19!Overflow 1`, and one
`features[]` entry: **`F-CHT-legend` `approximated`**, **count 2**, located on `Long!A7!Long 1` and
`Overflow!A19!Overflow 1`. One entry, not two: the report aggregates by `(id, status)` and keeps the first
detail recorded (FS-09 §6), so the entry carries the wrap's detail for both — the several-rules-one-pair
question FS-09 **OPEN-7** records. Everything else is `rendered` and absent from a `convert` report. The
run also carries the font front's W5002 and, unlicensed, W9001; its terminal condition is FS-09 §4's
`warnings`, **exit 1**.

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

- `Each_position_puts_its_first_sample_where_the_README_derives_it` — six rows, the first sample's
  x and y above.
- `An_overlaid_legend_takes_no_reserve_and_is_painted_over_the_plot`.
- `A_name_wider_than_the_reserve_wraps_and_draws_no_ellipsis` — the six lines, no `…` anywhere, and
  the one `F-CHT-legend` entry at both frames.
- `Sixteen_entries_in_a_column_that_holds_twelve_clip_after_twelve_and_reserve_one_column`.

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

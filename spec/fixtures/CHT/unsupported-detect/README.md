# CHT/unsupported-detect

**Exercises:** what a **conversion** reports for the chart constructs this milestone does not draw —
the render-time statuses `CHT/detect-families` cannot show, because that package is FS-05 §12's
detection read, where every construct of every part is `unsupported` because nothing is drawn. Here a
conversion draws what it can and reports the rest, one part per case: **§1**'s combo rule (a doughnut
beside a drawn column plot, **W4002**), a 3-D column with **no** drawable plot beside it (§12's **W4021**), and — in a
workbook of its own — a part whose root is a `cx:` dialect (§12's last row, **W4021**). Two more were here for the same
reason and are drawn now: **§3.1**'s stacked bar and **§5.1**'s second pair of axes.

**Registered under:** `F-CHT-other`, `F-CHT-stacked` and `F-CHT-secondary-axis` — the three ids this
fixture's statuses are about — and the drawn `F-CHT-column-clustered`, `F-CHT-axis-value`,
`F-CHT-axis-category`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-title` and `F-CHT-series-colors`.

## Intent

**Every status below is read off the section that states it.** The point of the fixture is the statuses, so
each case's row in the table under "Expected report" names the codes and statuses it owes and the
sentence that owes them. The coordinates are the golden's.

### The workbooks

**`input.xlsx`**, two sheets of two charts:

- **`Combo`** — a header row and four regions, `North` … `West`, over `Plan` (30, 45, 25, 50), `Actual`
  (40, 20, 35, 30) and `Share` (35, 25, 22, 18). Frames anchored at rows 7 and 24 (0-based 6 and 23):
  **(50.4, 141.12) → (362.88, 373.44)** and **(50.4, 387.96) → (362.88, 620.28)**.
- **`Families`** — a header row and four quarters, `Q1` … `Q4`, over `Units` (12, 19, 7, 15) and
  `Revenue` (1400, 2100, 800, 1750) — an order of magnitude apart, as a secondary axis's series are.
  Frames at the same two positions.

**`dialect.xlsx`**, one sheet `Dialect` over `Plan` alone, and one chart part — a separate workbook for
the reason `CHT/detect-families` gives for its own: a chart part whose root is outside ChartML is
something desktop Excel is entitled to refuse, and the four ChartML cases must not be refused with it.

### The chart parts

| frame | part | what it holds |
|---|---|---|
| `Combo 1` | `chart1.xml` | a clustered `c:barChart` (`Plan`, `Actual`) and a **`c:doughnutChart`** (`Share`) on no axes, then the `c:catAx`/`c:valAx` pair; legend `r` |
| `Combo 2` | `chart2.xml` | one `c:barChart`, **`barDir="bar"`, `grouping="stacked"`**, `c:overlap val="100"` — what Excel writes for a stacked bar (§3.1, measured) — over all three series; the `c:catAx` at `l`, the `c:valAx` at `b`; legend `r` |
| `Families 1` | `chart3.xml` | a lone **`c:bar3DChart`** (`Units`, `Revenue`) with Excel's third `c:axId` of 0, `c:view3D`, `c:floor` and both walls — **no** plot this milestone draws; legend `r` |
| `Families 2` | `chart4.xml` | a clustered `c:barChart` (`Units`) on the primary pair, and a **second `c:barChart`** (`Revenue`) on its own `c:axId` pair: a `c:valAx` at `r` with `c:crosses val="max"` and a `c:catAx` with `c:delete val="1"` — §5.1's shape, as Excel writes a series moved to a secondary axis (`CHT/secondary-axis`); legend `r` |
| `Dialect 1` | `dialect.xlsx`'s `chart1.xml` | a **`cx:chartSpace`** root in `http://schemas.microsoft.com/office/drawing/2014/chartex` — the chartEx namespace FS-05 §1 states — reached by an ordinary `chart` relationship |

Every chart has a one-run `c:title`. No `c:spPr` anywhere, so every colour is §7's cycle.

## What FS-05 says the output is

The plot's margins are stated in `ChartFixtureCharts`. They are Excel's own, but for `Combo 1`, where Excel also draws the
doughnut and makes room for it.

| chart | left | top | right | bottom |
|---|---|---|---|---|
| `Combo 1` | 25.9 | 40.8 | 59.8 | 25.1 |
| `Combo 2` | 39.6 | 40.7 | 67.3 | 25.1 |
| `Families 2` | 25.9 | 40.8 | 94.4 | 25.1 |

### `Combo 1` — §1: the column renders, the doughnut is W4002

"Every supported chart-type child of `c:plotArea` renders in document order … Unsupported children →
W4002." The column plot is drawn and the doughnut is omitted: **W4002**,
`Chart type doughnutChart not supported; plot omitted`, and `F-CHT-other` — §12's row for
`c:doughnutChart` — **`unsupported`**. The column plot's own `F-CHT-column-clustered` is `rendered`.

The legend lists the drawn plot's series, **`Plan`** and **`Actual`**, and not `Share`: §9 gives one
entry per series, and §1 omits the plot `Share` sits in — read as that plot's series having no entry
(FS-05 `OPEN-36`(e)). The axis is §5 over the drawn series' 20 … 50: **0 … 60** at 10.

### `Combo 2` — §3.1's stacked bar

The three series stand on each other on one bar a category, `Plan` at the axis, and nothing is reported.

**The value axis is §5 over what the stacks reach**: 105, 90, 82 and 98, so step 4 leaves 0 … 110.25. Step 5 gives 20, which
cuts that into six, and step 7 has room for the six in this frame: **0 … 120** at 20, as Excel prints it.

The legend lists stacked horizontal bars from the first to the last (§9): **`Plan`, `Actual`, `Share`**.

### `Families 1` — a plot area with no drawable plot keeps §12's sentence

The part's only chart-type element is a `c:bar3DChart`, which this engine does not draw. That is the case
FS-05 `OPEN-32`(l) carries, and its documented fallback is **§12's sentence, unchanged**: nothing is
painted in the frame, not the chart area's fill, not its border, not a title, the sheet beneath shows
through, and the part reports **W4021**, `Chart 'xl/charts/chart3.xml' (bar3DChart) not rendered.`, with
every construct §12's table keys on **`unsupported`** — `F-CHT-other`, `F-CHT-axis-category`,
`F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-title` and `F-CHT-series-colors` — located
on the part name, as §12's entries are (Open 14).

**Not W4002.** That code's sentence is a rendering's — "plot omitted" from a chart that is drawn — and §12
says so directly: "The family-specific codes above — W4002, W4013, W4019 — are not raised here". A
`c:bar3DChart` beside a drawn plot would be W4002's, as `Combo 1`'s doughnut is. Three axis ids do not
make this a secondary pair either: `c:bar3DChart`'s third `c:axId` of 0 has no `c:serAx` behind it, and
§12 counts axis **elements** — two here.

### `Families 2` — §5.1's second pair of axes

Two `c:barChart` elements, each on a pair of axes of its own: `Units` on the left-hand scale, and `Revenue`'s columns over them
on a scale at the right, which `c:crosses val="max"` puts there. Nothing is reported. Each axis is §5 over its own series alone:
7 … 19 gives step 4 `0.05 × 19 = 0.95` → 19.95, `rough 1.995`, `u = 2`, **0 … 20**, eleven labels; 800 … 2100 gives 2205 and
`u = 500`, **0 … 2500**. The legend holds both.

### `dialect.xlsx` — §12's last row at render time

A part whose root is outside ChartML is `F-CHT-other` "by that fact alone", and no family renders it, so
it keeps §12's sentence: **W4021**, `Chart 'xl/charts/chart1.xml' (chartSpace) not rendered.` — `{types}`
names the root the pass stopped at, the reading FS-05 **Open 26** records — and one `features[]` entry,
**`F-CHT-other` `unsupported`**. Nothing is painted in the frame: no chart-area border, no series.

## Expected report

`input.xlsx`, a conversion:

| case | codes | `features[]` |
|---|---|---|
| `Combo 1` | **W4002** `warn`, at `Combo!A7!Combo 1` | `F-CHT-other` `unsupported` |
| `Combo 2` | — | — |
| `Families 1` | **W4021** `warn`, at `xl/charts/chart3.xml` | `F-CHT-other`, `F-CHT-axis-category`, `F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-title`, `F-CHT-series-colors` — all `unsupported` |
| `Families 2` | — | — |

So `F-CHT-other` is one entry of **count 2**, located on `xl/charts/chart3.xml` and `Combo 1`. Everything
the four parts draw is `rendered` and absent from a `convert` report. The run carries the font front's
W5002; its terminal condition is FS-09 §4's **`unsupported-content`, exit 2**.

`dialect.xlsx`: **W4021** and **`F-CHT-other` `unsupported`**, located on `xl/charts/chart1.xml`, and
nothing else from FS-05 — **exit 2**.

`diagnose` over `input.xlsx` also answers exit 2 — every part keeps §12's sentence there — so the two
verbs agree on the rung and this fixture is not a row of
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs`.

## Provenance

Hand-authored OPC packages, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.UnsupportedDetect.cs` over the cross-family markup in
`ChartFixtures.CrossFamilyMarkup.cs` — `DoughnutPlot`, `Bar3DPlot` and `View3D` in `CT_DoughnutChart`'s,
`CT_Bar3DChart`'s and `CT_Chart`'s own sequences, and `CrossBarPlot` taking a second axis pair — and the
shared builder in `ChartFixtures.RenderPackages.cs`.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds both workbooks to
the generator: stored entries, fixed order, 1980-01-01 timestamps. The theme and style parts are the
render fixtures' (`spec/fixtures/README.md` §3).

### Desktop Excel verdict

`spec/excel-verdicts.json` carries a row per workbook, both probed with the probe verb on the committed
bytes at Excel 16.0.20430:

- **`input.xlsx` — `opens`.** Nothing in it is meant to be refused: a doughnut in a combo, a stacked bar,
  a 3-D column and a secondary axis are all charts Excel draws, and this engine's not drawing them is a
  rendering difference, not a loading one.
- **`dialect.xlsx` — `refuses-by-design`.** Its one chart part is a `cx:chartSpace` behind an ordinary
  `chart` relationship and a ChartML content type, which is not how a chartEx part is reached — FS-05 §1
  measured that route as its own relationship type, inside an `mc:AlternateContent` frame, and
  `CHT/chartex` carries it as Excel wrote it. Desktop Excel refuses the package, and the refusal is the
  construct the fixture is for: §12 decides `F-CHT-other` from the root alone, whatever reached it, which
  is the row this workbook exists to show at render time. `CHT/detect-families`' `dialect.xlsx` is
  refused by design for the same reason.

## Assertions

`tests/Rendlio.Charts.Tests/ChartSharedAssertionTests.cs` holds the four `input.xlsx` charts to §11's
S1–S8 — `Families 1` as a frame in which nothing is painted (`ChartFixtureCharts.UnsupportedDetect`).
`tests/Rendlio.Charts.Tests/ChartCrossFamilyFixtureTests.cs`:

- `A_doughnut_beside_a_drawn_column_plot_is_W4002_and_the_other_family`.
- `A_stacked_bar_draws_its_three_series_one_after_the_other`.
- `A_lone_three_dimensional_plot_keeps_section_12s_sentence_and_paints_nothing`.
- `A_series_on_a_second_value_axis_pair_is_drawn_on_its_own_scale`.
- `A_part_in_a_cx_dialect_keeps_section_12s_sentence_when_converted` — over `dialect.xlsx`.

`ChartRenderFixtureTests` holds the golden.

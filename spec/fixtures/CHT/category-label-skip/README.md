# CHT/category-label-skip

**Exercises:** FS-05 **§5**'s category-label skipping — `maxLabelWidth` = the widest label at the axis
font + 4 pt, `N = ceil(n × maxLabelWidth / axisLengthPt)`, labels where `i mod N == 0` — over sixty
categories whose labels do not fit their slots; and the same chart with an explicit
**`c:tickLblSkip`** and **`c:tickMarkSkip`**, which override it literally.

**Registered under:** `F-CHT-axis-category` — the id label skipping belongs to — and the drawn
`F-CHT-column-clustered`, `F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-title` and
`F-CHT-series-colors`, each `rendered`.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden** — the rule `CHT/column-clustered-basic` set for the render fixtures. `N` is the number the
fixture is for: it is derived here from one measured label width and the plot's width, and the drawn
subset is asserted against that `N` rather than against a list of labels.

### The workbook

One sheet, `Labels`: a header row (`category`, `units`) and sixty category rows, **`Category 01`** to
**`Category 60`**, the series' value in row `i` (0-based) being **`5 + (7·i mod 45)`** — every residue of
45 in a scrambled order, so neighbouring bars differ and the data spans **5 … 49**. Sixty-one grid rows
are more than a Letter page holds, so the two frames are anchored **beside** the grid rather than below
it: from column **E** (0-based 4), the first at row 2 and the second seventeen rows further down, six
default columns by sixteen default rows each. On the page that is **(242.4, 69) → (530.4, 309)** and
**(242.4, 324) → (530.4, 564)** — `50.4 + 4 × 48` and `54 + 1 × 15`. The grid runs on to a second page,
which is sheet content and not the subject; both charts are on the first.

### The chart parts

Each a `c:barChart`, `barDir="col"`, `grouping="clustered"`, `c:gapWidth val="150"`, one series
(`units`) with a cached name, a sixty-point `c:strCache` of categories and a sixty-point `c:numCache`,
a one-run `c:title`, no legend, a `c:valAx` at `l` with `c:majorGridlines`, and a `c:catAx` at `b` with
`c:majorTickMark val="out"`. The second chart's category axis also carries
**`c:tickLblSkip val="15"`** and **`c:tickMarkSkip val="6"`**; the first states neither.

## What FS-05 says the output is

### §4 steps 1–5 and §5's value axis

Inner rect `(248.4, 75) 276 × 228` (and 255 pt lower for the second chart); step 2's title band
`1.2 × 14 + 6 = 22.8`; no legend. §5 over 5 … 49: step 3 → 0, step 4 `0.05 × 49 = 2.45` → 51.45, step 5
`rough = 5.145`, `f = 5.145 > 5` → `u = 10`, step 6 → **0 … 60** at `d = 6`; labels `0` … `60`, the widest
`10` … `60` at **9.1230** pt, so the left band is `9.1230 + 4.25 = 13.373`. The bottom band is
`1.2 × 9 + 4.25 = 15.05`. So

    rect_plot = (261.773, 97.8) 262.627 × 190.15       (the second chart's at y 352.8)

### §5 — the computed skip

`n = 60` and the axis is horizontal, so `axisLengthPt` is the plot's width, **262.627**. Every label is
`Category ` plus two digits, and the bundled Carlito's digits share one advance, so they are all one
width — **43.7563** pt at §7's 9 pt, kerning and ligatures applied:

    maxLabelWidth = 43.7563 + 4                       = 47.7563
    N = ceil(60 × 47.7563 / 262.627) = ceil(10.9105)  = 11

so the labels drawn are those with `i mod 11 == 0` — `i = 0, 11, 22, 33, 44, 55`:

**`Category 01`, `Category 12`, `Category 23`, `Category 34`, `Category 45`, `Category 56`** — six of
sixty. Each is centred on its slot, `S = 262.627 / 60 = 4.3771`, at
`x = 261.773 + (i + 0.5) × 4.3771 − 43.7563 / 2`: `Category 01` starts at **242.0834**, `Category 12` at
**290.2317**, and so on at `11 × S = 48.1483` apart. Their baselines are optically centred on the line
below the tick band, `287.95 + 4.25 + 1.2 × 9 / 2 = 297.6`, which over Carlito's
`(ascent − descent) = 0.9521 − 0.2686` em is **300.6762** (FS-05 `OPEN-32`(b)).

A label is ten slots wide, so the first one reaches past the plot's left edge across the value band:
`Category 01`'s left edge, 242.0834, is 0.32 pt left of the chart area's own. §5 centres a label on its
slot and states nothing for one wider than the room beside it, and this is where that rule puts it.

### §5 — the explicit skips

`c:tickLblSkip val="15"` overrides the formula: labels at `i mod 15 == 0`, **`Category 01`,
`Category 16`, `Category 31`, `Category 46`** — four, at `15 × S = 65.6568` apart. And
`c:tickMarkSkip val="6"` puts a tick mark at every sixth slot boundary — boundaries `0, 6, …, 60`,
**eleven** marks — where the first chart, stating none, draws all **61** (§5: "tick marks at slot
boundaries (crossBetween=between)"). Each is `out`, 2.25 pt below the category axis line, which lies
along the plot's bottom edge because 0 is `axisMin`. Neither skip moves a gridline: the value axis's
gridlines are §5's, one per value tick.

The density floor `OPEN-32`(p) describes does not bite: sixty slots over 262.627 pt is 4.38 pt a slot,
far above the one point it guards.

### §3.1 — the bars

`m = 1`, `g = 1.5`: `b = S / 2.5 = 1.7508` pt, sixty bars, the bar of category `i` at
`x = 261.773 + i × S + 0.3 × S` and `v / 60 × 190.15` tall — the tallest, 49, is **155.2892** pt.

### §7

One series, no `c:spPr`: every bar is the theme's first accent, `4472C4`.

## Expected report

**No chart code**: every construct is drawn as FS-05 states it, so every occurrence is `rendered` and
FS-09 §6 keeps it out of a `convert` report — the `features[]` array carries **no `F-CHT-*` row**. The
run carries the font front's W5002 (Calibri → Carlito) and, unlicensed, W9001, neither of which is this
fixture's subject; its terminal condition is FS-09 §4's `warnings`, **exit 1**.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.CategoryLabelSkip.cs` over the cross-family markup in
`ChartFixtures.CrossFamilyMarkup.cs` and the shared builder in `ChartFixtures.RenderPackages.cs`, whose
`RenderSheet` takes this fixture's frame column and top row — the one fixture that anchors its frames
beside its grid. `FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the
committed bytes to the generator: stored entries, fixed order, 1980-01-01 timestamps. The theme and style
parts are the render fixtures' (`STY/theme-sysclr-no-lastclr`'s shape, `spec/fixtures/README.md` §3),
and every chart element is written in its `CT_*` sequence order.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in it is meant to be refused — two ordinary clustered column charts
over one ordinary grid.

## Assertions

`tests/Rendlio.Charts.Tests/ChartSharedAssertionTests.cs` holds both charts to §11's S1–S8
(`ChartFixtureCharts.CategoryLabelSkip`). `tests/Rendlio.Charts.Tests/ChartCrossFamilyFixtureTests.cs`:

- `The_computed_skip_labels_every_Nth_category_from_the_widest_label` — `N` recomputed from the drawn
  labels' own advances and the plot's width, then the drawn subset is exactly `i mod N == 0`.
- `Explicit_label_and_mark_skips_are_taken_literally` — the four labels, and the eleven tick marks at
  every sixth slot boundary.

`ChartRenderFixtureTests` holds the golden.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT,
so it offers neither chart part to a renderer and each keeps FS-05 §12's sentence: **W4021**, and every
construct §12's table keys on reported `unsupported`, twice — `F-CHT-axis-category`,
`F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-gridlines`, `F-CHT-series-colors` and
`F-CHT-title` — with a detail that names the verb rather than implying a render. That is FS-05
Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a
diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

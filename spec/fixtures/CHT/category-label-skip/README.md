# CHT/category-label-skip

**Exercises:** FS-05 **§5**'s rule for category labels too wide for their slot — they are not thinned
while they can wrap or turn, and turned ones are drawn every n-th — over sixty categories; and the same
chart with an explicit **`c:tickLblSkip`** and **`c:tickMarkSkip`**, which are taken literally.

**Registered under:** `F-CHT-axis-category` — the id label skipping belongs to — and the drawn
`F-CHT-column-clustered`, `F-CHT-axis-value`, `F-CHT-gridlines`, `F-CHT-title` and
`F-CHT-series-colors`, each `rendered`.

## Intent

**The two charts hold the same sixty labels and differ only in what the file says about them.** The first
says nothing, so §5 decides; the second states both skips. The rule is worked out below; the coordinates
are the golden's.

### The workbook

One sheet, `Labels`: a header row (`category`, `units`) and sixty category rows, **`Category 01`** to
**`Category 60`**, the series' value in row `i` (0-based) being **`5 + (7·i mod 45)`** — every residue of
45 in a scrambled order, so neighbouring bars differ and the data spans **5 … 49**. Sixty-one grid rows
are more than a Letter page holds, so the two frames are anchored **beside** the grid rather than below
it: from column **E** (0-based 4), the first at row 2 and the second seventeen rows further down, six
default columns by sixteen default rows each. On the page that is **(258.72, 68.52) → (571.2, 300.84)** and
**(258.72, 315.36) → (571.2, 547.68)** — `50.4 + 4 × 52.08` and `54 + 1 × 14.52`. Nine columns fit across a
Letter page and the frames end with the tenth, so each chart is cut at the page's edge and goes on on another
page, beside column K, at whose left edge both frames end (FS-03 §4.2); the grid runs on below. What is asserted is read off the first page, whose ops hold both charts whole.

### The chart parts

Each a `c:barChart`, `barDir="col"`, `grouping="clustered"`, `c:gapWidth val="150"`, one series
(`units`) with a cached name, a sixty-point `c:strCache` of categories and a sixty-point `c:numCache`,
a one-run `c:title`, no legend, a `c:valAx` at `l` with `c:majorGridlines`, and a `c:catAx` at `b` with
`c:majorTickMark val="out"`. The second chart's category axis also carries
**`c:tickLblSkip val="15"`** and **`c:tickMarkSkip val="6"`**; the first states neither.

## What FS-05 says the output is

### §4 steps 1–5 and §5's value axis

§5 over 5 … 49: step 3 → 0, step 4 `0.05 × 49 = 2.45` → 51.45, step 5 `rough = 5.145`,
`f = 5.145 > 5` → `u = 10`, step 6 → **0 … 60** at `d = 6`; labels `0` … `60`.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

| chart | left | top | right | bottom | `rect_plot` |
|---|---|---|---|---|---|
| `Labels 1` | 25.9 | 40.8 | 11.0 | 61.7 | (284.6567, 109.3182) 275.5433 × 130.0536 |
| `Labels 2` | 32.9 | 40.8 | 32.9 | 25.1 | (291.7329, 356.1582) 246.4542 × 166.4647 |

The first chart's bottom band holds upright labels. The second's labels are level and far wider than a
slot, and the plot gives way for them on both sides, as Excel's does.

### §5 — the computed skip

A slot is `275.5433 / 60 =` **4.5924** pt. A label, `Category ` and two digits, is 48.6 pt wide at 10 pt, and
its longest word is wider than a slot too. So neither a level label nor a wrapped one fits, and the
labels turn. A line of the text is 12.2 pt high. Three slots, 13.8 pt, are the fewest that hold one, and
they do not hold √2 of it, so the labels stand **upright** (−90°) and **every third** is drawn:
`Category 01`, `Category 04`, … `Category 58`, **twenty** of sixty. Each ends at its tick.

They are drawn as outlines, which **W4022** says once for the chart (§10). `F-CHT-axis-category` stays
`rendered`: this is how Excel draws them.

### §5 — the explicit skips

`c:tickLblSkip val="15"` overrides the rule: labels at `i mod 15 == 0`, **`Category 01`,
`Category 16`, `Category 31`, `Category 46`** — four, level, each centred on its slot. And
`c:tickMarkSkip val="6"` puts a tick mark at every sixth slot boundary — boundaries `0, 6, …, 60`,
**eleven** marks — where the first chart, stating none, draws all **61** (§5: "tick marks at slot
boundaries (crossBetween=between)"). Each is `out`, 3.15 pt below the category axis line, which lies
along the plot's bottom edge because 0 is `axisMin`. Neither skip moves a gridline: the value axis's
gridlines are §5's, one per value tick.

The density floor `OPEN-32`(p) describes does not bite: a slot is far wider than the one point it guards.

### §3.1 — the bars

`m = 1`, `g = 1.5`: `b = S / 2.5`, sixty bars, the bar of category `i` centred in its slot and `v / 60` of
the plot high.

### §7

One series, no `c:spPr`: every bar is the theme's first accent, `4472C4`.

## Expected report

**One chart code**, the `info` **W4022** on the first chart's frame (`Labels!E2!Labels 1`). Every
construct is drawn as FS-05 states it, so every occurrence is `rendered` and FS-09 §6 keeps it out of a
`convert` report — the `features[]` array carries **no `F-CHT-*` row**. The run also carries the font
front's W5002, which is `info` too; its terminal condition is FS-09 §4's `success`, **exit 0**.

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

- `Sixty_labels_that_do_not_fit_level_are_turned_and_every_third_one_is_drawn` — twenty upright
  outlines under the plot, three slots apart, and W4022.
- `Explicit_label_and_mark_skips_are_taken_literally` — the four labels, and the eleven tick marks at
  every sixth slot boundary.

`ChartRenderFixtureTests` holds the golden.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 0**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT,
so it offers neither chart part to a renderer and each keeps FS-05 §12's sentence: **W4021**, and every
construct §12's table keys on reported `unsupported`, twice — `F-CHT-axis-category`,
`F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-gridlines`, `F-CHT-series-colors` and
`F-CHT-title` — with a detail that names the verb rather than implying a render. That is FS-05
Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a
diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

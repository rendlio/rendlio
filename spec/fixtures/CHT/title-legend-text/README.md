# CHT/title-legend-text

**Exercises:** FS-05 **§7**'s text defaults and their overrides — "overridable by `c:txPr` /
`c:title/c:tx/c:rich` run properties" — on every text a clustered column chart draws: a `c:rich` title of
two runs that differ in size, weight and colour; a `c:txPr` on each axis's labels and on the legend; a
title on both axes, the value axis's drawn turned (**§10**); and an `a:bodyPr/@rot` of −45° on the
category labels, drawn turned as well (**W4022**).

**Registered under:** `F-CHT-title` and `F-CHT-axis-category` — the two ids this fixture is about — and
`F-CHT-legend`, `F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-gridlines` and
`F-CHT-series-colors`, each `rendered`.

## Intent

**Every text here states a look of its own**, and the sizes move rectangles as well as glyphs: the category
labels' 8 pt and the legend's 11 pt decide how much of the chart their bands take (§4). The coordinates
below are the golden's.

### The workbook

One sheet, `Text`: a header row and four quarters, `Q1` … `Q4`, over **`Plan`** (120, 135, 150, 160)
and **`Actual`** (110, 140, 145, 170). One frame, anchored at row 7 (0-based 6), six default columns by
sixteen default rows: **(50.4, 141.12) → (362.88, 373.44)**.

### The chart part

A `c:barChart`, `barDir="col"`, `grouping="clustered"`, `c:gapWidth val="150"`, the two series with
cached names, no `c:spPr`, and:

| element | what it states |
|---|---|
| `c:title/c:tx/c:rich` | two `a:r`: **`Quarterly `** with `a:rPr sz="1800" b="1"` and an `a:srgbClr` **`C00000`**; **`results`** with `sz="1200" b="0"` and **`2E75B6`** |
| `c:valAx` | `c:majorGridlines`; a `c:title` of one run, **`units`**; a `c:txPr` whose `a:defRPr` is `sz="1000" b="1"` in **`1F4E79`** |
| `c:catAx` | a `c:title` of one run, **`quarter`**; a `c:txPr` with `a:bodyPr rot="-2700000"` (−45°) and an `a:defRPr` of `sz="800"` in **`7F6000`** |
| `c:legend` | `c:legendPos val="r"`, and a `c:txPr` of `sz="1100" i="1"` in **`375623`** |

The chart space carries no `c:txPr` of its own, and neither axis title states any properties. Their runs'
paragraphs state no `a:defRPr` either, which leaves both titles on DrawingML's own defaults: 18 pt,
regular, Arial, in black (§7).

## What FS-05 says the output is

### §4 step 2 — the title

Each run keeps its own properties. The two are one line, centred on the chart area: `Quarterly ` at 18 pt
bold in `C00000`, its trailing space included, then `results` at 12 pt regular in `2E75B6`. The line is as
tall as its tallest run, and both runs sit on one baseline, **165.3538**. Both are Arial, for the reason
the axis titles are.

### §4 step 3 and §9 — the legend at 11 pt italic

The legend's `c:txPr` is the nearest text properties for its entries and is read whole, and §9's sizes
follow it: a sample of `0.55 × 11 =` **6.05 pt**, rows one line of the 11 pt text and 5.87 pt apart. The
text is 11 pt italic in `375623`, `Actual` ending 10.1 pt inside the chart area's right edge.

### §4 step 4 — the axis bands at their own sizes

Each axis's labels are drawn in that axis's own `c:txPr`, and step 4 measures each band at the labels it
carries.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

Here they are **60.7** left, **40.8** top, **63.5** right and **54.9** bottom, so

    rect_plot = (111.1533, 181.9182) 188.2653 × 136.5749

The left band holds the turned title and the value labels, the bottom one the slanted category labels and
`quarter` under them.

§5 over 110 … 170: step 3 → 0, step 4 `0.05 × 170 = 8.5` → 178.5, `rough 17.85`, `f = 1.785` → `u = 20`,
**0 … 180** at `d = 9`. The labels `0`, `20`, … `180` are drawn at 10 pt bold in `1F4E79`, right-aligned
9.3 pt left of the axis (§4.9).

### §10 — the value-axis title, turned

`units` is one **outline**: its glyphs' own contours, turned a quarter, left of the value labels and taller
than it is wide. It cannot be selected or searched, which **W4022** says once for the chart.
`F-CHT-title` stays `rendered`: Excel draws the title turned too.

### §10 — the category labels, slanted

`a:bodyPr rot="-2700000"` asks for labels at −45°, and a stated turn is drawn as stated (§5). `Q1` … `Q4`
are four outlines at 8 pt in `7F6000`, each ending at its slot's centre, below the axis. The same W4022
covers them, and `F-CHT-axis-category` stays `rendered`.

The category-axis title `quarter` is level: 18 pt, centred under the plot, below the labels.

### §3.1 and §7 — the bars

`m = 2`, `g = 1.5`, `o = 0`: `b = S / 3.5 =` **13.4475**; `Plan` in accent 1 `4472C4` and `Actual` in accent
2 `ED7D31`, four bars each.

### What this fixture caught

A renderer that draws the title's runs as one string, takes an axis's label text from the chart-level
properties, or leaves `a:bodyPr/@rot` unread fails here.

## Expected report

**One `info` W4022**, `Turned chart text drawn as outlines; it cannot be selected or searched`, located on
`Text!A7!Text 1`: once for the chart, although five texts are turned. Every construct is `rendered` and
absent from a `convert` report, so `features[]` carries no `F-CHT-*` row. The run also carries the font
front's W5002, which is `info` too; its terminal condition is FS-09 §4's `success`, **exit 0**.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.TitleLegendText.cs` over the cross-family markup in
`ChartFixtures.CrossFamilyMarkup.cs` — `RichTitle` for the two runs, `TextProperties` for each `c:txPr`
— and the shared builder in `ChartFixtures.RenderPackages.cs`.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the committed bytes
to the generator: stored entries, fixed order, 1980-01-01 timestamps. The theme and style parts are the
render fixtures' (`spec/fixtures/README.md` §3), and every chart element is written in its `CT_*`
sequence order — `CT_Title`'s `c:tx` then `c:overlay`, `CT_TextBody`'s `a:bodyPr`, `a:lstStyle`, `a:p`.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in it is meant to be refused — one ordinary clustered column chart
with ordinary text properties.

## Assertions

`tests/Rendlio.Charts.Tests/ChartSharedAssertionTests.cs` holds the chart to §11's S1–S8 — S2 is the
two runs' sizes, colours and shared baseline and the line's centring (`ChartFixtureCharts.TitleLegendText`).
`tests/Rendlio.Charts.Tests/ChartCrossFamilyFixtureTests.cs`:

- `Each_axis_and_the_legend_draw_in_their_own_text_properties` — the ten value labels at 10 pt bold
  `1F4E79`, the four category labels in `7F6000`, the two entries at 11 pt italic `375623`, and
  `quarter` at 18 pt.
- `A_turned_axis_title_and_slanted_category_labels_are_drawn_turned_as_outlines` — one upright outline
  left of the plot, four slanted ones under it, W4022 and no W4010.

`ChartRenderFixtureTests` holds the golden.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 0**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT,
so it offers the chart part to no renderer and the part keeps FS-05 §12's sentence: **W4021**, and every
construct §12's table keys on reported `unsupported` — `F-CHT-axis-category`, `F-CHT-axis-value`,
`F-CHT-column-clustered`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-series-colors` and `F-CHT-title`,
one each — with a detail that names the verb rather than implying a render. W4022 is a conversion's
alone: it is raised by the renderer that turns the text, which a diagnose never reaches. That is FS-05
Open 32 (l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a
diagnose's exit 2 a statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

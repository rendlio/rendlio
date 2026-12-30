# CHT/title-legend-text

**Exercises:** FS-05 **§7**'s text defaults and their overrides — "overridable by `c:txPr` /
`c:title/c:tx/c:rich` run properties" — on every text a clustered column chart draws: a `c:rich` title of
two runs that differ in size, weight and colour; a `c:txPr` on each axis's labels and on the legend; a
title on both axes, the value axis's drawn as **§10**'s upright stack (**W4010**); and an
`a:bodyPr/@rot` on the category labels, drawn horizontal (**W4010**).

**Registered under:** `F-CHT-title` and `F-CHT-axis-category` — the two ids that carry this fixture's
W4010s — and `F-CHT-legend`, `F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-gridlines` and
`F-CHT-series-colors`, each `rendered`.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden** — the rule `CHT/column-clustered-basic` set for the render fixtures. **Every override
states a size**, so each one moves a rectangle §4 computes from it and not only the glyphs: the title
band is the two-run line's height, the left band is the widest value label at the value axis's own size,
the bottom band is one category line at the category axis's, and the legend reserve is its widest entry
at the legend's. A renderer that read only the chart-level defaults would draw all of them at §7's 14 and
9 pt and put every band somewhere else — which is what this one did before RE-1163 (see §7 below).

### The workbook

One sheet, `Text`: a header row and four quarters, `Q1` … `Q4`, over **`Plan`** (120, 135, 150, 160)
and **`Actual`** (110, 140, 145, 170). One frame, anchored at row 7 (0-based 6), six default columns by
sixteen default rows: **(50.4, 144) → (338.4, 384)**.

### The chart part

A `c:barChart`, `barDir="col"`, `grouping="clustered"`, `c:gapWidth val="150"`, the two series with
cached names, no `c:spPr`, and:

| element | what it states |
|---|---|
| `c:title/c:tx/c:rich` | two `a:r`: **`Quarterly `** with `a:rPr sz="1800" b="1"` and an `a:srgbClr` **`C00000`**; **`results`** with `sz="1200" b="0"` and **`2E75B6`** |
| `c:valAx` | `c:majorGridlines`; a `c:title` of one run, **`units`**; a `c:txPr` whose `a:defRPr` is `sz="1000" b="1"` in **`1F4E79`** |
| `c:catAx` | a `c:title` of one run, **`quarter`**; a `c:txPr` with `a:bodyPr rot="-2700000"` (−45°) and an `a:defRPr` of `sz="800"` in **`7F6000`** |
| `c:legend` | `c:legendPos val="r"`, and a `c:txPr` of `sz="1100" i="1"` in **`375623`** |

The chart space carries no `c:txPr` of its own, and neither axis title states any properties, so they
take §7's defaults: 9 pt, regular, sRGB(89,89,89).

## What FS-05 says the output is

### §4 step 2 — the title

Each run keeps its own properties, applied over the title's — and the title states none, so over §7's
14 pt regular sRGB(89,89,89) — attribute by attribute (FS-05 `OPEN-36`(c)). The two runs are one line,
measured run by run in the bundled Carlito: `Quarterly ` at 18 pt bold is **75.7881** pt (its trailing
space included — it is not at the line's end), `results` at 12 pt regular **32.4609**, so the line is
**108.2490** wide and fits the 276 pt inner width. Centred: `56.4 + (276 − 108.249)/2 =` **140.2755**,
and `results` starts at `140.2755 + 75.7881 =` **216.0636**.

A line carrying two sizes is as tall as its tallest run, and every run on it sits on that run's baseline
(`OPEN-36`(b)): the band is `1.2 × 18 + 6 =` **27.6** pt, the line is optically centred on
`150 + 21.6/2 = 160.8` with the 18 pt bold face's metrics, and both runs share the baseline
**166.9523**.

### §4 step 3 and §9 — the legend at 11 pt italic

The legend's `c:txPr` is the nearest text properties for its entries and is read whole. At 11 pt
italic, `Plan` is **19.5186** and `Actual` **28.4614**, so the column is
`min(4.94 + 2.15 + 28.4614 + 8, 0.30 × 276) =` **43.5514**, and the row pitch follows the size:
`16.875 / 9 × 11 =` **20.625** (`OPEN-32`(r)). The box is `2 × 20.625 = 41.25` tall, centred in the band
under the title — `177.6 + (200.4 − 41.25)/2 = 257.175` — its left edge `332.4 − 43.5514 + 4 =`
**292.8486**, the samples at y **265.0175** and **285.6425**, the text 2.15 pt after them at x
**299.9386** in `375623`, italic.

### §4 step 4 — the axis bands at their own sizes

Each axis's labels are drawn in that axis's own `c:txPr`, read whole over §7's defaults (`OPEN-36`(c)),
and step 4 measures each band at the labels it carries:

| band | arithmetic | pt |
|---|---|---|
| value labels, left | widest of `0` … `180` at **10 pt bold** — any three digits, **15.2051** — `+ 2 + 2.25` | 19.4551 |
| value-axis title, left | one line at the title's 9 pt + 2: `1.2 × 9 + 2` | 12.8 |
| category labels, bottom | one line at **8 pt**: `1.2 × 8 + 2 + 2.25` | 13.85 |
| category-axis title, bottom | `1.2 × 9 + 2` | 12.8 |

so, beside the 43.5514 legend reserve,

    rect_plot = (88.6551, 177.6) 200.1935 × 173.75     276 − 43.5514 − 32.2551; 200.4 − 26.65

§5 over 110 … 170: step 3 → 0, step 4 `0.05 × 170 = 8.5` → 178.5, `rough 17.85`, `f = 1.785` → `u = 20`,
**0 … 180** at `d = 9`. The labels `0`, `20`, … `180` are drawn at 10 pt bold in `1F4E79`, right-aligned
4.25 pt left of the plot, ending at **84.4051**.

### §10 — the value-axis title, upright

The IR carries no rotation op, so `units` is an upright stack: one text op per grapheme cluster, each
centred on the title band's axis `88.6551 − 32.2551 + 1.2 × 9 / 2 =` **61.8**, baselines **9.9** pt
apart (`1.1 × 9`). Five clusters are `5 × 9.9 = 49.5` pt tall, centred on the plot: the stack's top is
`177.6 + (173.75 − 49.5)/2 = 239.725`, its first baseline **248.2943**. The occurrence is reported
**W4010**, `F-CHT-title` `approximated`.

### §10 — the category labels, horizontal

`a:bodyPr rot="-2700000"` asks for labels at −45°. §10's last sentence: "`c:txPr/a:bodyPr/@rot` on axis
labels → labels rendered horizontal + W4010". So `Q1` … `Q4` are drawn level, each centred on its slot
(`S = 200.1935 / 4 = 50.0484`) at 8 pt in `7F6000`, all four on one baseline, **363.1344** — `Q1` from
x **108.9605**. Any finite `rot` other than 0 is a rotation the IR cannot carry (`OPEN-36`(d)), and the
occurrence is reported **W4010** on the axis it belongs to, **`F-CHT-axis-category` `approximated`**.
The value axis states no `rot`, so `F-CHT-axis-value` is untouched.

The category-axis title `quarter` is horizontal already: 9 pt grey, centred under the plot at x
**175.0321**, baseline **375.6762**, on the line below the labels.

### §3.1 and §7 — the bars

`m = 2`, `g = 1.5`, `o = 0`: `b = S / 3.5 = 14.2995`; `Plan` in accent 1 `4472C4` and `Actual` in accent
2 `ED7D31`, four bars each.

### What this fixture caught

Three of §7's and §10's sentences were not met before RE-1163, and the fixture is what showed it:

- **The title's runs** were drawn as one string at the title's properties — `Quarterly results` at 14 pt
  in sRGB(89,89,89), the red, the blue, the bold and both sizes lost.
- **The axes' `c:txPr`** was never read for their labels: both axes drew 9 pt regular grey from the
  chart-level properties, so the left band was measured at the wrong size too.
- **`a:bodyPr/@rot`** was read into the model and never consulted, so the tilted labels were drawn level
  with no W4010 saying they were not tilted.

## Expected report

**Two `info` W4010**, `Rotated chart text rendered as upright glyph stack / horizontal`, both located on
`Text!A7!Text 1` — one for the stack, one for the labels — and two `features[]` entries,
**`F-CHT-title` `approximated`** and **`F-CHT-axis-category` `approximated`**, each count 1, each with
§10's detail. Everything else is `rendered` and absent from a `convert` report. The run carries the font
front's W5002 and, unlicensed, W9001; its terminal condition is FS-09 §4's `warnings`, **exit 1**.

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
  `1F4E79`, the four category labels at 8 pt `7F6000`, the two entries at 11 pt italic `375623`, and the
  two axis titles at §7's defaults.
- `The_value_axis_title_is_an_upright_stack_at_eleven_tenths_of_its_size`.
- `A_stacked_axis_title_and_rotated_category_labels_each_raise_W4010`.

`ChartRenderFixtureTests` holds the golden.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT,
so it offers the chart part to no renderer and the part keeps FS-05 §12's sentence: **W4021**, and every
construct §12's table keys on reported `unsupported` — `F-CHT-axis-category`, `F-CHT-axis-value`,
`F-CHT-column-clustered`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-series-colors` and `F-CHT-title`,
one each — with a detail that names the verb rather than implying a render. The two W4010s are a
conversion's alone: they are raised by the renderer that draws the stack and the level labels, which a
diagnose never reaches. That is FS-05 Open 32 (l)'s documented fallback for a verb that runs no LAYOUT,
and it is why FS-09 §4 makes a diagnose's exit 2 a statement about the file and not a forecast of a
conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

# CHT/column-clustered-basic

**Exercises:** FS-05 **§3.1** steps 1–4 (`b`, `gw`, `x0`, `x_j`, the bar extent), the **§4** layout
pipeline steps 1–7, **§5**'s value-axis ladder and its axis number format, **§7**'s accent cycle and
text defaults, **§9**'s right-hand legend and **§10**'s turned axis title — one clustered column
chart, three series, four categories, with an **explicit** `c:gapWidth` and `c:overlap`.

**Registered under:** `F-CHT-column-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`,
`F-CHT-axis-numfmt`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-title`, `F-CHT-series-colors` — the
eight M1 ids RE-1244 flipped that this fixture draws.

## Intent

**The scale and the bars below are worked out by hand from the section that states them; the other
coordinates are the golden's.** That is the whole point of the fixture: a golden alone pins numbers
without saying which rule produced them, so §3.1's and §5's formulas are worked through here and
`ChartRenderFixtureTests` asserts the ones a reader would check first.

### The workbook

One sheet, `Revenue`. Rows 1–5 are a header row and four category rows; the chart's frame is
anchored below them, from column A row 6 to column G row 22 — six default columns by sixteen default
rows, which a Letter page holds whole, so the golden carries one copy of the chart rather than the
two a straddling frame would (FS-03 §14, and `CHT/detect-families`, whose frames do straddle).

| | A | B (`2024`) | C (`2025`) | D (`2026`) |
|---|---|---|---|---|
| 2 | North | 1200 | 1500 | 900 |
| 3 | South | 980 | 1100 | 1250 |
| 4 | East | 1540 | 1320 | 1600 |
| 5 | West | 720 | 860 | 1040 |

The grid and the caches agree, and only the **caches** are rendered from — FS-05 §2's `c:f` is never
evaluated. The grid is there so a person opening the workbook can check the chart against something.

### The chart part

`c:barChart`, `barDir="col"`, `grouping="clustered"`, **`c:gapWidth val="50"`** and
**`c:overlap val="-20"`**, three `c:ser` with cached names, a shared `c:strCache` of categories and a
`c:numCache` each. A `c:title` with one rich run, a `c:legend` at `r`, a `c:catAx` and a `c:valAx`
carrying `c:majorGridlines`, a `c:numFmt formatCode="#,##0" sourceLinked="0"` and a `c:title` of its
own. **No `c:spPr` on any series** — that is what makes the drawn colours §7's accent cycle rather
than the file's.

## What FS-05 says the output is

### §4 steps 1–5 — the rectangles

`rect_chart` is the anchor's: **(50.4, 141.12) → (362.88, 373.44)**, 312.48 × 232.32 pt. Step 1 fills it with the
theme's bg1 and strokes a grey border at the theme's first line width, **0.5 pt**. Its corners are
rounded: the part states no `c:roundedCorners` and Excel did not write it.

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

Here they are **68.3** left, **40.8** top, **54.3** right and **25.1** bottom, which leaves

    rect_plot = (118.7168, 181.9182) 189.7898 × 166.4647 pt

— the `clipRect` §4 step 7 wraps the series in. The left margin holds the value axis's title and its
labels, the right one the legend.

### §5 — the value axis

Plotted data spans **720 … 1600**, which is not far from zero, so step 3's include-zero pulls the floor
to **0**; step 4 pads only the end that is not zero, `pad = 0.05 × 1600 = 80` → **1680**. Step 5:
`span = 1680`, `rough = span/10 = 168`, `k = floor(log10 168) = 2`, `f = 1.68 ≤ 2`, so
`u = 2 × 10² =` **200**. Step 6 snaps to `[0, 1800]` — `ceil(1680/200) = 9` — and `d = 9`, for which the
axis has room.

| axisMin | axisMax | unit | ticks |
|---|---|---|---|
| 0 | 1800 | 200 | 0, 200, 400, 600, 800, 1000, 1200, 1400, 1600, 1800 |

Through the axis's own `#,##0` (§5's explicit-`@formatCode` arm) the labels read
**`0`, `200`, `400`, `600`, `800`, `1,000`, `1,200`, `1,400`, `1,600`, `1,800`**, and
`c:majorGridlines` draws one 0.5 pt black line across the plot at each — black because the part states no
colour and Excel did not write it (§7). The category axis's line lies at the value axis's zero crossing,
which here is the same y as the first gridline — so the golden holds **eleven** such lines and **ten**
distinct tick positions.

### §3.1 — the bars

`m = 3`, `g = gapWidth/100 = 0.5`, `o = overlap/100 = −0.2`, `S = W/n = 189.7898/4 =` **47.4475**.

1. `b = S / (m − (m−1)·o + g) = S / 3.9 =` **12.166**
2. `gw = b × (m − (m−1)·o) = b × 3.4`; `x0 = P.left + (S − gw)/2 =` **121.7583**
3. `x_j = x0 + j·b·(1−o) = x0 + j × 1.2·b` → **121.7583, 136.3575, 150.9567** in slot 0
4. bar extent from `y(0)` to `y(v)`; `y(v) = P.bottom − v/1800 × H`

So `2024`'s North bar is `1200/1800 × 166.4647 =` **110.9765** pt tall, which is what the golden holds.

### §7 — the colours

No series states a fill, so each takes `k = j mod 6` of the theme's accents: **`4472C4`**,
**`ED7D31`**, **`A5A5A5`**. The theme part is written by the fixture generator (see Provenance) and
its six accents are explicit `a:srgbClr`, so the cycle is observable rather than three shades of one
system colour.

### §9 — the legend

`c:legendPos val="r"`, so a single column on the right: one filled square of **5.5 pt** per series in
document order, a **2.5 pt** gap to the text, and a row pitch of **18.077 pt** — a line of the 10 pt text
and 5.87 pt (§4.9). The widest entry's text ends **10.1 pt** inside the chart area's right edge, and the
column is centred between the title's band and the chart area's bottom edge. No entry wraps here;
`CHT/legend-positions` is where one does.

### §10 — the value-axis title

`revenue` is drawn as an **outline**: its glyphs' own contours, turned a quarter, as one filled path left
of the labels. It cannot be selected or searched, which **W4022** says; it is the only code this fixture
raises. Both titles are 18 pt regular Arial, because neither run's paragraph states an `a:defRPr`, which
leaves them on DrawingML's own defaults (§7). Every other text of the chart is 10 pt.

## Expected report

One `info` warning, **W4022**, located on the frame (`Revenue!A7!Revenue 1`). Every construct the
chart carries is `rendered`, and FS-09 §6 keeps `rendered` entries out of a `convert` report — so the
`features[]` array carries **no `F-CHT-*` row at all**. The font front's W5002 is `info` as well, so the
run's terminal condition is FS-09 §4's `success`, exit 0. `ChartRendererTests` is what reads the statuses
themselves, off an accumulator the renderer was handed directly.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.ColumnClusteredBasic.cs` over the shared builder in
`ChartFixtures.RenderPackages.cs` — the same `ZipBuilder`, the same fixed entry order and the same
1980-01-01 timestamps as every other generated fixture in this tree.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the committed
bytes to the generator.

Unlike `CHT/detect-families` this package carries **`xl/theme/theme1.xml` and `xl/styles.xml`**: §7's
colours come out of the theme's accent slots, and a render fixture with no theme would exercise
FS-05 `OPEN-32`'s grey fallback instead of the cycle it is for. The theme's *shape* is
`STY/theme-sysclr-no-lastclr`'s — a complete `a:clrScheme` + `a:fontScheme` (with `a:ea` and `a:cs`
beside every `a:latin`) + `a:fmtScheme` whose four style lists each hold `CT_StyleMatrix`'s minimum
of three entries — which `spec/fixtures/README.md` §3 measured to be what desktop Excel requires of a
hand-written one. Only the colours differ.

Every element of every chart part is written in its `CT_*` sequence order (`ChartFixtures.BarChartMarkup.cs`),
because desktop Excel refuses a whole workbook over one out-of-order series child — measured on
`CHT/detect-families`' first draft.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row. Nothing in this package is meant to be refused: it is an
ordinary one-sheet workbook with one ordinary clustered column chart.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs`:

- `The_committed_golden_is_the_canonical_IR_of_the_conversion` — the whole document, byte for byte.
- `S8_two_runs_of_one_workbook_produce_identical_IR` — §11 S8.
- `S1`, `S2`, `S3`, `S5`, `S6` — the chart area, the title and the §10 turn, the legend, the
  gridlines, the accent cycle.
- `F1_to_F6_the_column_bars_are_where_section_3_1_puts_them` — the four formulas above, each read off
  the drawn rectangles rather than restated.
- `F7_every_category_label_is_drawn_once_under_its_slot`.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 0**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers the chart part to no renderer and the part keeps FS-05 §12's sentence:
**W4021**, and every construct §12's table keys on reported `unsupported` — `F-CHT-axis-category`,
`F-CHT-axis-numfmt`, `F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-gridlines`,
`F-CHT-legend`, `F-CHT-series-colors` and `F-CHT-title`, one each — with a detail that names the
verb rather than implying a render. That is FS-05 Open 32 (l)'s documented fallback for a verb that
runs no LAYOUT, and it is why FS-09 §4 makes a diagnose's exit 2 a statement about the file and not
a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

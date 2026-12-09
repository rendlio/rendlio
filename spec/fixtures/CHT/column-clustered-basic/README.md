# CHT/column-clustered-basic

**Exercises:** FS-05 **§3.1** steps 1–4 (`b`, `gw`, `x0`, `x_j`, the bar extent), the **§4** layout
pipeline steps 1–7, **§5**'s value-axis ladder and its axis number format, **§7**'s accent cycle and
text defaults, **§9**'s right-hand legend and **§10**'s upright glyph stack — one clustered column
chart, three series, four categories, with an **explicit** `c:gapWidth` and `c:overlap`.

**Registered under:** `F-CHT-column-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`,
`F-CHT-axis-numfmt`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-title`, `F-CHT-series-colors` — the
eight M1 ids RE-1244 flipped that this fixture draws.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden.** That is the whole point of the fixture: a golden alone pins arithmetic without saying
which rule produced it, so §3.1's and §5's formulas are worked through here and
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

`rect_chart` is the anchor's: **(50.4, 144) → (338.4, 384)**, 288 × 240 pt. Step 1 fills it with the
theme's bg1 and strokes its border at 0.75 pt sRGB(217,217,217), then insets 6 pt on all sides.
Step 2's title band, step 3's legend reserve and step 4's axis bands leave

    rect_plot = (97.4186, 172.8) 196.208 × 188.95 pt

which is the `clipRect` §4 step 7 wraps the series in.

### §5 — the value axis

Plotted data spans **720 … 1600**. Step 3's include-zero pulls the floor to **0**; step 4 pads only
the end that is not zero, `pad = 0.05 × 1600 = 80` → **1680**. Step 5: `span = 1680`,
`rough = 336`, `k = floor(log10 336) = 2`, `f = 3.36`, so `u = 5 × 10² =` **500**. Step 6 snaps to
`[0, 2000]` and `d = 4`, which is already inside §5 step 7's 4–9 band.

| axisMin | axisMax | unit | ticks |
|---|---|---|---|
| 0 | 2000 | 500 | 0, 500, 1000, 1500, 2000 |

Through the axis's own `#,##0` (§5's explicit-`@formatCode` arm) the labels read
**`0`, `500`, `1,000`, `1,500`, `2,000`**, and `c:majorGridlines` draws one 0.75 pt sRGB(217,217,217)
line across the plot at each. The category axis's line lies at the value axis's zero crossing, which
here is the same y as the first gridline — so the golden holds **six** such lines and **five**
distinct tick positions.

### §3.1 — the bars

`m = 3`, `g = gapWidth/100 = 0.5`, `o = overlap/100 = −0.2`, `S = W/n = 196.208/4 =` **49.052**.

1. `b = S / (m − (m−1)·o + g) = 49.052 / (3 + 0.4 + 0.5) = 49.052 / 3.9 = 12.577436`, which the
   golden holds as **12.5774**
2. `gw = b × (m − (m−1)·o) = 12.577436 × 3.4 = 42.763282`; `x0 = P.left + (S − gw)/2
   = 97.4186 + 3.144359 = 100.562959`, which the golden holds as **100.5629**
3. `x_j = x0 + j·b·(1−o) = x0 + j × 15.092923` → **100.5629, 115.6558, 130.7488** in slot 0
4. bar extent from `y(0)` to `y(v)`; `y(v) = P.bottom − v/2000 × 188.95`

So `2024`'s North bar is `1200/2000 × 188.95 =` **113.37** pt tall with its top at
`361.75 − 113.37 =` **248.38**, which is what the golden holds.

**Carry the full quotient, not the printed one.** Every operand above is shown at the precision the
IR prints it and the chain is computed at full precision — rounding `b` to `12.5774` before
multiplying by 3.4 moves `x0` by a ten-thousandth of a point and puts the prose one digit off its own
golden. Where the last place of a sum disagrees with the golden it is the printed operand that is
approximate: **the golden is the authority, and the tests read it.**

### §7 — the colours

No series states a fill, so each takes `k = j mod 6` of the theme's accents: **`4472C4`**,
**`ED7D31`**, **`A5A5A5`**. The theme part is written by the fixture generator (see Provenance) and
its six accents are explicit `a:srgbClr`, so the cycle is observable rather than three shades of one
system colour.

### §9 — the legend

`c:legendPos val="r"`, so a single column on the right: one 7.5 pt filled square per series in
document order, a 3 pt gap to the text, an entry line height of `1.3 × 10 =` 13 pt. The three
samples share an x (**293.6266**) and step 13 pt apart.

### §10 — the value-axis title

The IR carries no rotation op at this milestone, so `revenue` is drawn as an upright stack: one
`text` op per grapheme cluster, each centred on one axis, baselines descending by `1.1 × 10 =`
**11 pt**. The occurrence is reported with **W4010**, which is the only code this fixture raises.

## Expected report

One `info` warning, **W4010**, located on the frame (`Revenue!A7!Revenue 1`). Every construct the
chart carries is `rendered`, and FS-09 §6 keeps `rendered` entries out of a `convert` report — so the
`features[]` array carries **no `F-CHT-*` row at all** and the run's terminal condition is FS-09 §4's
`warnings`, exit 1. `ChartRendererTests` is what reads the statuses themselves, off an accumulator
the renderer was handed directly.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.ColumnClusteredBasic.cs` over the shared builder in
`ChartFixtures.RenderPackages.cs` — the same `ZipBuilder`, the same fixed entry order and the same
1980-01-01 timestamps as every other generated fixture in this tree.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the committed
bytes to the generator.

Unlike `CHT/detect-families` this package carries **`xl/theme/theme1.xml` and `xl/styles.xml`**: §7's
colours come out of the theme's accent slots, and a render fixture with no theme would exercise
FS-05 `OPEN-26`'s grey fallback instead of the cycle it is for. The theme's *shape* is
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
- `S1`, `S2`, `S3`, `S5`, `S6` — the chart area, the title and the §10 stack, the legend, the
  gridlines, the accent cycle.
- `F1_to_F6_the_column_bars_are_where_section_3_1_puts_them` — the four formulas above, each read off
  the drawn rectangles rather than restated.
- `F7_every_category_label_is_drawn_once_under_its_slot`.

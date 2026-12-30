# CHT/bar-clustered-negative

**Exercises:** FS-05 **§3.1**'s transposed half (`barDir="bar"`), values on both sides of zero,
`c:orientation val="maxMin"`, §3.1's **defaults** for `c:gapWidth` and `c:overlap`, and §9's
**row** legend arm — the half of §4 step 3 that `CHT/column-clustered-basic` does not reach.

**Registered under:** `F-CHT-bar-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`,
`F-CHT-legend`, `F-CHT-title`, `F-CHT-series-colors`.

## Intent

**The column fixture and this one are a pair, and neither is redundant.** That one states an explicit
`c:gapWidth` and `c:overlap`, so it pins the *honoured* arm of §3.1 step 1; this one states
**neither**, so it pins the defaults, 150 and 0 (FS-05 **Open 1**).

Everything else here is the transposition. §3's preamble says `barDir=bar` swaps the axes and runs
the category slots **bottom→top, first category at the BOTTOM**; §11's bar-clustered row asks for
F1–F6 "as columns on transposed axes", F7's "first category at bottom, maxMin reverses" and F8's
"value-axis labels below plot". All three are drawn here at once.

### The workbook

One sheet, `Variance`, rows 1–5, with the chart's frame anchored below at A6:G22.

| | A | B (`Plan`) | C (`Actual`) |
|---|---|---|---|
| 2 | Q1 | −400 | 300 |
| 3 | Q2 | 250 | −150 |
| 4 | Q3 | 600 | 520 |
| 5 | Q4 | −120 | −380 |

Q1 and Q2 have a bar on each side of the zero line, Q3 two positive ones and Q4 two negative ones, so no
bar direction is untested.

### The chart part

`c:barChart barDir="bar" grouping="clustered"` with **no `c:gapWidth` and no `c:overlap`**, two
`c:ser`, a `c:title`, a `c:legend` at **`b`**, a `c:catAx` at `l` carrying a `c:title` of its own,
and a `c:valAx` at `b` whose `c:scaling` states `c:orientation val="maxMin"`. No series states a
`c:invertIfNegative`, and the workbook does not say that Excel 2007 saved it last (§4.9).

## What FS-05 says the output is

### §5 — the value axis, and the rung the divisor lands on

Plotted data spans **−400 … 600**. Step 3's include-zero changes nothing (the data already crosses
zero). Step 4 pads both ends, `pad = 0.05 × 1000 = 50` → **[−450, 650]**. Step 5: `span = 1100`,
`rough = span/10 = 110`, `k = 2`, `f = 1.1 ≤ 2`, so `u = 2 × 10² =` **200**. Step 6 snaps to
`[−600, 800]` — `floor(−450/200) = −3` and `ceil(650/200) = 4` — at `d = 7`. **Step 7 takes it one rung on**: the
266 pt between the frame's insets, less the line of the axis title, hold six labels 37.7 pt apart and not seven, so `u = 500` and the axis runs `[−500, 1000]`. Desktop Excel prints this frame 24 pt wider,
where the seven do fit, and labels it every 200.

| axisMin | axisMax | unit | ticks |
|---|---|---|---|
| −500 | 1000 | 500 | −500, 0, 500, 1000 |

`c:orientation val="maxMin"` mirrors §3's mapping, so **1000 is at the plot's left edge and −500 at
its right**, and the labels read left to right in that order under the plot — §11's F8.

### §3.1 — the bars, transposed

The plot's four margins inside its frame are the ones desktop Excel leaves (FS-05 §4.9, read from
Excel's own plot area on 29 December 2026 at build 16.0.20625.20254), and `ChartFixtureCharts` holds
the engine to them within half a point.

Here they are **21.1** left — half of the label `1000` stands outside the plot — **40.7** top, **34.7** right and
**49.1** bottom, which is `rect_plot` = (71.5367, 184.7982) 232.1650 × 150.0877 pt.

The category axis is the vertical one, so `S = H/n`, and with `m = 2`, `g = 1.5`, `o = 0`:

1. `b = S / (m − (m−1)·o + g) = S / 3.5 =` **10.7205** — the bar's **height**
2. the group of two starts `(S − 2b)/2` into its slot
3. the two series step by `b·(1−o)`, one bar height, along the slot
4. the bar runs from `x(0)` to `x(v)`, `x(v) = P.left + (1 − (v + 500)/1500) × W`

`x(0)` is **226.3134**. Q1's `Plan` of −400 runs from there **to the right**, because the axis is
mirrored, and Q3's `Plan` of +600 to the **left**. That sign flip is §11's F5 and F7 together.

**The four negative bars are hollow** — filled white with a 0.5 pt black edge — because the series say
nothing about `c:invertIfNegative` in a part Excel did not write (§3.1 step 5). The four positive ones
are in their series' colours.

**First category at the bottom.** Q1's bars are the lowest and Q4's the highest. Within a slot `Plan`
sits **below** `Actual`: §3.1 step 3 puts series `j` at an increasing along-axis coordinate, and the
axis runs bottom→top (FS-05 `OPEN-32`(g)).

**The category labels stand right of the zero line, inside the plot.** The value axis runs backwards, and
that moves the category axis's labels and its title to the other side (§4 step 4).

### §9 — the row legend

`c:legendPos val="b"`, so §9's other arm: entries fill a row left→right, wrapping at the inner width, each
row centred on the chart and the last one 6.05 pt above the chart area's bottom edge. Two entries fit one
row, so nothing is clipped and no code fires.

**`Actual` comes first.** A clustered plot of horizontal bars is listed from the last series, for its
categories run upwards (§9). Each sample is
a square of 5.5 pt.

### §10 — the category-axis title

On a `barDir=bar` chart the **category** axis is the vertical one, so it is `quarter` that is drawn turned
— the exact transposition of the column fixture, where the value-axis title is. It is one outline, a
quarter turn, right of the plot, and **W4022** says that it cannot be selected or searched. Its size is
18 pt, like the chart title's, for the same reason: neither run's paragraph states an `a:defRPr` (§7).

## Expected report

One `info` warning, **W4022**, on the frame. Every construct is `rendered` and FS-09 §6 keeps
`rendered` out of a `convert` report, so `features[]` carries no `F-CHT-*` row; terminal condition
`success`, exit 0.

## Provenance

Hand-authored OPC package, generated by
`tests/Rendlio.Ooxml.Tests/ChartFixtures.BarClusteredNegative.cs` over the shared builder —
see `spec/fixtures/CHT/column-clustered-basic/README.md` §Provenance for the theme, the style table
and the `CT_*` sequence rule, all of which this package shares.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row. Nothing here is meant to be refused.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs`:

- `The_committed_golden_is_the_canonical_IR_of_the_conversion` and `S8…identical_IR`.
- `F1_to_F8_the_bar_family_is_the_column_family_on_transposed_axes` — one height for every bar, the
  four hollow negatives, the first category at the bottom, the `maxMin` sign flip, and the value labels
  below the plot.
- `The_bar_fixture_states_no_gapWidth_and_no_overlap_so_it_pins_the_defaults` — the slot pitch is
  `3.5 × b`, which is §3.1 step 1 with `g = 1.5` and `o = 0` and with nothing else.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 0**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers the chart part to no renderer and the part keeps FS-05 §12's sentence:
**W4021**, and every construct §12's table keys on reported `unsupported` — `F-CHT-axis-category`,
`F-CHT-axis-value`, `F-CHT-bar-clustered`, `F-CHT-legend`, `F-CHT-series-colors` and `F-CHT-title`,
one each — with a detail that names the verb rather than implying a render. That is FS-05 Open 32
(l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a diagnose's
exit 2 a statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

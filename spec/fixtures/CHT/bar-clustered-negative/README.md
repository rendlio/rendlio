# CHT/bar-clustered-negative

**Exercises:** FS-05 **§3.1**'s transposed half (`barDir="bar"`), values on both sides of zero,
`c:orientation val="maxMin"`, §3.1's **defaults** for `c:gapWidth` and `c:overlap`, and §9's
**row** legend arm — the half of §4 step 3 that `CHT/column-clustered-basic` does not reach.

**Registered under:** `F-CHT-bar-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`,
`F-CHT-legend`, `F-CHT-title`, `F-CHT-series-colors`.

## Intent

**The column fixture and this one are a pair, and neither is redundant.** That one states an explicit
`c:gapWidth` and `c:overlap`, so it pins the *honoured* arm of §3.1 step 1; this one states
**neither**, so it pins the defaults — 150 and 0 — which FS-05 **Open 1** is about. A change to
either constant moves this fixture's golden and leaves the other's alone, which is what makes the
ruling cheap to apply when it lands.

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

Every quarter has one value of each sign somewhere in it, so no bar direction is untested and the
zero line has bars on both sides of it in three of the four slots.

### The chart part

`c:barChart barDir="bar" grouping="clustered"` with **no `c:gapWidth` and no `c:overlap`**, two
`c:ser`, a `c:title`, a `c:legend` at **`b`**, a `c:catAx` at `l` carrying a `c:title` of its own,
and a `c:valAx` at `b` whose `c:scaling` states `c:orientation val="maxMin"`.

## What FS-05 says the output is

### §5 — the value axis, and the rung the divisor lands on

Plotted data spans **−400 … 600**. Step 3's include-zero changes nothing (the data already crosses
zero). Step 4 pads both ends, `pad = 0.05 × 1000 = 50` → **[−450, 650]**. Step 5: `span = 1100`,
`rough = span/10 = 110`, `k = 2`, `f = 1.1 ≤ 2`, so `u = 2 × 10² =` **200**. Step 6 snaps to
`[−600, 800]` — `floor(−450/200) = −3` and `ceil(650/200) = 4` — at `d = 7`, inside §5 step 7's
5–10 band, so the ladder does not walk at all.

**The same table by a shorter route, which is the point.** With `rough = span/5` this row reached
`u = 500` and `d = 3`, and only a `while d < 4` walk-down brought it back to 200. §5 step 7 measured
that clause firing on none of the rig's fifteen cases and struck it; the divisor of ten is what puts
the unit on the right rung directly, and this fixture is where the two readings happen to agree on
the answer while disagreeing on every step of the way to it.

| axisMin | axisMax | unit | ticks |
|---|---|---|---|
| −600 | 800 | 200 | −600, −400, −200, 0, 200, 400, 600, 800 |

`c:orientation val="maxMin"` mirrors §3's mapping, so **800 is at the plot's left edge and −600 at
its right**, and the labels read left to right in that order under the plot — §11's F8.

### §3.1 — the bars, transposed

`rect_plot` = **(84.0672, 172.8) 248.3328 × 169.275 pt**. The category axis is the vertical one, so
`S = H/n = 169.275/4 =` **42.31875**, and with `m = 2`, `g = 1.5`, `o = 0`:

1. `b = S / (m − (m−1)·o + g) = 42.31875 / 3.5 =` **12.0911** — the bar's **height**
2. `gw = b × 2 =` **24.1821**; the group starts `(S − gw)/2 = 9.0683` into its slot
3. the two series step by `b·(1−o) =` 12.0911 along the slot
4. the bar runs from `x(0)` to `x(v)`, `x(v) = P.left + (1 − (v + 600)/1400) × 248.3328`

Measured against the golden: `x(0) = 84.0672 + (1 − 600/1400) × 248.3328 =` **225.9717**, and Q1's
`Plan` of −400 runs from there to `225.9717 + 70.9522 =` 296.9239, i.e. **to the right** of zero,
because the axis is mirrored. Q3's `Plan` of +600 runs from 119.5433, which is 106.4283 **left** of
zero. That sign flip is §11's F5 and F7 together.

**First category at the bottom.** Q1's bars have the largest y (320.9156 and 308.8246) and Q4's the
smallest (193.9594 and 181.8683).

**Series order within a slot is §3.1's transposition, and this project has not measured Excel's.**
§3.1 step 3 puts series `j` at an increasing along-axis coordinate, and the along-axis here runs
bottom→top, so `Plan` sits **below** `Actual` in each slot. That is the section applied literally;
whether desktop Excel orders a bar chart's series the same way is **FS-05 `OPEN-32`**, with a
discovery task, and nothing here infers it.

### §9 — the row legend

`c:legendPos val="b"`, so §9's other arm: entries fill a row left→right with **2.87 pt** gaps
(§9's measured stride of 21.984 pt over an entry of 19.116 pt), wrapping, and rows past the
0.30-of-inner-height cap are clipped with W4012. Two entries fit one row, so nothing is clipped and
no code fires — the samples sit at x **56.4** and **82.1144**, sharing a y of 363.0925.

That y is §9's last row on the other axis. The row's box runs from 357.125 to **374.0** — one
16.875 pt pitch, with the 4.94 pt swatch centred in it — and 374.0 is **10 pt** above the chart
area's bottom edge of 384. In the row arm that 4 pt is the *whole* of step 3's `rowsHeight + 4 pt`
pad, so this legend sits flush against the plot above it; the split is `OPEN-32`(r)'s.

The step between them is `4.94 + 2.15 + 15.7544 + 2.87 =` **25.7144**: §9's swatch, its gap to the
text, `Plan` at 9 pt, and the entry gap.

### §10 — the category-axis title

On a `barDir=bar` chart the **category** axis is the vertical one, so it is `quarter` that becomes
§10's upright stack and raises **W4010** — the exact transposition of the column fixture, where the
value-axis title does. One `text` op per grapheme cluster at a `1.1 × 9 =` **9.9 pt** pitch.

## Expected report

One `info` warning, **W4010**, on the frame. Every construct is `rendered` and FS-09 §6 keeps
`rendered` out of a `convert` report, so `features[]` carries no `F-CHT-*` row; terminal condition
`warnings`, exit 1.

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
  first category at the bottom, the `maxMin` sign flip, and the value labels below the plot.
- `The_bar_fixture_states_no_gapWidth_and_no_overlap_so_it_pins_the_defaults` — the slot pitch is
  `3.5 × b`, which is §3.1 step 1 with `g = 1.5` and `o = 0` and with nothing else.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no
LAYOUT, so it offers the chart part to no renderer and the part keeps FS-05 §12's sentence:
**W4021**, and every construct §12's table keys on reported `unsupported` — `F-CHT-axis-category`,
`F-CHT-axis-value`, `F-CHT-bar-clustered`, `F-CHT-legend`, `F-CHT-series-colors` and `F-CHT-title`,
one each — with a detail that names the verb rather than implying a render. That is FS-05 Open 32
(l)'s documented fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a diagnose's
exit 2 a statement about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.

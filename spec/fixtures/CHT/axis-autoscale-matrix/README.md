# CHT/axis-autoscale-matrix

**Exercises:** FS-05 **§5 steps 1–8**, one case per step, each as its own sheet and its own chart.

**Registered under:** `F-CHT-axis-value`, `F-CHT-column-clustered`.

## Intent

**Eight charts that differ in nothing but their data.** Every one of them is the same clustered
column plot over the same category labels with the same `c:gapWidth`/`c:overlap` (both absent), so a
golden that moves says **the ladder** moved — §3.1's own arithmetic is
`CHT/column-clustered-basic`'s subject and is held constant here.

**One chart per sheet.** A `twoCellAnchor` below a three-row grid puts each frame whole on its own
Letter page, so a case's ticks are read off one page and no case can be confused with its neighbour.
The plot's margins are the ones desktop Excel leaves (FS-05 §4.9), stated sheet by sheet in
`ChartFixtureCharts`. One is not: the margin under the plot of `NoData`, below.

## The table §5 steps 1–8 produce

Each row is worked out below from the section's own steps; `ChartFixtureExpectations.AutoscaleTable`
carries the tick labels and `ChartRenderFixtureTests.S4_…` asserts them off the page.

| sheet | data | axisMin | axisMax | unit | which step it is about |
|---|---|---|---|---|---|
| `Single` | 42 | 0 | 45 | 5 | step 2's expansion **to zero** |
| `Negatives` | −50, −20, −35 | −60 | 0 | 10 | step 3's second arm |
| `Crossing` | −15, 40, 5 | −20 | 50 | 10 | step 3 changing nothing |
| `Tiny` | 0.001, 0.0025, 0.0018 | 0 | 0.003 | 0.0005 | step 5's ladder three decades down |
| `Huge` | 1e6, 2.4e6, 1.8e6 | 0 | 3 000 000 | 500 000 | and six decades up |
| `Explicit` | 20, 55, 80 | 10 | 90 | 40 | step 8's three overrides |
| `Logarithmic` | 1, 10, 100 | 0 | 120 | 20 | step 8's `c:logBase` — **W4016**, `unsupported` |
| `NoData` | *(a cache stating `ptCount 0`)* | 0 | 1 | 0.1 | step 1 |

Every `rough` below is `span/10`, the divisor §5 step 5 measured. Step 7 moves nothing here: no case
has more than ten divisions, and every plot is tall enough for those it has. No case is **far from
zero** either; `ValueScaleTests.Step_3_leaves_data_far_from_zero_where_it_stands` holds that arm of
step 3.

`Negatives` and `Crossing` draw their negative bars **hollow**, white with a black edge: the parts state
no `c:invertIfNegative`, and that is what Excel draws where Excel 2007 did not save the workbook last
(§3.1, §4.9).

### The arithmetic, row by row

**`Single`.** Step 2 expands the single value **to zero** rather than about itself:
`dMin = min(0, 42) = 0`, `dMax = max(0, 42) = 42`. Step 3 is then a no-op. Step 4 pads only the end
that is not zero: `0.05 × 42 = 2.1` → `[0, 44.1]`. Step 5: `rough = 4.41`, `k = 0`, `f = 4.41 ≤ 5`
→ `u = 5`. Step 6 snaps to `[0, 45]` — `ceil(44.1/5) = 9` — at `d = 9`. This is §5 step 2's **own
worked example** ("a single point of 42 → 0 … 45 at unit 5").

**`Negatives`.** Step 3's second arm: every value is negative, so `dMax` is pulled **up** to 0. Step
4 pads the floor alone: `0.05 × 50 = 2.5` → `[−52.5, 0]`. Step 5: `rough = 5.25`, `k = 0`,
`f = 5.25 > 5` → `u = 10 × 10⁰ = 10`; step 6 gives `[−60, 0]` at `d = 6`.

**`Crossing`.** The data already straddles zero, so step 3 is a no-op. `pad = 0.05 × 55 = 2.75` →
`[−17.75, 42.75]`; `rough = 6.05`, `k = 0`, `f = 6.05 > 5` → `u = 10`; snap
`[−20, 50]` — `floor(−17.75/10) = −2`, `ceil(42.75/10) = 5` — at `d = 7`.

**`Tiny`.** Step 3 → `[0, 0.0025]`; `pad = 0.000125` → `[0, 0.002625]`. Step 5:
`rough = 0.0002625`, and this is where the table in `ChartMath` earns its place —
`floor(log10 0.0002625)` is **−4** because `1e-4 ≤ 0.0002625 < 1e-3`, and a `log10` a step off would
make it −5 and the unit ten times too small. `f = 2.625 ≤ 5` → `u = 5 × 10⁻⁴ = 0.0005`; snap
`[0, 0.003]` — `ceil(0.002625/0.0005) = 6` — at `d = 6`.

**`Huge`.** The mirror image: step 3 → `[0, 2.4e6]`; `pad = 120 000` → `[0, 2 520 000]`;
`rough = 252 000`, `k = 5`, `f = 2.52 ≤ 5` → `u = 5 × 10⁵`; snap `[0, 3e6]` —
`ceil(2 520 000 / 500 000) = 6` — at `d = 6`.

**`Explicit`.** `c:min val="10"`, `c:max val="90"` and `c:majorUnit val="40"` each replace their
computed value (step 8). Three ticks, and the last lands exactly on the maximum.

**`Logarithmic`.** `c:logBase val="10"` → §5 step 8: *"linear scale used, W4016, occurrence
unsupported"*. So the axis is the one the data would have had anyway — step 3 → `[0, 100]`,
`pad = 5` → `[0, 105]`, `rough = 10.5`, `k = 1`, `f = 1.05 ≤ 2` → `u = 20`, snap `[0, 120]` at
`d = 6` — and **every plotted position is wrong**, which is what the occurrence's `detail` says
rather than leaving it to be noticed.

**`NoData`.** The series' `c:numCache` states `ptCount 0` and holds no `c:pt`. That is a cache with
no points, **not** a series with no cache: W4001 is not raised (`CHT/no-cache-detect` is where that
lives) and §5 step 1 gives the axis `0 … 1` at `0.1`, going straight to step 8 — eleven ticks. Its
`c:f` names the first row under the header, which is empty. **Desktop Excel labels this sheet otherwise:
`0 … 1.2` every `0.2`** (build 16.0.20625, 30 December 2026). `0 … 1` at `0.1` is what it gives data that
is all zeros. **It also leaves 12.9 pt under the plot, where 25.1 pt are left here:** no category of this
sheet has a name, and Excel keeps a line for the names only when at least one of them is there.

## Expected report

One `warn`, **W4016**, on the `Logarithmic` sheet's frame, and one `features[]` row —
`F-CHT-axis-value` at **`unsupported`** with a detail naming the linear substitution. The other seven
charts deviate from nothing, and FS-09 §6 keeps `rendered` entries out of a `convert` report, so they
leave no row. Terminal condition `unsupported-content`, exit 2.

## Provenance

Hand-authored OPC package, generated by
`tests/Rendlio.Ooxml.Tests/ChartFixtures.AxisAutoscaleMatrix.cs` over the shared builder — see
`spec/fixtures/CHT/column-clustered-basic/README.md` §Provenance for the theme, the style table and
the `CT_*` sequence rule.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row. Nothing here is meant to be refused: eight ordinary
sheets with one ordinary column chart each. The `Logarithmic` sheet is the one worth naming — a
`c:logBase` is a construct Excel draws and this engine does not, which is a *rendering* difference
and not a loading one.

## Assertions

`tests/Rendlio.Charts.Tests/ChartRenderFixtureTests.cs`:

- `The_committed_golden_is_the_canonical_IR_of_the_conversion` and `S8…identical_IR`.
- `S4_the_value_axis_labels_are_what_section_5_computes` — the table above, one theory row per sheet,
  read off that sheet's own page.
- `A_logarithmic_axis_is_reported_unsupported_and_drawn_linear`.

`tests/Rendlio.Charts.Tests/ValueScaleTests.cs` asserts the same shapes as **numbers** rather than as
labels, which is what says *which step* moved when one of them does, and
`tests/Rendlio.Charts.Tests/Fs05Section5MeasuredScaleTests.cs` replays the nine triples §5 states in
its own prose — each measured on the rig — so that a drift between the section and this engine is
witnessed by a suite rather than by a golden that quietly re-baselines.

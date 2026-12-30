# CHT/stacked-groupings — what a stacked chart actually stacks

**Exercises:** FS-05 **§3.1**, **§3.2** and **§3.4**'s stacked/percentStacked rules, and **§9**'s
legend order. Registered on `F-CHT-stacked` (M6).

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m6`,
Excel 16.0.20326.20144, 2026-12-04 (RE-1246). Measurements:
the unpublished oracle-probe record FS-05-m6-families §3.

## Intent

Fourteen sheets, one chart each, in a stated 360 × 240 pt frame. The data are the same three series
over four categories throughout, except where a sheet's name says otherwise:

| | Q1 | Q2 | Q3 | Q4 |
|---|---|---|---|---|
| Alpha | 10 | 20 | 15 | 25 |
| Beta | 30 | 12 | 25 | 5 |
| Gamma | 5 | 15 | 40 | 12 |
| **total** | **45** | **47** | **80** | **42** |

**Four distinct totals, none equal to any single point.** That is the whole of the data design: it is
what separates "the value axis is scaled over the stacked totals" (0 … 90) from "over the individual
values" (0 … 45), and one workbook where those coincide would settle nothing.

| sheet | what it is for |
|---|---|
| `col-stacked`, `col-stacked100` | the base pair — `c:overlap`, `c:gapWidth`, the axis over the totals, and percentStacked's `0%` axis |
| `bar-stacked`, `bar-stacked100` | the same on a **horizontal** value axis, which is where Open 27's one-rung-coarser unit shows |
| `line-stacked`, `line-stacked100` | the line family's stacked vertices |
| `area-stacked`, `area-stacked100` | the area family's stacked polygons |
| `col-stacked-neg` | mixed signs, with the negative in a **different series in each category** — Gamma, Alpha, Beta, then two at once |
| `area-stacked-neg` | **the same data on area**, which is the sheet that proves the two families stack differently |
| `col-stacked-gap` | Beta's Q2 cell empty — the middle series of the middle stack |
| `line-stacked-gap` | the same blank on a line, where "does the run break?" is a second question |
| `col-stacked-legend` | legend at `r`, a single column, so top-to-bottom order is readable |
| `col-clustered-legend` | **the control** — same data, same legend position, `clustered` |

Two of those rows are controls rather than cases, and each exists because the reading they support
would otherwise be an inference:

- `area-stacked-neg` against `col-stacked-neg`. Without the pair, "area stacks by a signed running
  sum" would be a description of one chart; with it, the two families take the same input and produce
  different value axes (−30 … 50 against −30 … 40), which is arithmetic rather than description.
- `col-clustered-legend` against `col-stacked-legend`. Without it, the reversed legend would equally
  well be a fact about every vertical legend in §9 — which it is not.

## What was measured, and what phase 2 will pin

**Markup.** A stacked or percentStacked `c:barChart` carries `c:overlap val="100"` and
`c:gapWidth val="150"`. `c:lineChart` and `c:areaChart` carry neither, in either grouping. A
percentStacked value axis carries `<c:numFmt formatCode="0%" sourceLinked="1"/>`.

**And the clustered control found a wrong sentence in FS-05 §3.1.** That paragraph says "Excel writes
both explicitly on a new chart (`gapWidth` 219, `overlap` −27)". `col-clustered-legend` — same data,
same route, same session — writes `c:gapWidth val="150"` and **no `c:overlap` at all**, and so does
every other Excel-authored clustered bar chart under `spec/fixtures/CHT/`, RE-1243's own M4 probes
included. Nothing in §3.1 depended on it, but the sentence is wrong as a general claim about Excel's
writer; the disagreement is filed as FS-05 **Open 28** together with the series line width, since both
look like the chart-creation route selecting a style. `ChartM6FixtureTests` asserts the absence, so a
re-authoring that ever did produce 219/−27 arrives as a failure.

**The x maths is §3.1's, unchanged.** At `o = 1`, `g = 1.5`, m = 3 the formulas predict a bar width of
27.28 pt against **27.36** measured and `x₀ = 133.21` against **133.20**.

**Column and bar keep two independent stacks from zero.** Twelve bars of `col-stacked-neg`, every
height `|v| × 2.860 pt` to within 0.03 pt, with the zero line at y = 245.76: positives up from zero in
series order, negatives down from zero in series order, and a positive series after a negative one
starting at the previous **positive** cumulative (Q3's Gamma sits on Alpha's top at 188.64, skipping
Beta's −15).

**Area stacks by a signed running sum.** Every polygon vertex of `area-stacked-neg` lands on
`Σ_{k≤j} v_k` to within 0.1 pt — Beta's row is 30, 5, 5, −25 and Gamma's 25, 30, 15, −13.

**A blank contributes zero and the stack closes up.** `col-stacked-gap`'s Gamma bar for Q2 runs
234.12 → **270.00**, whose bottom is Alpha's top; unblanked it is 241.32, Beta's top, and the 28.68 pt
difference is Beta's 12 units. On `line-stacked-gap` the Beta polyline keeps **four** vertices and is
**not** split into runs, with its Q2 vertex at the unchanged cumulative and its marker still drawn.

**percentStacked fills the axis exactly.** Twelve segments, each `(v_j / Σv) × plotHeight` to four
decimal places, topmost segment reaching the plot rect's top edge.

**The legend reverses on a stacked chart.** Swatches at identical y (196.37 / 214.46 / 232.54) in both
legend sheets; `col-clustered-legend` reads Alpha, Beta, Gamma downward and `col-stacked-legend` reads
Gamma, Beta, Alpha.

## Excel verdict: opens

An ordinary workbook — fourteen charts over three small tables. Probed with
`tools/fixture-verdicts -- probe` on the committed bytes; Excel opened it without a repair prompt.

## Expectation at this milestone

**Not met, and that is the fixture's place in the order.** `F-CHT-stacked` is M6. A conversion plans
every chart in it — the bar, column, line and area charts alike, `ChartRenderer` drawing their
frames, axes and legends — and leaves out every stacked or percent-stacked plot's series with
**W4003**, `F-CHT-stacked` at `unsupported` on each of those thirteen charts; the three line ones also
report `F-CHT-markers` `approximated` (each plot sets the show-markers flag and its series states no
`c:marker`, FS-05 `OPEN-35`(a)), and every planned chart's labels are `approximated` under W4013. No
part keeps FS-05 §12's W4021: the three area charts kept it until §3.4's family was drawn, and are
planned like the rest since. What this package is for is the FS text
§3.1/§3.2/§3.4 now carry — every
sentence there is backed by a sheet here — and the assertions in
`tests/Rendlio.Charts.Tests/ChartM6FixtureTests.cs` pin the markup those sentences were read from, so
a rebaseline onto a later Excel that changed `c:overlap` or the percentStacked axis format reddens
rather than silently invalidating the FS.

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
6224729eddef4e959e887e0573638d3494546a9a9e4509759215b745651aaf88
```

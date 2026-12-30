# FS-05 — Charts

Purpose: Defines how Rendlio.Charts renders DrawingML charts (ChartML, `c:` namespace) into IR vector ops using cached series values only (`c:numCache`/`c:strCache`; `c:f` is never evaluated). Covers the six M1-stretch families — clustered column, clustered bar, line, pie, area, XY scatter — their layout pipeline, axis algorithms, styling defaults, and the per-family certification checklist used for the M4/M5 ≥95% fidelity gates. Everything renders as FillPath/StrokePath/FillRect/Line/TextRun — no raster.

## Scope

| Capability | M1S | M4 | M5 | M6/OUT |
|---|---|---|---|---|
| c:barChart barDir bar/col, grouping clustered | **In, and rendered** — §3.1 over the §4 pipeline | certify ≥95% | — | — |
| c:barChart, c:lineChart, c:areaChart stacked/percentStacked | Detect → unsupported | — | — | M6 §3.1/§3.2/§3.4, measured |
| c:lineChart (grouping standard), markers; c:smooth → straight + approximated | **In, and rendered** — §3.2 and §8 over the §4 pipeline, alone or beside §3.1's bars and §3.4's areas on one axis pair | smooth curves §3.6 | — | — |
| c:pieChart single series, firstSliceAng; explosion detect → approximated | In | explosion §3.3, labels §4.8 | — | — |
| c:areaChart (grouping standard) | **In, and rendered** — §3.4 over the §4 pipeline, alone or beside §3.1's bars and §3.2's lines on one axis pair | certify | — | — |
| c:scatterChart lineMarker/marker/line; smooth styles → straight + approximated | In | smooth curves §3.6 | — | — |
| Automatic plot layout; manual c:layout | Auto (**implemented** — §4 steps 1–7; manual → approximated, W4005) | manual honoured §4.5 | — | — |
| Data labels (value only, per-family default positions) | Detect → W4013 | In §4.8; pie bestFit approximated | — | — |
| Secondary value axes | Detect → unsupported | In §5.1 | — | — |
| Date axis (c:dateAx) as category axis; log scaling | Approximated / linear+warn | date axis §5.2 | — | log M6 |
| Doughnut, radar, stock | Detect → unsupported | — | — | M6 §3.7/§3.8/§3.9, measured |
| ofPie, bubble, surface, 3-D variants, chartEx | Detect → unsupported | — | — | M6 §3.10 — **stays unsupported**, W4002, each for a measured reason |
| CJK/RTL chart text hardening | Basic via Rendlio.Text | — | In | — |

## 1. Source model and anchoring

- A chart is referenced from `xl/drawings/drawingN.xml` via `xdr:graphicFrame/a:graphic/a:graphicData/c:chart/@r:id` → relationship to `xl/charts/chartN.xml` (`c:chartSpace`). Anchor geometry (twoCellAnchor/oneCellAnchor → frame rectangle in points, EMU/12700) is computed by the layout module (FS-03 §14, drawing anchors); Rendlio.Charts receives `frameRect` in **sheet points, plus the page transform** — *not* in page coordinates. The two are different contracts and the distinction is load-bearing: a chart is laid out **once** and emitted once per page that holds part of it, so a frame straddling a horizontal break would have to be laid out twice, at two origins, if its rectangle arrived already projected. Sheet points are also what FS-03 §5.3's closing paragraph asks for — scale is applied "at emission", to every coordinate, font size and glyph advance alike — so a chart lays out at its true size and the transform multiplies the result. The seam is `Rendlio.Layout.IChartFramePainter`: `Plan(ChartFramePlanRequest)` is called once per (selected sheet, chart frame) with the sheet-space rectangle and FS-09 §2's location, and the plan it returns is painted once per page with that page's own `FrameTransform` and clip rectangle. Every report entry the decision to draw owes is written from `Plan` and never from the paint, which is what keeps a straddling chart's counts at one (FS-00 §3 R2).
- Chart style parts (`chartStyleN.xml`, `colorsN.xml`, MS extensions) are ignored at M1S; built-in defaults in §7 approximate the Office 2013+ look (W4018). Ignoring them is measured to be free at M1S: removing both parts from a saved chart and re-exporting changed no number on the page (the unpublished oracle-probe record FS-05-open-1-13 §4).
- A **`chartEx` part** (`cx:` treemap, sunburst, histogram, waterfall, box & whisker, funnel) → W4002, `F-CHT-other`. It is reached by its own relationship type, **`http://schemas.microsoft.com/office/2014/relationships/chartEx`**, and declared as `application/vnd.ms-office.chartex+xml`, with root element `cx:chartSpace` in `http://schemas.microsoft.com/office/drawing/2014/chartex` — measured on the rig at build 16.0.20326 over all six kinds Excel offers, and identical for every one (the unpublished oracle-probe record FS-05-open-1-13 §13; fixture `CHT/chartex`). That type is **not** `…/officeDocument/2006/relationships/chart`, so FS-01 §2.1 carries its own row for it; without that row the part is `PartRole.Unknown`, raises W1009 and is never opened, and §12's "root outside ChartML" arm never fires. **A second gate sits in front of the drawing's frame**, measured on the same run: Excel does not write the chartEx `xdr:graphicFrame` bare — it wraps each one in `mc:AlternateContent`, an `mc:Choice` requiring `cx1` = `http://schemas.microsoft.com/office/drawing/2015/9/8/chartex` (note: the **2015** namespace, where the frame's own `a:graphicData/@uri` and the part's root are the **2014** one) beside an `mc:Fallback` holding a placeholder `xdr:sp`. Unless `cx1` is in FS-01 §2.3's understood set the Fallback is taken and the drawing yields a shape rather than a chart frame. **That gate does not reach this section's report** (RE-1313, measured over `CHT/chartex`): §12 walks the OPC part graph, which FS-01 §2 builds from `.rels` parts alone, and the drawing's `.rels` declares both chartEx arrows outside any `mc:AlternateContent` — so FS-01 §2.1's row on its own is what makes both parts reachable, reported and `unsupported`. What the `cx1` gate governs is linking a **frame** to its part — the anchor rectangle §12 does not use and FS-03 §14's pass does — and that needs a third change besides: `DrawingReader` maps only the ChartML and diagram graphic-data URIs, so a chartEx frame is `Other` whatever §2.3 understands.
- Structure consumed: `c:chartSpace/c:chart` → `c:title`, `c:autoTitleDeleted`, `c:plotArea` (one or more chart-type children + `c:catAx`/`c:valAx`/`c:dateAx`), `c:legend`, `c:dispBlanksAs`, `c:spPr`, `c:txPr`. **At M1 the part is fully parsed into a `ChartSpace` model** — that list, plus §2's series extraction with its cached values, its `c:spPr`/`c:txPr` styling and its DrawingML colours resolved to sRGB through FS-01 §6.7 — and **nothing is rendered from it**. The model carries what the file states and applies none of the defaults below, because every one of them belongs to the section that states it and a model that had substituted one could not tell a file that asked for it from a file that asked for nothing (Open 1 turns on exactly that difference). What the compat report carries until the families below land is still **§12**, whose element-name pass runs over the same part.
- **What renders today.** A chart part carrying a `c:barChart` (the two clustered families of §3.1), a `c:lineChart` (§3.2's line family, with §8's markers) or a `c:areaChart` (§3.4's area family) is drawn by `Rendlio.Charts.ChartRenderer`: §4's whole pipeline, §5's axes, §6's blanks, §7's colours and text, §9's legend and §10's stacked axis title. A part carrying more than one is the combo of the next bullet: the plots on the first drawable plot's `c:axId` pair are drawn in document order — a bar plot's bars, a line plot's polylines and an area plot's polygons, each over whatever came before it — and a drawable plot on any other pair is §5.1's, which is M4 (W4019). **Its §12 sentence retires**, and each construct §12's table keys on is reported at the status the renderer decided — `rendered` for what it drew, `approximated` or `unsupported` with the code's detail for what it did not; a chart-type element the plan leaves out reports the constructs inside it as well as its own family. Every other family is still §12's: the part keeps **W4021** and every construct in it stays `unsupported`, one family at a time, until the child that draws it lands. The two halves are the same table read twice, and the seam between them is `Rendlio.Layout.IChartFramePainter` — a part no plan consumed keeps §12's sentence, which is also what a chart on an unselected sheet, a frame with no rectangle and a verb that runs no LAYOUT all get (**Open 32 (l)**).
- Combo plots: every supported chart-type child of `c:plotArea` renders in document order. Each chart-type child carries its own `c:axId` pair and renders against **that** pair's axes — a series is bound to an axis group by which chart-type element it sits in, not by anything on the `c:ser` (measured: Excel writes a **second chart-type element**, not a second series in the first, when a series is moved to the secondary axis). Unsupported children → W4002. A plot whose chart-type children resolve to more than one value axis is a secondary-axis plot and renders per **§5.1**.

## 2. Series data extraction (cached values only)

Per `c:ser`: name from `c:tx/c:strRef/c:strCache/c:pt[0]` (fallback `"Series N"`, 1-based); categories from `c:cat` (`c:strRef/c:strCache` or `c:numRef/c:numCache`; `c:multiLvlStrRef` → leaf level only, W4009); values from `c:val/c:numRef/c:numCache` (scatter: `c:xVal`, `c:yVal`). Each cache gives `ptCount` and sparse `c:pt idx` entries; missing idx = blank point. `c:pt/@formatCode` or cache-level `c:formatCode` feeds FS-02. A series with no value cache renders as no-data: it occupies a legend entry and a colour slot but plots nothing; W4001, feature occurrence approximated. If NO series has a cache, axes render with the empty default scale (§5 step 1) and the plot area is empty.

Category count n = max over series of ptCount(cat/val). Category labels: strings from strCache; numCache → formatted per its formatCode; absent c:cat → "1".."n".

## 3. Family geometry

Throughout: plot rect P (left,top,width W,height H). Value→pixel mapping for a vertical value axis: `y(v) = P.bottom − (v − axisMin)/(axisMax − axisMin) × H` (orientation maxMin mirrors). Category slot width `S = W/n` (slots left→right for `barDir=col`, line, area; `barDir=bar`: slots bottom→top, i.e. first category at the BOTTOM, S = H/n, axes swapped; `c:orientation` val maxMin on either axis reverses that axis).

### 3.1 Clustered column/bar (c:barChart, grouping=clustered)

m = series count (including no-data series). `gapWidth` default 150 when the element is absent; `overlap` default 0 when absent. Excel writes both explicitly on a new chart (`gapWidth` 219, `overlap` −27), so the defaults are what its own reader resolves when the element is stripped: **measured on the rig at build 16.0.20326, absent `c:overlap` resolves to 0 and absent `c:gapWidth` to 150** (the unpublished oracle-probe record FS-05-open-1-13 §4). The same measurement fits the formulas below to Excel's drawing of an ordinary clustered column chart and recovers −27% and 219% — the values in the file. With `g = gapWidth/100`, `o = overlap/100`:
1. bar width `b = S / (m − (m−1)·o + g)`.
2. group width `gw = b × (m − (m−1)·o)`; group start within slot i: `x0 = P.left + i·S + (S − gw)/2`.
3. series j bar x: `x_j = x0 + j·b·(1−o)`, width b.
4. bar extent: from `y(clamp(0, axisMin, axisMax))` to `y(clamp(v, axisMin, axisMax))` → FillRect (negative values extend past the zero line). No outline by default; `c:spPr/a:ln` honoured when explicit.
barDir=bar: identical maths on the transposed axes.

**Stacked and percentStacked (M6).** The x maths above is unchanged — measured, not assumed: Excel writes
`c:overlap val="100"` and `c:gapWidth val="150"` for a stacked or percentStacked bar plot, and §3.1(1–3)
evaluated at `o = 1`, `g = 1.5`, m = 3 reproduces the drawn bar width to 0.08 pt and its x to 0.01 pt
(the unpublished oracle-probe record FS-05-m6-families §3.1, §3.3). `o = 1` collapses the m bars of a slot
onto one x, which is what makes a stack a stack.

**`c:overlap` is written for a stacked plot and NOT for a clustered one**, which is a correction to this
section's own paragraph above. The clustered control authored beside the stacked charts — same data, same
route, same run — carries `c:gapWidth val="150"` and **no `c:overlap` at all**, and so does every other
Excel-authored clustered bar chart committed under `spec/fixtures/CHT/`. So this section's "Excel writes
both explicitly on a new chart (`gapWidth` 219, `overlap` −27)" is true of whatever chart RE-1240
measured and **is not true of any Excel-authored clustered bar chart in this tree**. Nothing above depends
on it — the defaults 0 and 150 are what its own reader resolves, measured, and the formulas were fitted
against a drawing rather than against the written numbers — but the sentence is wrong as a general claim
about Excel's writer and the difference is almost certainly the creation route selecting a chart style,
which is **Open 28** (record §3.1). What changes for a stack is the extent:

- **`grouping=stacked`.** A category carries **two independent stacks**: the positive values stack upward
  from the value-axis zero and the negative values stack downward from it, each in `c:order` series order,
  and a series joins the stack of its own sign — so a positive series after a negative one starts at the
  previous *positive* cumulative, not at the running total. Series j's bar runs from `y(c_before)` to
  `y(c_before + v_j)` where `c_before` is the sum of the earlier values **of the same sign** in that
  category. Measured over four categories whose negative sits in a different series in each
  (record §3.3): twelve bars, every height `|v| × unit` to within 0.03 pt.
- **`grouping=percentStacked`.** The same construction over the **fraction** `v_j / Σv` in that category,
  so each category fills the plot exactly. Measured on twelve segments: every one's height is
  `(v_j / Σv) × plotHeight` to within **0.088 pt**, and each category's topmost segment has its top on
  the plot rect's top edge and its bottom segment its bottom on the plot rect's bottom edge, both to
  the printed digit (record §3.7). **The value axis is the fraction 0 … 1 with a `0%` number
  format**, not 0 … 100 with a plain one: Excel writes `<c:numFmt formatCode="0%" sourceLinked="1"/>` on it
  and its own reader resolves `MaximumScale = 1`. The run measured percentStacked over **positive values
  only**, so what a category of mixed signs — or one summing to zero — does is **Open 31** and is not
  written here.
- **A blank point contributes zero and the stack closes up** — the series above it sits directly on the
  series below, and the category's total is the total of the points that are there (record §3.5).
- **The value axis is §5's algorithm over the per-category cumulative extremes**, not over the individual
  values: dMax is the largest positive stack total and dMin the most negative, and §5 steps 1–8 then run
  unchanged. Measured exact on three families and on the signed case (record §3.2) — **on a vertical value
  axis**. On a `barDir="bar"` one the same run measured the unit **one ladder rung coarser** than §5 gives
  (0 … 100 at unit 20 where steps 1–8 give 0 … 90 at unit 10, and 0.2 against 0.1 on the percentStacked
  pair), and §5 carries no width term and no direction term to produce it. That is **Open 27**, and until
  it is settled a horizontal stacked value axis is a **documented deviation** that owes its
  `ReportBuilder` entry at the moment the axis is resolved (FS-00 §3, FS-09) rather than a silent
  difference from the oracle.

Status `rendered`; W4003 is retired at M6 for `c:barChart`, `c:lineChart` and `c:areaChart` and is raised
only by a `c:grouping` outside §3's four.

### 3.2 Line (c:lineChart)

Point x: `x_i = P.left + (i + 0.5)·S` (crossBetween=between default; `midCat`/`crossBetween=midCat` same at M1S). Polyline through numeric points as StrokePath, width 2.25 pt, series colour; `c:smooth val=1` → the curve of **§3.6**. Blanks per §6. Markers per §8 when `c:marker/c:symbol` ≠ none (line-family default: none unless element present; symbol `auto`, and a `c:marker` with no `c:symbol` child, take the per-series cycle in §8). grouping stacked/percentStacked → **§3.1's stacked rules**: vertex i of series j is at
`y(c_before + v_j)` with `c_before` per §3.1, and the polyline joins those vertices. **A stacked line is not
broken into runs by a blank**: measured, the blank point keeps a vertex at the unchanged cumulative and the
series is continuous through it, while §6's `gap` rule does break an *unstacked* line
(the unpublished oracle-probe record FS-05-m6-families §3.5). The marker is still drawn at that vertex.

**At M1 the line family renders** (RE-1163), alone or beside §3.1's bars and §3.4's areas on one axis pair, and its
occurrences are `F-CHT-line` and `F-CHT-markers` at `rendered`. One rule above is applied as it reads
and is worth saying twice: **a run of one numeric point** — a point with a blank on each side under
`gap` — draws no segment and keeps its marker, because §8's markers are per numeric point (**OPEN-35**
(b)). Three arms raise a code from the table below: `c:smooth val="1"`, on a series or on the
`c:lineChart` itself, is drawn with straight segments and raises **W4004** (`F-CHT-smooth`
`approximated` — §3.6's curve is M4); a `stacked` or `percentStacked` plot draws its frame, axes and
legend and not its series (**W4003**, `F-CHT-stacked`, M6); and a symbol §8 does not list is a circle
with **W4014**. What this section and §6–§9 leave unstated for a line plot is **OPEN-35**, and the
two series-level elements FS-05 names nowhere are **OPEN-33** (`c:errBars`) and **OPEN-34**
(`c:trendline`).

### 3.3 Pie (c:pieChart)

First `c:ser` only; extra series → W4006, skipped. Values: **a numeric point plots at its magnitude** — `|v|` — so a negative value takes a slice of the size its magnitude earns and `sum = Σ|v|`; a zero or non-numeric point draws no slice, consumes its colour slot and raises W4008. (Measured on the rig at build 16.0.20326: a pie over 30, −20, 50, 40 draws four slices whose sweeps are those of 30, 20, 50, 40 over Σ = 140, and one over 30, 0, 50, 40 draws three, accent2 absent — the unpublished oracle-probe record FS-05-open-1-13 §7.) Start angle `A0 = firstSliceAng` degrees (default 0) clockwise from 12 o'clock; slice i sweep `θ_i = |v_i|/sum × 360°`, drawn clockwise in point order — measured exact on the same run. Centre = plot rect centre; radius **`r = min(W,H)/2 − 11 pt`**, measured over four chart-area frames from 188 to 402 pt including one taller than it is wide (same record, §7); the fraction-of-`min(W,H)` form this section used to state is not constant across frame sizes. Slice path: MoveTo(centre) → LineTo(arc start) → arc → close, arc split into ≤90° segments each drawn as a cubic Bézier with control-point factor `k = 4/3 × tan(θseg/4)`: for a segment from angle α to α+θseg on radius r, control points are `p0 + k·r·tangent(α)` and `p3 − k·r·tangent(α+θseg)`. Slice colours: per-point cycle (§7) unless `c:dPt/c:spPr` solidFill overrides. Leader lines OUT. `varyColors` default 1 for pie.

**Explosion.** `c:explosion val="N"` (N a percentage, default 0 when absent) appears in two places and they behave differently.

- On the **`c:ser`**, it explodes every slice. The auto radius shrinks so the exploded figure occupies the radius the unexploded chart would have used: `r = r_auto / (1 + N/100)`, where `r_auto` is §3.3's auto radius (`min(W,H)/2 − 11 pt`; the explosion run was measured before that radius was, and its fit is a ratio against whatever `r_auto` is, so it is unaffected). Each slice's apex then moves `(N/100) × r` along its own mid-angle ray — mid-angle = `A0 + Σ(earlier sweeps) + θ_i/2`, measured clockwise from 12 o'clock — and the whole slice translates with it; the sweep angles are unchanged. Measured at N = 10, 25 and 50 against `r_auto` 99.03 pt: radii 90.03, 79.23, 66.03 (products 99.03, 99.04, 99.05) and apex displacements matching `(N/100)·r` in both coordinates to 0.01 pt.
- On a **`c:dPt`** (beside its `c:idx`), it explodes that one slice, and **the radius is not reduced**. The offset is NOT `(N/100) × r`: measured at N = 25 with `r` 99.03 pt, the slice moved 10.88 pt where that rule predicts 24.76. Until **Open 21** settles it, a per-point `c:explosion` is rendered with the slice offset `min((N/100) × r, d)` where `d` is the distance from the slice's outermost point to the chart-area edge along the mid-angle ray, and the occurrence is reported `approximated` with **W4007**.

`c:firstSliceAng` and the per-point offset compose: explosion moves the slice, it does not rotate it.

At **M1S** neither arm is drawn: `c:explosion` → rendered unexploded, **W4007**, `approximated`. At M4 the series-level arm above is `rendered` and raises nothing; the per-point arm is `approximated` and keeps W4007 until Open 21 settles its offset. W4007 is therefore not retired at M4 — it is the M1S arm's code and the per-point arm's code both.

### 3.4 Area (c:areaChart, grouping=standard)

Same x positions as line. Baseline `yb = y(clamp(0, axisMin, axisMax))`. For each contiguous run of numeric points (gaps split runs, §6): FillPath polygon (x_first,yb) → (x_i, y(v_i))… → (x_last,yb) → close, fill = series colour at 100% (later series paint over earlier). Outline: none by default.

**At M1 the area family renders** (RE-1163), alone or beside §3.1's bars and §3.2's lines on one axis pair, and its
occurrence is `F-CHT-area` at `rendered`. Two consequences of the rule above are applied as they read
and are worth saying once: **a run whose polygon encloses no area draws nothing** — a run of one
numeric point, `(x, yb) → (x, y) → (x, yb)`, which is what a point with a blank on each side is under
`gap`, and a run lying along the baseline — so no op is emitted for either; and **a run that crosses
the baseline is a figure of two lobes**, one either side of `yb`, each enclosed once and each filled.
§6's `span` is a gap for this family, and a stacked or percentStacked area plot draws its frame, axes
and legend and not its series (**W4003**, `F-CHT-stacked` — the M6 rule below). What this section and §6–§9
leave unstated for an area plot — an outline the series states, an area plot sharing a category
axis with a scatter plot, the series index across a combo, a value far outside the axis,
`c:varyColors`, a point's own fill, an area on a `barDir="bar"` pair, where the value axis sits
when §3's preamble reverses the category axis, and a series fill stated as `a:noFill` — is
**OPEN-37**.

**Stacked and percentStacked (M6) — and area stacks differently from bar.** A stacked area's baseline is the
**signed running sum** of the earlier series in `c:order` order: series j's polygon runs between
`y(Σ_{k<j} v_k)` and `y(Σ_{k≤j} v_k)`, signs included, so a negative value pulls the whole stack down rather
than starting a second stack. That is **not** §3.1's two-stack rule, and the difference is measured rather
than reasoned: the same three series over the same four categories give a value axis of −30 … 50 on a
stacked column and −30 … 40 on a stacked area, and every polygon vertex of the area chart lands on the
signed running sum to within 0.1 pt (the unpublished oracle-probe record FS-05-m6-families §3.4). `percentStacked`
is the same construction over the fraction `v_j / Σv`, with §3.1's **Open 31** covering mixed signs and a
zero sum here too. A blank contributes zero, as in §3.1.

### 3.5 Scatter (c:scatterChart)

`c:scatterStyle` val: `marker`/`none` → markers only; `lineMarker` → line + markers; `line` → line only; `smooth`/`smoothMarker` → the curve of **§3.6** through the same points. X from `c:xVal` numCache; strCache or missing → ordinal 1..n, W4009. Y from `c:yVal`. Both axes are value axes scaled per §5 **including its step-3 include-zero**, which was measured on both of them: on the value axis over the fifteen-case matrix, and on the x axis Excel derives from a text column (ordinal 1 … n), where applying step 3 reproduces all fifteen readings (0 … 4.5 at unit 0.5 for four points) and withholding it reproduces one (the unpublished oracle-probe record FS-05-open-1-13 §8). A scatter with **numeric** x was not authored, so that x axis takes the same rule by this section's reading of those fifteen rather than by measurement (record §16 (10)). Points sorted by document idx (not by x). Line width 2.25 pt; markers per §8, size 5. §8's `auto` cycle was measured on the **line** family only; a scatter chart's `auto` was not put to the rig, so a scatter series whose symbol is `auto`/absent takes the same cycle by this section's decision rather than by measurement (the unpublished oracle-probe record FS-05-open-1-13 §16).

### 3.6 Smoothed curves (c:smooth, smooth scatterStyles)

A smoothed series is drawn as a **uniform Catmull-Rom spline through every plotted point**, emitted as one cubic Bézier per interval. For plotted points `P_0 … P_n` in the order §3.2/§3.5 give them, the segment from `P_i` to `P_i+1` is a CurveTo whose control points are

```
C1 = P_i   + (P_i+1 − P_i−1) / 6
C2 = P_i+1 − (P_i+2 − P_i)   / 6
```

with the ends closed by **reflection** — `P_−1 = 2·P_0 − P_1` and `P_n+1 = 2·P_n − P_n−1`, which is the same as `C1 = P_0 + (P_1 − P_0)/3` on the first segment and `C2 = P_n − (P_n − P_n−1)/3` on the last.

Three properties of that rule are measured rather than assumed, and an implementation that gets any of them wrong still looks plausible:

- **The parameter is the point INDEX, not the x distance and not the chord length.** The divisor is 6 whatever the spacing: measured on a scatter whose x values are 1, 1.5, 4, 4.4, 9, 12, the control points are still `(P_i+1 − P_i−1)/6`, predicted against measured to 0.00 pt.
- **The curve interpolates every point**, so markers (§8) sit **on** it and the smoothed and straight renderings share their vertices (measured within 0.05 pt).
- **The tension is the classic ⅙**, not a tunable — fitted independently in x and in y as 1/6.00, 1/5.93, 1/5.99, 1/6.03.

The curve is a StrokePath at the series width and colour, clipped to the plot rect like any other series geometry (§4.7). Blanks split the run exactly as §6 splits a straight polyline, and each run is smoothed on its own points alone. Status `rendered`; W4004 is retired at M4 and is raised only by the M1S arm.

### 3.7 Doughnut (c:doughnutChart) — M6

A doughnut is §3.3's pie with a hole and, when more than one series is cached, one **ring** per series.
Every constant is measured on the rig at build 16.0.20326.20144
(the unpublished oracle-probe record FS-05-m6-families §4).

- **Sweeps and start angle are §3.3's, unchanged.** `A₀ = c:firstSliceAng` degrees (default 0) clockwise
  from 12 o'clock, slice i sweep `|v_i|/Σ|v_i| × 360°` in point order, arcs built as §3.3 builds them.
  Measured at `firstSliceAng` 90: sector boundaries 90°, 216°, 306°, 25.2°, 90°, exact.
- **`c:holeSize` is a percentage of the OUTER radius**, default **50** — Excel writes the element on every
  doughnut it saves, so the default is what its own reader resolves when it is stripped, and the geometry
  is `r_inner = holeSize/100 × r_outer`. Measured at 50 → 49.52 pt and 25 → 24.76 pt against `r_outer`
  99.03 pt, exact to 0.01 pt on both.
- **Rings are equal width and series 1 is the innermost.** With m cached series the annulus
  `r_inner … r_outer` is divided into **m equal-width rings**; series j occupies ring j counting outward
  from the hole. Measured on two series: bands 57.26, 85.89, 114.52 pt — two rings of 28.63 pt — with the
  inner one carrying series 1's sweeps (126°, 90°, 79.2°, 64.8°) and the outer one series 2's (36°, 144°,
  108°, 72°).
- `r_outer`, the centre, the per-point colour cycle, `varyColors` (Excel writes `1`), a zero or
  non-numeric point and a negative point all follow §3.3. `c:explosion` on a doughnut was **not** measured
  and takes §3.3's arms with W4007 unchanged.

Status `rendered`; a doughnut raises nothing of its own.

### 3.8 Radar (c:radarChart) — M6

A polar plot on **one** shared radial value axis, n spokes for n categories. Measured exact on six
vertices (the unpublished oracle-probe record FS-05-m6-families §5).

- **The plot rect is square** and the centre is its centre; `r_max` is half its side. Measured: plot
  177.90 × 177.90 pt, centre (239.6, 232.7), `r_max` 89.0 pt.
- **Category i sits on the spoke at `i × 360°/n` clockwise from 12 o'clock**, at radius
  `(v_i − axisMin)/(axisMax − axisMin) × r_max`. The value axis is §5's, computed over the union of the
  series. Measured over six categories at 60° apart, worst residual **0.1 pt**.
- **The series is a CLOSED path** through the n vertices — vertex n−1 joins vertex 0.
- **`c:radarStyle`**: `marker` and `standard` both draw the closed polyline as a StrokePath, with markers
  per §8 when `c:marker/c:symbol` is not `none`; **`filled`** draws it as a FillPath in the series colour
  with no outline. Note that this build writes **`marker`, not `standard`, for an unmarked radar**, and
  suppresses the symbol instead (`<c:symbol val="none"/>`) — so `standard` is reached by other writers and
  takes the same geometry by this section's reading rather than by measurement.
- **Major gridlines are regular n-gons, not circles**: one closed n-sided polygon per major unit, each
  vertex on a spoke at that unit's radius, at §5's gridline width and colour. Measured: a 30-segment path
  — five hexagons — in the axis grey.
- **The category axis is the n spokes**, each a segment from the centre to `r_max`, at the axis colour.
  Category labels are placed just outside each spoke's tip.

Status `rendered`.

### 3.9 Stock (c:stockChart) — M6

A stock plot binds **series roles by position**, not by name: the last series is the close, the two before
it are the high and the low, and an earlier one is the open. Measured over all four layouts Excel offers
(the unpublished oracle-probe record FS-05-m6-families §8).

| series count in the `c:stockChart` | `c:idx` order |
|---|---|
| 3 | high, low, close |
| 4 | open, high, low, close |

A **volume** column is not part of the `c:stockChart` at all: Excel writes it as a separate `c:barChart`
child on its own `c:axId` pair, so a `vhlc`/`vohlc` workbook is a **combo with four axis elements** and
renders per §5.1 like any other secondary-axis plot.

- Category x is §3.2's `x_i = P.left + (i + 0.5)·S`. The value axis is §5's, unchanged — measured
  0 … 40 at unit 5 where §5 steps 1–8 predict 0 … 40 at unit 5.
- **`c:hiLowLines`**: one StrokePath per category at `x_i` from `y(high)` to `y(low)`, **1.00 pt**, in the
  element's own `c:spPr` colour (Excel writes none; the line drawn is black).
- **`c:upDownBars`**: one FillRect per category spanning `y(open)` … `y(close)`, centred on `x_i`, of
  width `b = S / (1 + gapWidth/100)` from the element's own `c:gapWidth` (default 150) — §3.1(1) at m = 1,
  o = 0. Measured 22.5 pt against 22.53 predicted. **`c:upBars` is the fill for close > open and
  `c:downBars` for close < open**; the fills Excel draws when neither carries a `c:spPr` are
  sRGB(249,249,249) and sRGB(63,63,63), both outlined 1.00 pt black. The direction is decided by close
  against **open in the same category**, never against the previous category.
- The close series carries a marker per §8 when the layout has no up/down bars — Excel writes
  `<c:symbol val="dot"/><c:size val="3"/>` for it — and `none` otherwise. Every other series is written
  `none` and draws no marker; the high and low series contribute their values to the hi-lo line and
  nothing else.

Status `rendered`.

### 3.10 The M6 families that stay unsupported, and the measurement that decides each

Five constructs are **detected and not drawn** — W4002, occurrence `unsupported` — and each refusal is a
measured fact rather than a scope call. The record is
the unpublished oracle-probe record FS-05-m6-families.

- **`c:surfaceChart` / `c:surface3DChart`, and `c:bar3DChart` / `c:line3DChart` / `c:pie3DChart` /
  `c:area3DChart`.** **Excel's own PDF export draws the plot of every one of them as a single placed
  bitmap.** Measured as an image census over all 44 pages of the M6 run: `stacked-groupings`,
  `doughnut-ofpie`, `radar`, `bubble`, `stock` and the chartEx plans carry **zero** placed images between
  them, while every `surface` page and every `view3d` page carries **exactly one**, whose rectangle is the
  plot area. The chart-area fill and border, the axis tick marks, the legend swatches and every text run
  stay vector; the surface body and its colour bands, the 3-D columns, the pie sectors, the floor, both
  walls and the gridlines drawn on them are all inside the bitmap (record §7.1). Two things follow, and
  both are this section's reason: the module's purpose line — "no raster" — has nothing to match, and the
  **oracle itself yields no vector geometry to measure a projection against**, so the alternative this
  milestone weighed (render Excel's projection from a measured formula) has no measurement available to
  it. The `c:view3D` the file states (`rotX`, `rotY`, `rAngAx`, and a `c:perspective` Excel leaves absent
  at its default 30) is read into the model per §1 and rendered from by nothing. Re-openable against a
  different export path — record §10 (6).
- **`c:ofPieChart`.** The file states `c:ofPieType`, `c:splitType`/`c:splitPos`, `c:secondPieSize` and
  `c:gapWidth`, and **states nothing about the layout**: neither plot's centre, neither radius, the
  position of the combined *Other* wedge in the point order, and the endpoints of the `c:serLines`
  connectors are all Excel's own (record §4.5). One frame cannot recover a two-plot layout law and none
  is inferred — **Open 30**.
- **`c:bubbleChart`.** Half of it is measured exactly and the half a renderer needs is not. The
  size→radius law is `r = r_max × √(|s|/max|s|)` when `c:sizeRepresents` is absent (area, the default)
  and `r = r_max × (|s|/max|s|)` when it is `w`, confirmed on two data sets; a negative size plots at
  `|s|` in an unfilled hatched style when `c:showNegBubbles` is 1. But **`r_max` is not a function of
  `c:bubbleScale` alone** — 50, 100 and 200 give 15.72, 27.82 and 45.20 pt — and Excel inflates both
  value axes beyond §5's scale to make room for the bubbles, so the radius law has no scale to multiply
  (record §6.3). **Open 29**.
- **A `chartEx` part** (`cx:chartSpace`), all seven kinds. The part names a `cx:series/@layoutId` —
  `treemap`, `sunburst`, `clusteredColumn` for a histogram or a Pareto, `boxWhisker`, `waterfall`,
  `funnel` — and at most one **policy** flag beside it: `cx:binning/@intervalClosed`,
  `cx:statistics/@quartileMethod`, an empty `cx:subtotals`, a `catScaling/@gapWidth`. **No bin edge, no
  bin count, no quartile, no tile rectangle, no arc angle and no running base appears anywhere in the
  part**, and unlike ChartML there is no cached result to read: `cx:chartData` holds the **source** values
  and nothing else (record §9). Drawing one therefore means re-implementing Excel's binning, quartile,
  squarify and layout algorithms, which is the inference FS-00 §3 forbids. Measured over all seven kinds
  Excel offers; the committed evidence is `CHT/chartex`.


## 4. Layout pipeline

1. `rect_chart = frameRect`. Paint chart-area fill (default theme bg1) and border (default 0.75 pt sRGB(217,217,217), measured — §7); `c:roundedCorners` ignored (square, W4018-class info). Inner rect = rect_chart inset 6 pt on all sides. **The 6 pt is not measured**: every axis-bearing page the rig exported carries a title and a legend, so the plot's inset from the chart area is the sum of this inset and the reserves of steps 2–4 and the run could not separate them (the unpublished oracle-probe record FS-05-open-1-13 §16).
2. Title: shown if `c:title` present, or `autoTitleDeleted=0` and exactly one series with a name (title = that name). Text from `c:title/c:tx/c:rich` runs, else the auto name. Font default 14 pt (§7). Wrap to inner width; reserve top band `h = wrappedTextHeight + 6 pt`; title centred horizontally in the band; inner.top += h.
3. Legend (`c:legend`, default position `r` — measured on the rig at build 16.0.20326 by stripping `c:legendPos` and reading back `xlLegendPositionRight`; `c:overlay` default 0, whose effect is measured as "no reserve, plot at full width"): entry list per §9. Reserve (overlay=0): pos r/l → width `min(maxEntryWidth + 8 pt, 0.30 × inner.width)` on the right/left; pos t/b → height `min(rowsHeight + 4 pt, 0.30 × inner.height)` top/bottom; pos tr → same reserve as r, legend box anchored to the top of the band. overlay=1 → no reserve; drawn last over the plot.
4. Axis reserves (axis-based families; pie skips 4–6): bottom band = category label height (font line height = 1.2 × size; only horizontal labels at M1S) + 2 pt gap + 2.25 pt tick; left band = max formatted value-label width + 2 pt + 2.25 pt tick. Axis titles add one line height + 2 pt each (category: below bottom band; value: left of left band, vertical text per §10). `c:delete val=1` on an axis → its line/ticks/labels are omitted but its reserve is dropped and its scale still computed.
5. `rect_plot` = remaining rect, unless `c:plotArea/c:layout/c:manualLayout` overrides it — **§4.5**.
6. Compute axis scales (§5); draw plot-area fill (default none), major gridlines (§5), axis lines and ticks, axis labels (§5), axis titles.
7. Draw series geometry (§3) wrapped in Save → ClipRect(rect_plot) → ops → Restore. Paint order: chart fill → plot fill → gridlines → series (document order; within bar family, series back-to-front = document order) → axis lines/ticks/labels → title → legend.
8. Data labels — **§4.8**.

### 4.5 Manual plot-area layout (c:manualLayout)

`c:plotArea/c:layout/c:manualLayout` replaces step 5's computed rectangle. Its `c:x`, `c:y`, `c:w`, `c:h` are fractions **of the chart area** — `rect_chart` from step 1, not the inner rect and not the remaining rect — with `c:x`/`c:w` against its width and `c:y`/`c:h` against its height; `c:x` and `c:y` are offsets from the chart area's **top-left corner**.

That the denominator is the chart area is measured, not assumed: the same absolute 26.20 pt inset was authored at a 360 pt and a 540 pt frame and Excel wrote `c:x` 0.0718681 and 0.0479121 respectively, each of which is 26.20 pt of its own chart area.

`c:layoutTarget` decides **which** rectangle the four fractions describe:

| `c:layoutTarget` | the rectangle is | what the engine does |
|---|---|---|
| `inner` | `rect_plot` itself — the axis box, excluding the axis-label bands | use it directly; step 4's reserves are **not** subtracted again, and the axis labels are drawn in bands *outside* it, laid out per step 4 against this rectangle's edges |
| absent (`outer`) | the plot area **including** its axis-label bands | subtract step 4's reserves from it to get `rect_plot` — which is **not** what Excel was measured to do; see below |

Excel writes `c:xMode`/`c:yMode` `edge` (the only mode this milestone honours) and writes no `c:wMode`/`c:hMode`. A `c:manualLayout` on any other `c:layout` — a title's, a legend's — is not this rule and is ignored.

A manual rectangle is used as given even when it overflows the chart area or leaves no room for the axis bands; it is not clamped.

**The two arms do not have the same status, because only one of them is measured to the digit.** The `inner` arm is `rendered`: the fractions land the axis box exactly, at both frame widths, on every edge. The `outer` arm is **`approximated`, and keeps W4005**. On the one `outer` sheet probed, the fractions predict a top edge at 133.52 pt and the drawn axis box's top is 139.62 — a **6.10 pt** overhang that step 4 has no reserve for. Its left (20.87) and bottom (19.96) insets are the value- and category-label bands step 4 does reserve, and the right edges coincide to 0.01 pt; the top term alone is unaccounted for. One sample cannot tell whether that 6.10 is half a label's height, a fixed pad, or something else, so this section states no rule for it: the engine subtracts step 4's reserves as the table says, lands the top edge short by that overhang, and **reports the occurrence** rather than leaving the deviation silent (FS-00 §7). **Open 24** carries the measurement that would close it.

### 4.8 Data labels

Read from `c:dLbls`: on a `c:ser` it governs that series, on a chart-type element it governs every series in it, and a `c:dLbl` (keyed by `c:idx`) overrides both for one point. A `c:dLbls` whose **direct** child is `c:delete val="1"` requests nothing.

**What is shown.** The `c:showVal`, `c:showCatName`, `c:showSerName`, `c:showPercent`, `c:showLegendKey` flags, each default `0` when its element is absent. Excel writes all five explicitly, and for a label added with no further instruction writes `c:showVal val="1"` and the rest `0` — **on every family, pie included**: the default label is the **value alone**, not the category name and not a percentage. **A label of more than one part is not measured by this project**: every probe chart showed the value alone, so neither `c:separator`’s default nor the order the parts are concatenated in is settled here — **Open 23**, with the documented fallback of one part per label in the element order above, joined by `", "`, reported `approximated` with **W4013**.

**Number format.** `c:dLbls/c:numFmt/@formatCode` when present; `@sourceLinked="1"`, or the element absent, → the **cached value's** `c:formatCode` (§2), else General. Excel writes no `c:numFmt` at all for an ordinary label, so the absent case is the common one: measured, a series whose cells carry `$#,##0.00` produced no `c:numFmt` and labels reading `$1,234.50`. Formatting goes through the FS-02 engine like every other number.

**Text.** 10 pt, theme minor latin, sRGB(89,89,89) per §7, overridable by `c:txPr`. No fill and no border by default.

**Position.** `c:dLblPos` carries the token; **Excel writes no `c:dLblPos` for a default label**, so the per-family default below is what an absent element means:

| family | default | tokens measured on that family |
|---|---|---|
| clustered column, clustered bar | `outEnd` | `outEnd`, `inEnd`, `ctr`, `inBase` |
| line, XY scatter | **`r`** | `r`, `l`, `t`, `b` |
| pie | `bestFit` | `bestFit` |
| area | `ctr` | the default only |

The right-hand column is what this project set and measured, not the schema's enumeration. A token the placement table below gives no row for **on that family** — `inBase` on a line, say — is not invented: the family default is used, and the occurrence is reported `approximated` with **W4013**.

The label is placed against its own shape, with the anchor below and the text **centred on the anchor's cross-axis** unless the row says otherwise. Offsets are the **text baseline** — what an IR `TextRun` is positioned by — measured at the default 10 pt label font (exported at 9.96 pt); whether they scale with font size is **Open 22**.

| family | token | anchor | placement |
|---|---|---|---|
| column | `outEnd` | bar's top edge, x-centred | baseline **7.32 pt above** it |
| column | `inEnd` | bar's top edge, x-centred | baseline **13.87 pt below** it |
| column | `ctr` | midpoint of top and base, x-centred | baseline **3.30 pt below** it |
| column | `inBase` | bar's base, x-centred | baseline **7.29 pt above** it |
| bar | `outEnd` | bar's end, y-centred on the bar | text's **left edge 6.1 pt beyond** the end, baseline **3.30 pt below** the bar's centre |
| line, scatter | `r` | the data point | text's **left edge 10.6 pt right**, baseline **3.28 pt below** |
| line, scatter | `l` | the data point | text's **right edge 10.6 pt left**, baseline **3.28 pt below** |
| line, scatter | `t` | the data point, x-centred | baseline **11.83 pt above** |
| line, scatter | `b` | the data point, x-centred | baseline **18.38 pt below** |
| area | `ctr` | midpoint between the point's value and the axis baseline, x-centred on the point | baseline **3.30 pt below** it |

`inEnd`/`inBase`/`ctr` on a bar or column are transposed with the family (§3.1); on a `barDir=bar` chart "top edge" is the bar's far end.

**What is not decided here.** Pie `bestFit` has no closed form this project has measured — four slices do not admit one radius (**Open 17**). Until it lands, a `bestFit` label is placed at its slice's mid-angle ray at **0.84 × r** from the centre, centred on that point, and the occurrence is reported `approximated` with **W4013**. That 0.84 is the mean of the four measured `d/r` (0.8351, 0.8208, 0.8754, 0.8416 → 0.8432, record §3.7) — the centre of the measured spread, chosen as a fallback, not a rule recovered from Excel; the spread of ±0.03 `r` about it is why the occurrence is reported at all. Overlapping labels are drawn where the table puts them, overlapping, and are neither moved nor dropped (**Open 18**) — no code, because nothing is omitted and the position is the one this section states. `c:showLeaderLines val="1"` is a different case: a leader line the file asks for is **not drawn** (**Open 19**), which omits something the file requested, so that occurrence is reported `approximated` with **W4013** rather than silently — FS-00 §7. With the flag `0`, or absent, nothing is owed and nothing is reported, which is the M1S "Leader lines OUT" of §3.3 unchanged. A label the engine places outside the chart area is clipped by it, not moved.

## 5. Axes

Value-axis auto scale — given plotted numeric data (union over all rendered series on the axis) dMin, dMax:
1. No data → axisMin 0, axisMax 1, unit **0.1**; go to step 8. (Measured: data that is all zeros gives 0 … 1 at unit 0.1 on all three families — the unpublished oracle-probe record FS-05-open-1-13 §8.)
2. If dMin == dMax == v: dMin = min(0, v); dMax = max(0, v) — the single value is expanded **to zero**, not symmetrically about itself. (Measured: v = 7 → 0 … 8 at unit 1; v = 1500 → 0 … 1600 at unit 200; a single point of 42 → 0 … 45 at unit 5; v = 0 → step 1's empty scale. A single **negative** value was not put to the rig, so the `min`/`max` form is this section's reading of the three positive cases and the zero one — record §16.)
3. Include-zero, on **every** family: if dMin > 0 → dMin = 0; if dMax < 0 → dMax = 0. The earlier "bar/column/area only; line/scatter never" is **measured false** — withholding the step from line and scatter reproduces 33 of the rig's 45 readings where applying it to all three reproduces 42, and it is this step that puts `0 … 45` under data of 10 … 40 and `−45 … 0` over data of −40 … −10 on a scatter exactly as on a column (the unpublished oracle-probe record FS-05-open-1-13 §8). **One case refutes the forced zero itself**, on all three families at once: `positive-offset` (1010 … 1040) measured 995 … 1045 on column and line and 1005 … 1045 on scatter, where this section as written gives 0 … 1200 at unit 200. What separates that case from the fourteen that do start at zero is a ratio of dMin to the span, and one case is not enough to write it: it is **not inferred here**. Until RE-1314's matrix settles it, M1S forces the zero and a positive dataset standing far above it is a **documented deviation** of this step rather than faithful rendering (record §8 and §16 (3)). **The `ReportBuilder` entry that deviation owes is owed with the threshold, and deliberately not added here.** FS-00 §3 and FS-09 §6 make every deviation an entry at the moment of decision, and the Warning-codes table below carries no code for this one — because at the moment of decision the engine cannot yet tell the deviating case from the fourteen the rig measured to be faithful, and a code that fired on every axis this step pulls to zero would report a deviation on all fifteen. The measurement and the entry it obliges are one item, and RE-1314 carries both.
4. Pad: `pad = 0.05 × (dMax − dMin)`; if dMin ≠ 0 → dMin −= pad; if dMax ≠ 0 → dMax += pad. **Measured: the 0.05 fraction is Excel's**, confirmed on the high end in every row of the rig's fifteen-case matrix. The span it multiplies is the one step 3 leaves, not the raw data's: data of 10 … 40 pads from the zero step 3 forced, 40 → **42** → 45 at unit 5; 480 000 → 504 000 → 600 000 at unit 100 000; 0.004 → 0.0042 → 0.0045 at unit 0.0005. Reading the fraction over the raw span instead reproduces 39 of the 45 readings against this order's 42 — it breaks `huge` on all three families — so the step order here is measured, not stylistic (the unpublished oracle-probe record FS-05-open-1-13 §8).
5. Unit ladder: `span = dMax − dMin`; `rough = span/10`; `k = floor(log10(rough))`; `f = rough/10^k`; `u = (f ≤ 1 ? 1 : f ≤ 2 ? 2 : f ≤ 5 ? 5 : 10) × 10^k` — the smallest ladder unit that cuts the padded span into **ten** parts or fewer. **Measured: the divisor is ten, not five.** Steps 1–7 as written here reproduce Excel's minimum, maximum and unit together on **42 of the rig's 45 readings** (fifteen data cases × three families), the three exceptions being step 3's `positive-offset` deviation above; the same replay with `rough = span/5` reproduces **21**, landing one ladder rung high wherever it differs. Every major unit Excel chose is on the {1, 2, 5} × 10^k ladder (0.0005, 0.1, 1, 5, 10, 200, 100 000). Record §8 carries the matrix; the driver beside it prints the replay and every count in it, this section's and the three readings it displaces.
6. Snap: `axisMin = floor(dMin/u)×u`; `axisMax = ceil(dMax/u)×u`; divisions `d = (axisMax − axisMin)/u`.
7. While d > 10: u = next ladder step up ({1,2,5}×10^k sequence), re-snap. **There is no lower clause.** Step 5 leaves u below 2.5 × rough, so `span/u > 4` and hence `d ≥ 5` before any snap widens it: the measured band **5–10** — ten divisions for 0 … 47, 0 … 95 and the empty scale, five the smallest, at 0 … 25 — falls out of step 5 rather than being imposed here, and the `while d < 5` clause this section used to carry fired on none of the fifteen cases when the driver replayed it (record §8). The band is **not** 4–9, which this section assumed before the rig ran.
8. Explicit `c:scaling/c:min`, `c:max`, `c:majorUnit` each override their computed value (others recomputed around them). `c:logBase` → linear scale used, W4016, occurrence unsupported. `c:orientation maxMin` flips the mapping.
Major ticks at axisMin + i·u; tick marks per `c:majorTickMark`, whose **default when the element is absent is `cross`** — measured on the rig at build 16.0.20326 by stripping the element and reading back `xlTickMarkCross`, drawn as a rule 5.63 pt long across the axis line in the axis colour (same record, §12); `out` / `in` / `none` honoured literally; **`out`'s 2.25 pt outward length is unmeasured** — the rig read the absent-element default and never authored an explicit tick mark to draw (record §16 (9)). Minor ticks/gridlines not rendered (W4011, approximated if present). Major gridlines: when `c:majorGridlines` present — Line ops across the plot at each tick, 0.75 pt sRGB(217,217,217). Labels: each tick value formatted per §6-numFmt, font §7, right-aligned 2 pt left of tick (or below for horizontal value axis).

Category axis: line along the plot edge at the value-axis zero crossing (crosses autoZero; if 0 outside [axisMin,axisMax], the edge nearest zero). Tick marks at slot boundaries (crossBetween=between). Labels centred per slot, drawn in the reserved band; when the axis line is interior (negative bars) labels remain in the band adjacent to the plot edge. Label skipping: `maxLabelWidth` = widest label at axis font + 4 pt; `N = ceil(n × maxLabelWidth / axisLengthPt)`; render labels where `i mod N == 0`; explicit `c:tickLblSkip`/`c:tickMarkSkip` override. `c:dateAx` → **§5.2**.

At M1S the axis is treated as a category axis, W4017, approximated — and **W4017 is earned rather than precautionary**. Measured on the rig at build 16.0.20326 (the unpublished oracle-probe record FS-05-open-1-13 §10): for a date column Excel chooses `c:dateAx` of its own accord, writes `c:baseTimeUnit val="days"` and `c:auto val="1"`, and writes **no `c:tickLblSkip` and no `c:tickMarkSkip` at all** — so the skip elements are not the carrier of its label density and the formula above cannot reproduce it. Over thirty points three days apart Excel drew thirteen labels **seven days** apart, on a time grid that eleven of them share with no data point, and rotated them. The category-axis treatment therefore puts the labels in visibly different places, which is exactly what W4017 says.

Axis number formats: `c:numFmt @sourceLinked=1` (or element absent) → formatCode of the first cached point that has one, else General; explicit `@formatCode` → used directly. All formatting through the FS-02 engine, workbook locale rules.

### 5.1 Secondary value axes

A plot whose chart-type children (§1) resolve to more than one `c:valAx` has a **secondary axis group**. Every axis is found through the `c:axId`/`c:crossAx` graph, never by document order or by count: the pair named on a chart-type element is that element's axes, and the series in it plot against those.

The **primary** group is the one whose value axis carries `c:crosses val="autoZero"` (Excel writes `axPos="l"` for it); the **secondary** is the one whose value axis carries `c:crosses val="max"` (Excel writes `axPos="r"`). `c:crosses`, not `c:axPos`, is what places it: `max` puts the axis at the **maximum end of the category axis it crosses**, which is the right-hand edge for the left-to-right category axis this was measured on (a column plot and a line plot). The transposed case follows §3’s transposition like every other axis rule here and was **not** measured: a `barDir=bar` secondary pair is placed by the same rule applied to that chart’s own category direction. An explicit `c:crossesAt` places the axis at that value on the crossed axis instead.

- **Each value axis is scaled independently**, by §5's algorithm over **only the series bound to it** — including the include-zero rule of step 3, judged per axis by the families plotted on that axis. Measured: series of 7…19 and 800…2100 on one chart produced 0…20 and 0…2500.
- **Gridlines come from the primary only.** `c:majorGridlines` is honoured wherever it appears, and Excel writes it on the primary value axis alone; a secondary axis that does carry it draws its own gridlines at its own ticks.
- **Tick labels** sit outside the plot on the axis's own side (`c:tickLblPos` default `nextTo`), and step 4 reserves a band for the secondary axis on its side exactly as it does for the primary.
- **The secondary group's category axis is normally deleted.** Excel writes a second `c:catAx` with `c:delete val="1"`; §4.4's rule applies unchanged — no line, no ticks, no labels, no reserve, and its scale still computed. The category slots of the two groups coincide, so both groups share one set of slots: a secondary-group series plots at the same `x_i` as a primary-group one.

W4019 is retired at M4: a series on a secondary axis is `rendered`.

### 5.2 Date axis (c:dateAx)

`c:dateAx` is a **value axis over serial dates**, not a category axis. Its cached category values are date serials (FS-02's epoch rules); the axis spans `[min, max]` of them and a point is placed at its serial's position on that span. A gap in the dates is therefore drawn **to scale**, not closed up — measured: points at 1, 2, 3, 10, 11, 12 January placed the seven-day gap at 153.6 pt against 21.94 pt per day.

- **`c:baseTimeUnit`** (`days`, `months`, `years`) is the unit the axis steps in; Excel writes it always and chooses it from the data's span when the user did not. Absent → `days`.
- **`c:majorUnit` with `c:majorTimeUnit`** gives the major step explicitly. Both absent (which is what Excel writes for an automatic axis) → the step is **one base time unit**, widened by the §5 ladder over the count of units only if the labels would not fit.
- **Ticks and labels are per base time unit across the whole span, not per data point.** Measured: six points spanning twelve days produced **twelve** date labels, one for each day, including the six days carrying no point.
- With `c:baseTimeUnit val="months"` (or `years`) the step is an **equal calendar month**, not an equal number of days: measured over month ends whose serial gaps are 29, 31, 30, 31 and 30 days, the pitch was 44.82–44.88 pt, a spread of 0.2% where an equal-days scale spreads by 7%.
- **Labels** are formatted from `c:numFmt` — `@sourceLinked="1"` or absent → the cached value's `formatCode`, which for dates is the cell's own date format — through FS-02. `c:lblOffset` (default 100, a percentage of the label height) and `c:auto` are read and do not change placement at this milestone.
- `c:delete val="1"` drops the axis's line, ticks, labels and reserve and keeps its scale, exactly as §4.4 says for every axis.

Excel selects a date axis on its own for date-formatted categories; `c:auto val="1"` records that it chose, `0` that it was told, and the two produce identical geometry. **A `c:dateAx` whose cached categories are not numeric** is not a time scale: it falls back to §5's category-axis rules, W4017, `approximated`. W4017 is otherwise retired at M4.

Excel rotates date labels rather than thinning them when they do not fit; this engine has no rotation op (§10), so it applies the category axis's **label-skipping** formula to the tick sequence instead and reports the occurrence `approximated` with **W4010** — **Open 20**.

## 6. Blanks and no-data

`c:dispBlanksAs` (chart-level, default `gap`): `gap` → point omitted; line/scatter polylines break into runs; area polygons split per run; bar slot empty; pie slice skipped. `zero` → value 0 substituted. `span` (line/scatter only) → straight segment connects the numeric neighbours (rendered at M1S); for other families treated as gap. Error cached values are treated as blank points.

## 7. Colours, fonts, defaults

Series colour cycle (also per-point when varyColors applies: pie always; other families when `c:varyColors val=1` and m == 1): index j → `k = j mod 6`, base = theme accent(k+1); `r = floor(j/6) mod 3` selects a **luminance transform in HSL**, applied to the accent's sRGB values with no linearisation, keeping hue and saturation and rounding each channel to the nearest integer (cycle period 18):

| r | series (1-based) | transform | Excel writes |
|---|---|---|---|
| 0 | 1–6 | base accent unchanged | nothing (the chart style part supplies it) |
| 1 | 7–12 | `L' = 0.60 × L` — **darker** | `<a:schemeClr val="accentN"><a:lumMod val="60000"/></a:schemeClr>` |
| 2 | 13–18 | `L' = 0.80 × L + 0.20` — **lighter** | `<a:schemeClr val="accentN"><a:lumMod val="80000"/><a:lumOff val="20000"/></a:schemeClr>` |

Measured on the rig at build 16.0.20326 over an 18-series line chart, matching all twelve variant colours exactly (the unpublished oracle-probe record FS-05-open-1-13 §6). The darker variant comes **before** the lighter one, and the transform is on HSL luminance rather than per channel in RGB.

Explicit `c:spPr`/`c:dPt/c:spPr` solidFill overrides; gradient/pattern/picture fills → solid of first stop/foreground, W4015, approximated. What a series `c:spPr` stating `a:noFill` draws is not stated here — **OPEN-37** (i) reads it. Marker fill = line colour unless `c:marker/c:spPr` overrides.

Text defaults (overridable by `c:txPr`/`c:title/c:tx/c:rich` run properties; fonts resolved and shaped by Rendlio.Text): family = theme minor latin (script fallback per FS-06 §6); title 14 pt regular sRGB(89,89,89); axis labels, axis titles, legend, data labels **9 pt** sRGB(89,89,89). Both sizes are measured on the rig at build 16.0.20326, on three paths that agree — the drawn spans, Excel's own `ChartTitle.Font.Size` / `TickLabels.Font.Size` / `LegendEntry.Font.Size`, and the `<a:defRPr sz="1400"/>` and `sz="900"` its writer emits (same record, §12). The measurement was taken with the workbook's Normal font at 11 pt and the run did not vary it, so whether the 9 pt tracks the Normal font is not established (record §16). Axis lines 0.75 pt sRGB(217,217,217); series lines 2.25 pt; chart border 0.75 pt sRGB(217,217,217); chart fill theme bg1 — every one of those four measured and confirmed on the same run.

## 8. Markers

`c:marker/c:symbol` values and vector construction (side/diameter = `c:size` default 5 pt, centred on the point; filled shapes = FillPath, stroked = StrokePath 0.75 pt): circle (4-Bézier, k=0.5523); square; diamond (rotated square); triangle (up, equilateral); x (two crossed lines); plus (two lines); dash (short horizontal line 0.75×size); dot (filled bar 0.5×size long and 0.19×size tall); star (x plus vertical line); none → no marker. Unknown name → circle + W4014. The 5 pt default size, the 0.75 pt pen and `dot`'s proportions are measured on the rig at build 16.0.20326 (the unpublished oracle-probe record FS-05-open-1-13 §5, §12).

**`auto`, and a `c:marker` with no `c:symbol` child, take a cycle by series index** — not a circle. Measured on the rig at build 16.0.20326 on two arms of one eight-series chart (the symbol replaced by `auto`, and the element removed) and on two independent read-outs (the shapes Excel drew, and the `MarkerStyle` its own reader resolved), which agree:

| series index j (1-based) | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|
| symbol | diamond | square | triangle | x | star | circle | plus | dot |

The cycle repeats with period 8 for j > 8 — a decision of this section, since the rig authored eight series and did not measure a ninth. Note that no modern Excel *writes* `auto`: it writes an explicit `c:symbol` per series, so the `auto` and absent arms are reached by files other writers produce, and by files Excel wrote before this build.

## 9. Legend

Entries: one per series in document order (name §2); pie/varyColors single-series → one per
category, swatch = point colour.

**A stacked or percentStacked plot reverses that order**, so the legend reads top-to-bottom in the
order the segments stack, topmost segment first. Measured on the rig at build 16.0.20326.20144 over
a pair that differs in nothing else — the same three series, the same data, the same legend at `r`,
the same frame — where the clustered chart's entries run Alpha, Beta, Gamma down the column and the
stacked one's run Gamma, Beta, Alpha, on swatches at identical y
(the unpublished oracle-probe record FS-05-m6-families §3.6). **The control is what makes this a
sentence about stacking**: without it the reversal would equally well be a fact about every vertical
legend, which it is not. A stacked plot with the legend at `t`/`b` was not authored, so the
left-to-right form of the same question takes this rule by this section's reading rather than by
measurement (record §10 (8)).

Every constant below is measured on the rig at build 16.0.20326 over eight legend pages — positions r, l, t, b, tr, overlay, long names, and one line-family page — on two agreeing paths, the drawn geometry and Excel's own `Legend`/`LegendEntry` rectangles (the unpublished oracle-probe record FS-05-open-1-13 §9):

| | value |
|---|---|
| sample, bar/area/pie | **4.94 pt** filled square, no outline |
| sample, line/scatter | horizontal line **19.20 pt** long at series width/colour, with the series marker centred on it |
| sample → text gap | **2.15 pt** (2.11–2.18 observed across positions) |
| entry line height (row pitch) | **16.875 pt** at 9 pt text — `Legend.Height` for one row |
| entry box height | **10.985 pt** |
| entry → entry gap in a row (pos t/b) | **2.87 pt** (stride 21.984 pt over an entry of 19.116 pt) |
| legend box → chart-area edge | **10 pt** |

Layout: pos r/l/tr → single column, entries top-down; **an entry too wide for the reserve wraps onto further lines rather than being truncated** (measured: a 39-character name doubles the row pitch to 27.75 pt and no ellipsis is drawn); column taller than available height → additional columns while total width ≤ reserve cap, then remaining entries clipped + W4012. pos t/b → rows filled left→right with 2.87 pt gaps, wrapping; rows beyond the 0.30 height cap clipped + W4012. The **0.30 cap of §4.3 is confirmed**: the long-name legend measured 107.55 pt against a 364.56 pt chart area, 0.295 of it, with the plot narrowing to make room. Legend box: no fill/border by default.

## 10. Rotated text

The IR has no rotation/transform op at M1S. Value-axis titles (`vert270` semantics) are rendered as an upright-glyph vertical stack: one TextRun per grapheme cluster with shared x and descending yBaseline steps of 1.1 × font size; status approximated, W4010. True rotation is an FS-08 IR extension targeted M4 (Open 5). `c:txPr/a:bodyPr/@rot` on axis labels → labels rendered horizontal + W4010.

## 11. Per-family fixture assertions (feeding M4/M5 certification)

Every assertion below is a **fixture-level assertion** (golden IR ± stated tolerances; positions ±0.5 pt, angles ±0.1°, colours exact sRGB) evaluated by the harness per chart of that family; its findings feed the harness's chart-frame probing and `M-CHART-STRUCT` adjudication (FS-13 §3, RUBRIC §3.2). Certification arithmetic is owned entirely by **RUBRIC §9**: a family certifies when ≥95% of its tagged files show zero chart-attributed CRITICAL/MAJOR findings, with a minimum population of 15 tagged files. Assertion ids `CHT-<family>-Snn/Fnn` name fixture assertions, not rubric rules.

Shared assertions S1–S8 (all families): S1 chart area rect/fill/border; S2 title text, font, centring; S3 legend position, entry order, sample colours; S4 value-axis min/max/unit exactly per §5 and label strings per FS-02; S5 gridline count and positions; S6 series/point colours per §7 cycle and spPr overrides; S7 no-cache series → no-data handling, W4001, report status approximated; S8 two runs produce byte-identical deterministic IR.

| Family | F-assertions |
|---|---|
| column-clustered | F1 bar count = numeric points; F2 bar width per §3.1(1); F3 bar x per §3.1(2–3); F4 bar heights map to scale; F5 negatives cross zero line; F6 explicit gapWidth/overlap honoured; F7 category label text/skip/centring |
| bar-clustered | F1–F6 as columns on transposed axes; F7 first category at bottom, maxMin reverses; F8 value-axis labels below plot |
| line | F1 vertex coordinates per §3.2; F2 gap/zero/span behaviours; F3 marker symbol/size/colour per point; F4 smooth flag → straight + W4004; F5 line width/colour; F6 category x at slot centres; F7 forced zero on value axis, per §5 step 3 |
| pie | F1 slice angles = \|v\|/sum×360 and sum 360; F2 firstSliceAng start; F3 clockwise point order; F4 per-point colours incl. dPt overrides; F5 extra series skipped + W4006; F6 a negative value plots at its magnitude and raises nothing (§3.3), while a zero or non-numeric point draws no slice, keeps its colour slot and raises W4008; F7 radius/centre per §3.3 |
| area | F1 polygon vertices incl. baseline; F2 gap splits polygons; F3 overpaint order = series order; F4 baseline at zero crossing; F5 forced zero on value axis; F6 category x at slot centres |
| scatter | F1 x from xVal, y from yVal mapping; F2 include-zero on both axes, per §5 step 3; F3 scatterStyle line/marker combinations; F4 smooth styles → straight + W4004; F5 ordinal fallback for string xVal + W4009; F6 point order by idx; F7 marker geometry per §8 |

## 12. Chart detection at M1 (before any family renders)

Everything above was written for **M1S** and this section is what a chart gets **until the family
that draws it lands**. §3.1's two clustered bar families, §3.2's line family and §3.4's area family
now render (§1's "What renders today"), so a part carrying a `c:barChart`, a `c:lineChart` or a
`c:areaChart` is reported by the renderer instead and **raises no W4021**; every other part still
reaches this section, its frame left as the sheet beneath it renders. That absence is
**reported per construct**, because
`docs/RUBRIC.md` §8 builds *O(f)* from **tag ids** and requires a `features[]` entry whose `id` is
the tag — so a single "a chart is present" id would leave every per-family tag failing. §12 is that
reporting stage. It renders nothing and it is replaced construct by construct as the families land —
`F-CHT-column-clustered`, `F-CHT-bar-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`,
`F-CHT-axis-numfmt`, `F-CHT-gridlines`, `F-CHT-legend`, `F-CHT-title` and `F-CHT-series-colors` are
the nine this section handed over with §3.1, `F-CHT-line` and `F-CHT-markers` the two §3.2 and §8
took, `F-CHT-area` the one §3.4 took, and the ten rows below it still owns are the ones no family
draws yet.

**When the sentence is written is not when the part is read.** Which charts a run draws depends on
the selection, on whether a frame anchors the part on a selected sheet, and on which families are
implemented — none of which exists until after LAYOUT. So the detection *read* stays where **Open
14** put it, ahead of the intake, and the *recording* runs at the end over the parts no plan
consumed. The ordering property Open 14 records is kept rather than promised: a failure below the
read reports the whole ledger before the exception travels on, so a workbook whose sheets do not
parse still carries its chart rows.

**What is read.** For every part reached by a `chart` relationship, one forward-only pass over the
part's **element names**, plus the seven attributes named below. Nothing else: no `c:numCache`, no
`c:strCache`, no `c:pt`, no `c:f`, no `a:t` text. This pass on its own would read the part
`streamed`; FS-01 §2.1's table says `fully parsed` because §1–§2's model read opens it a second time
and consumes all of it — the read mode is the part's, not this pass's, and the two are separate
stages that happen to walk the same parts (**Open 14**). Only elements in the ChartML namespace
(`…/drawingml/2006/chart`) are dispatched on, so
the DrawingML a chart embeds — `a:ln`, `a:solidFill`, a title's `a:p`/`a:r`/`a:t` — decides nothing.
No other namespace is named: a part whose **root** is outside ChartML is `F-CHT-other` by that fact
alone. **For every part reached by a `chart` relationship OR by the `chartEx` relationship type §1
names**, which is what makes that arm reachable: a chartEx part carries an MS-namespaced type of its
own, and FS-01 §2.1's row for it is what puts it in front of this pass at all.

**One sentence per part.** **W4021** (warn), whose `{name}` is the OPC part name and whose `{types}`
is the comma-joined local names of the chart-type children the pass recognised — distinct, in
document order — or `unknown` when it recognises none (**Open 26**: for a part whose root is outside
ChartML the shipped pass names that root instead, and this definition, §12's evidence table and the
fixture row below do not agree about which is right). A part reached by a `chart` relationship is
reported even then: something was going to be drawn in that frame and nothing is. A part two graphic frames embed is one chart and is reported once. The
family-specific codes above — W4002, W4003, W4007, W4013 — are **not** raised here: each says
something about a *rendering* ("plot omitted", "series not rendered"), and at M1 nothing is rendered
whatever the grouping, so W4021 is the whole sentence and the `features[]` entries carry which
constructs were in it.

**Every occurrence is `unsupported`.** FS-01 §7's status policy puts "would change printed output and
is not rendered" at `unsupported` (exit 2), and there is nothing in a chart with no visual
contribution, so no chart construct reaches §7's `skipped` band. An id whose milestone is M4 or M6 is
`unsupported` here for the same reason a M1S one is: the chart it sits in is absent entirely.

**A malformed chart part is W4020, and the chart is skipped.** The pass catches only
`XmlException`; FS-12's container guards travel unchanged (a DOCTYPE is W8009, a depth breach W8010),
and FS-01 §1.4's W1005 is not raised for a chart part because FS-05 publishes a code of its own for
exactly this. The `features[]` entries the part had already produced **stand** — they were in the
file — and the construct whose reading the break cut off is **not** reported: a `c:barChart` is
column-clustered because its `c:barDir` and `c:grouping` were *absent*, and a truncation is not
absence. So a chart part cut short mid-plot yields W4021 naming the element (`{types}` is what the
file said) and no family id for it, with W4020 at severity `error` saying why. The eight rows §12
decides at an element's end — the seven a chart-type element yields between them, and
`F-CHT-data-labels` — are the ones this can reach.

| evidence in the chart part | feature id | source of the reading |
|---|---|---|
| `c:barChart` with `c:barDir` `col` or absent, grouping `clustered` or absent | `F-CHT-column-clustered` | §3.1 |
| `c:barChart` with `c:barDir` `bar`, grouping `clustered` or absent | `F-CHT-bar-clustered` | §3.1's transposed half |
| `c:lineChart`, grouping `standard` or absent | `F-CHT-line` | §3.2 |
| `c:pieChart` | `F-CHT-pie` | §3.3 |
| `c:areaChart`, grouping `standard` or absent | `F-CHT-area` | §3.4 |
| `c:scatterChart` | `F-CHT-scatter` | §3.5 |
| `c:grouping` `stacked` or `percentStacked` on a bar, line or area plot | `F-CHT-stacked` | W4003's own row |
| `c:doughnutChart`, `c:radarChart`, `c:bubbleChart`, `c:stockChart`, `c:surfaceChart`, `c:surface3DChart`, `c:ofPieChart`, `c:bar3DChart`, `c:line3DChart`, `c:pie3DChart`, `c:area3DChart`, **or a root element outside the ChartML namespace** — a `cx:chartSpace` chartEx part, or any later dialect | `F-CHT-other` | §1 and the scope table's last row. A chartEx part is reached by `http://schemas.microsoft.com/office/2014/relationships/chartEx`, not by the `chart` type (measured — see §1) |
| `c:valAx` | `F-CHT-axis-value` | §5 |
| `c:catAx` | `F-CHT-axis-category` | §5 |
| `c:dateAx` | `F-CHT-date-axis` | §5, W4017 |
| more than two axis elements in one `c:plotArea` — counting `c:valAx`, `c:catAx` and `c:dateAx`, and **not** `c:serAx` | `F-CHT-secondary-axis` | §1, W4019 — a proxy, and the one the rig endorses: both shapes Excel authors for a secondary axis (a column/line combo, and two scatter plots on separate pairs) declare exactly **four** axis elements, the fourth being a `c:delete val="1"` axis Excel writes rather than omits (the unpublished oracle-probe record FS-05-open-1-13 §11). **The exclusion of `c:serAx` is deliberate and measured**: a `c:line3DChart`, `c:area3DChart` or `c:surface3DChart` declares three axis ELEMENTS — a category, a value and a depth axis — so counting `c:serAx` would report a secondary pair on every 3-D line, area and surface chart (the unpublished oracle-probe record FS-05-m6-families §7.3). Counting `c:axId` instead would over-report too, and differently: `c:bar3DChart` writes a third `c:axId` of `0` with no `c:serAx` element behind it. The two stock layouts that carry a volume column, by contrast, declare four axis elements for a real reason — Excel writes the volume as a separate `c:barChart` on its own pair — and §12 is right to report them (same record, §7.4) |
| `c:majorGridlines` | `F-CHT-gridlines` | §5 |
| `c:legend` | `F-CHT-legend` | §9 |
| `c:title`, at chart or axis level | `F-CHT-title` | §4.2, and the registry row's own title |
| `c:symbol` whose `@val` is not `none`, **or a `c:marker` whose parent is `c:ser` and which has no `c:symbol` child** | `F-CHT-markers` | §8 — the second arm is measured: a chart whose `c:symbol` elements are removed still draws the §8 cycle, so a bare `c:marker` on a series is a marker (the unpublished oracle-probe record FS-05-open-1-13 §5). The parent test is what keeps `<c:marker val="1"/>` out: that is a **different element** — a show-markers flag, a direct child of `c:lineChart`, childless by definition — and keying on it would report a marker for a chart whose every series says `none`. |
| `c:numFmt` whose parent is `c:valAx`, `c:catAx` or `c:dateAx` | `F-CHT-axis-numfmt` | §5's axis-number-format paragraph |
| `c:ser` | `F-CHT-series-colors` | §7 — a series has to be given a colour and §7 is the rule that gives it. The narrower reading (only a series with no explicit `c:spPr` solidFill) is **rejected**: Excel writes no explicit colour for series 1–6 of an 18-series chart and does write one for 7–18 (the unpublished oracle-probe record FS-05-open-1-13 §6), so that reading fires on some series of a chart and not others, at a granularity §12 — which reports per part — cannot express. |
| `c:smooth` `@val` `1`, or `c:scatterStyle` `smooth`/`smoothMarker` | `F-CHT-smooth` | §3.2, §3.5, W4004 |
| `c:manualLayout` whose parent chain is `c:plotArea`/`c:layout` | `F-CHT-manual-layout` | §4.5, W4005 |
| `c:dLbls` carrying no `c:delete` `@val` `1` | `F-CHT-data-labels` | §4.8's "requests them", W4013 |
| `c:explosion` `@val` greater than 0 | `F-CHT-pie-explosion` | §3.3, W4007's own row |

The ten M1S rows this table shares with `tests/Rendlio.Harness/CorpusBatch.cs` carry the evidence
that batch already declares for them (`Tag("F-CHT-pie", "<c:pieChart>")` and its nine neighbours), so
the mapping is the corpus tagger's, not this section's invention.

**The picture fill of a chart is the chart's, and W4021 is its sentence.** FS-01 §2.1 leaves an
`image` part reached from a **chart** part to this module, and §7's picture-fill rule (W4015,
`approximated`) is a rendering rule that does not run at M1: nothing in the chart's frame is painted,
picture fill included. So the chart's own W4021 and its `features[]` entries are what the report owes
it, and the media part gets no second entry of its own — one construct, one sentence, the reason
FS-01 §2.1 gives for keeping the sheet background out of `F-IMG-*`. **It gets no registry id of its
own, and that is now a decision rather than a deferral.** The rig authored one
(the unpublished oracle-probe record FS-05-open-1-13 §14): Excel writes `a:blipFill` on a `c:dPt/c:spPr`
and on the chart area, both `r:embed`-ing **one** `image` relationship from the chart part, so a
single media part can serve two fills of one chart. An id per fill would put a second and a third
sentence about one absent chart into the report, which is the double-count FS-01 §2.1 refuses for the
sheet background; the question can be re-opened against a fixture when the families render and W4015
starts firing per fill, which is the point at which a per-fill claim would say something the
chart-level entry does not.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-CHT-column-clustered | clustered column charts | M1 |
| F-CHT-bar-clustered | clustered bar charts | M1 |
| F-CHT-line | line charts (standard grouping) | M1 |
| F-CHT-pie | pie charts (single series) | M1S |
| F-CHT-area | area charts (standard grouping) | M1 |
| F-CHT-scatter | XY scatter charts | M1S |
| F-CHT-axis-value | value axis auto-scaling + explicit overrides | M1 |
| F-CHT-axis-category | category axis incl. label skipping | M1 |
| F-CHT-gridlines | major gridlines | M1 |
| F-CHT-legend | legend positions r/l/t/b/tr | M1 |
| F-CHT-title | chart and axis titles | M1 |
| F-CHT-markers | line/scatter markers | M1 |
| F-CHT-axis-numfmt | axis label number formats (sourceLinked/explicit) | M1 |
| F-CHT-series-colors | how a series is coloured (accent cycle + luminance variants) | M1 |
| F-CHT-smooth | smoothed line/scatter curves | M4 |
| F-CHT-manual-layout | manual plot-area layout | M4 |
| F-CHT-data-labels | data labels (value) | M4 |
| F-CHT-secondary-axis | secondary value axes | M4 |
| F-CHT-date-axis | true date axis behaviour | M4 |
| F-CHT-pie-explosion | exploded pie slices | M4 |
| F-CHT-stacked | stacked/percentStacked groupings | M6 |
| F-CHT-other | doughnut/radar/bubble/stock/surface/ofPie/3-D/chartEx | M6 |

`F-CHT-other` is **decided to split**, and the split is applied by the M6 implementation children
rather than here — the next section is that decision.

## M6 registry split — decided, and why this change does not apply it

RUBRIC §8's honest-flagging test is per feature id and RUBRIC §9 certifies per chart family, so one id
over ten families was already a poor fit. What settles it is §3.7–§3.10: after M6 the ten families
**no longer share a status**. A doughnut, a radar and a stock chart are `rendered`; an ofPie, a bubble,
a surface, a 3-D variant and a chartEx part are `unsupported`, each for its own measured reason. One id
cannot carry two statuses, so a workbook holding a doughnut and a surface chart would report a single
`F-CHT-other` occurrence that is false about one of them — and `ReportBuilder` aggregates by id, so the
falsehood would not even surface as a conflict. The split is therefore **required by this module's own
measurements**, not a tidying.

The eight ids, their families and their M6 status (proposed spellings — not yet registered, which is
why this table is not the registry table above):

| proposed id | families | status at M6 |
|---|---|---|
| F-CHT-doughnut <!-- registry:ignore --> | `c:doughnutChart` | rendered, §3.7 |
| F-CHT-radar <!-- registry:ignore --> | `c:radarChart` | rendered, §3.8 |
| F-CHT-stock <!-- registry:ignore --> | `c:stockChart` | rendered, §3.9 |
| F-CHT-ofpie <!-- registry:ignore --> | `c:ofPieChart` | unsupported, §3.10 |
| F-CHT-bubble <!-- registry:ignore --> | `c:bubbleChart` | unsupported, §3.10 |
| F-CHT-surface <!-- registry:ignore --> | `c:surfaceChart`, `c:surface3DChart` | unsupported, §3.10 |
| F-CHT-3d <!-- registry:ignore --> | `c:bar3DChart`, `c:line3DChart`, `c:pie3DChart`, `c:area3DChart` | unsupported, §3.10 |
| F-CHT-chartex <!-- registry:ignore --> | a `cx:chartSpace` part | unsupported, §3.10 |

`F-CHT-other` is **kept**, narrowed to what the eight do not name: a ChartML chart-type element this
module does not list, and a part whose root is outside ChartML and is not a chartEx part. That is the
row a later dialect lands on, and it is why the split is eight ids and not nine.

**Why it is not applied here.** Applying it is one atomic change with `src/`, which this discovery task
does not make. Three things move together or none of them do:

1. **§12's evidence table**, whose last row maps all ten elements to `F-CHT-other`. That table is read
   out of this document by `ChartPartsTests.The_matrix_covers_every_row_of_the_FS_detection_table`, in
   both directions, so a row added here without a drive there fails.
2. **`ChartParts`' pass**, which records one `ChartConstruct.Other` for the ten elements and would need
   one construct per family — and the generated `Features.*` constants, which are generated into
   `src/Rendlio.Report/Features.g.cs` from `spec/features.yaml`.
3. **`CHT/detect-families`**, whose
   `ChartFixtureTests.One_workbook_covers_the_whole_F_CHT_registry_at_unsupported` asserts that that
   **one package reaches every F-CHT id** and pins their count. Eight new ids need eight reachable
   constructs in that workbook, which is a regenerated fixture.

So the decision is recorded and each M6 implementation child lands its family's id with the code that
fills it. **Until then every M6 family is reported under `F-CHT-other`**, and
`tests/Rendlio.Harness/CorpusBatch.cs` tags nothing for them — a corpus file carrying one of these
families gets its `F-CHT-other` entry and RUBRIC §8 is satisfied by it, which is the status quo and is
why no corpus retagging is owed ahead of the split. When it lands, `CorpusBatch.cs` gains a
`Tag("F-CHT-<family>", "<c:…Chart>")` row per family beside its ten existing ones, and the six
the unpublished corpus-intake record * flagging files that name `F-CHT-other` today are re-flagged from the
same evidence.

## Warning codes

| code | severity | message template | when |
|---|---|---|---|
| W4001 | warn | Series '{name}' has no cached values; rendered as no-data | numCache/strCache absent |
| W4002 | warn | Chart type {element} not supported; plot omitted | non-M1S chart-type child; at M6 the five §3.10 keeps — `c:ofPieChart`, `c:bubbleChart`, the two surface elements, the four 3-D elements and a chartEx part — each for the measured reason stated there |
| W4003 | warn | Grouping '{grouping}' not supported; series not rendered | stacked/percentStacked at M1S; **retired at M6** for `c:barChart`, `c:lineChart` and `c:areaChart` by §3.1/§3.2/§3.4, after which it is raised only by a `c:grouping` outside §3's four |
| W4004 | info | Smoothed line rendered as straight segments | c:smooth=1 / smooth scatterStyle, M1S only — retired at M4 by §3.6 |
| W4005 | info | Manual plot-area layout ignored; automatic layout used | c:manualLayout at M1S; at M4 only the `outer` arm of §4.5, whose top overhang is unmeasured (Open 24) |
| W4006 | warn | Pie chart has {n} extra series; only the first rendered | >1 c:ser in pieChart |
| W4007 | info | Pie slice explosion ignored | c:explosion > 0 at M1S; at M4 the per-point arm §3.3 clamps the offset (Open 21) and reports approximated |
| W4008 | warn | Pie value at idx {i} non-positive or non-numeric; slice skipped | §3.3 |
| W4009 | info | Non-numeric or multi-level category/X data coerced to ordinal indices | §2/§3.5 |
| W4010 | info | Rotated chart text rendered as upright glyph stack / horizontal | §10; at M4 also §5.2's thinned date labels, where the template does not describe what was done (Open 25) |
| W4011 | info | Minor gridlines/ticks not rendered | c:minorGridlines present |
| W4012 | info | Legend entries clipped after {n} | §9 overflow |
| W4013 | info | Data labels not rendered at this milestone | c:dLbls at M1S; at M4 only the three arms §4.8 still approximates — a pie `bestFit` label (Open 17), a label of more than one part (Open 23), and a requested leader line (Open 19) |
| W4014 | warn | Unknown marker symbol '{name}'; circle used | §8 |
| W4015 | info | Gradient/pattern/picture fill approximated as solid | §7 |
| W4016 | warn | Logarithmic axis unsupported; linear scale used | c:logBase |
| W4017 | info | Date axis treated as category axis | c:dateAx at M1S; at M4 only a c:dateAx whose cached categories are not numeric §5.2 |
| W4018 | info | Chart style part ignored; built-in defaults used | chartStyleN.xml present |
| W4019 | warn | Series bound to secondary axis not rendered | second valAx pair at M1S — retired at M4 by §5.1 |
| W4020 | error | Chart XML malformed ({detail}); chart skipped | parse failure in chart part |
| W4021 | warn | Chart '{name}' ({types}) not rendered. | §12: a chart part is present at M1, before any family renders |

**W4008's template is owed a correction, and it is deliberately not made here.** §3.3 now says — from
the rig, the unpublished oracle-probe record FS-05-open-1-13 §7 — that a **negative** pie value is
plotted at its magnitude rather than skipped, so "non-positive or non-numeric; slice skipped" is
true of a zero and false of a negative. The template is not corrected in this table because every
word of every cell is the oracle `Rendlio.Charts`' shipped `ChartWarnings` table is compared against
(`ChartWarningsTests.Every_template_is_the_FS_wording_with_its_holes_renumbered_in_FS_order`), and
this change is a discovery run that touches no `src/`. Correcting the row is a one-line change on
each side, and it belongs with the pie family that first raises the code — at M1 no family renders
and W4008 is composed by nothing.

## Fixtures

| fixture id | exercises | key assertions |
|---|---|---|
| CHT/column-clustered-basic | 3 series × 4 categories, explicit gapWidth/overlap | bar rects per §3.1 formulas; colours; axis scale |
| CHT/bar-clustered-negative | horizontal bars, negatives, maxMin | transposed maths; zero-line crossing; category order |
| CHT/line-markers-gaps | three charts in one workbook, one per §6 rule (`gap`, `zero`, `span`), each three series with blanks: circles with one `c:dPt` diamond, a `c:marker` naming no symbol, stroked x markers on a `c:smooth val="1"` series | §3.2's vertices and run splitting under each rule — a lone point keeping its marker, the substituted zeros at `y(0)`, span's joins; §8's shapes, sizes and centres; §9's line sample; W4004 once per chart; golden IR |
| CHT/pie-firstsliceang | firstSliceAng 90, dPt colours, explosion | slice angles; per-point colours; W4007 |
| CHT/area-basic | two sheets: an area chart of two series over seven months with blanks and negatives, and an area plot beside a line plot on one axis pair | §3.4's polygons and their baseline corners; a gap splitting a series into two polygons and a lone point drawing none; overpaint in series order; the baseline at the zero crossing with the negatives below it; §5 step 3's forced zero; slot-centre x; §1's combo, the line drawn over the area on their shared axes (§3.2); golden IR |
| CHT/scatter-styles | all 6 scatterStyle values, string xVal | style matrix; ordinal fallback + W4009 |
| CHT/column-clustered-basic | 3 series × 4 categories, explicit gapWidth/overlap, gridlines, an axis numFmt, a right-hand legend and a value-axis title | bar rects per §3.1's four formulas; the accent cycle; axis scale and label strings; §10's stack + W4010; golden IR |
| CHT/bar-clustered-negative | horizontal bars, negatives, maxMin, a bottom legend, and **no** gapWidth/overlap | transposed maths; zero-line crossing; first category at the bottom; §3.1's defaults; golden IR |
| CHT/axis-autoscale-matrix | data ranges spanning signs/magnitudes per family — one chart per §5 case, one sheet each | axisMin/Max/unit table per §5 steps 1–8, incl. step 1's empty scale, step 2's expansion, both arms of step 3, the ladder at 10⁻³ and 10⁶, step 8's three overrides and its c:logBase (W4016) |
| CHT/axis-explicit | eight clustered column charts over one data set: a `c:min`, a `c:max` and a `c:majorUnit` each on its own, a `c:min`/`c:max` pair, all three together, `maxMin`, a deleted value axis and a `c:logBase` of 10 | §5 step 8's overrides with the others recomputed around them (**OPEN-36** (a)) — every single override ending on a tick of its own unit; `maxMin`'s hanging bars; a deleted axis's kept scale and gridlines and dropped band; W4016 and `F-CHT-axis-value` `unsupported`, the one `unsupported` an M1 id carries here; golden IR |
| CHT/category-label-skip | sixty long category labels on two clustered column charts, the second with `c:tickLblSkip` 15 and `c:tickMarkSkip` 6 | §5's `N = ceil(n × maxLabelWidth / axisLengthPt)` from the measured widest label — `N = 11` — and the drawn subset `i mod N == 0`; the explicit skips taken literally, four labels and eleven tick marks; golden IR |
| CHT/legend-positions | eight clustered column charts: a legend at `r`, `l`, `t`, `b` and `tr`, an overlaid one, names too wide for the 0.30 cap, and sixteen entries in a column that holds twelve | §4 step 3's reserves and §9's placements at every position; overlay's no reserve, drawn last; long names wrapped and never shortened; the clip after twelve and W4012; golden IR |
| CHT/series-color-cycle | an 18-series line chart with no series colour stated and a right-hand legend in a ten-row frame | §7's whole period — six accents, six darker (`L × 0.60`), six lighter (`L × 0.80 + 0.20`), one assertion per series; §8's symbol cycle at period 8; §9's second column, the clip after sixteen entries and W4012; golden IR |
| CHT/numfmt-sourcelinked | four clustered column charts: an axis linked to a cache whose points carry `"$"#,##0.00`, an explicit `0.0%`, an absent `c:numFmt` over a cache stating no code, and `mmm yyyy` over serial categories | §5's axis-number-format arms, label strings via FS-02, and §2's date categories in the 1900 system; §4 step 4's left band measured on the formatted labels; golden IR |
| CHT/no-cache-detect | series without caches; empty chart | no-data render keeping its legend entry and its colour slot; W4001; §5 step 1's empty default axis; golden IR |
| CHT/unsupported-detect | the render-time statuses, one part per case: a column + doughnut combo, a stacked bar, a lone `c:bar3DChart`, a series on a second value-axis pair — and a `cx:` dialect part in a workbook of its own | W4002 and `F-CHT-other` with the column plot drawn; W4003 and `F-CHT-stacked` with the frame, axes and legend drawn on §5 step 1's empty scale; §12's W4021 and nothing painted for a plot area with no drawable plot (**Open 32** (l)); W4019, `F-CHT-secondary-axis` and §1's left-out plot's `F-CHT-column-clustered`; the dialect's W4021 and `F-CHT-other`; golden IR |
| CHT/title-legend-text | a two-run `c:rich` title (18 pt bold red, 12 pt blue), axis titles on both axes, a `c:txPr` on both axes' labels and on the legend, and an `a:bodyPr/@rot` of −45° on the category labels | §7's run and `c:txPr` overrides, each moving the band it sizes (**OPEN-36** (b), (c)); §10's upright stack and the level labels, two W4010s (**OPEN-36** (d)); golden IR |
| CHT/detect-families | one chart part per §12 row: the six M1S families, a stacked grouping, an M6 family, a chartEx, both axis kinds, a date axis, a secondary pair, gridlines, legend, titles, markers, an axis numFmt, smooth, a manual layout, live and deleted data labels, an explosion — and a malformed part. The same eight parts are §1–§2's model fixture, since every element the model reads is one §12's table already keys on | §12's whole table: one W4021 per part naming its chart-type children, every listed id `unsupported`, W4020 on the malformed part, exit 2. And §1–§2's model per part: series counts and cached values, category strings, axis ids/crossings/scaling, legend position, title runs, the manual layout, the marker, the explosion, the smooth flag, the deleted labels — with the malformed and dialect parts yielding **no model** |
| CHT/data-labels-defaults | 18 Excel-authored charts: the six families' default labels, every `c:dLblPos` token, a crowded plot, a money format | §4.8's default table (absent `c:dLblPos`), the token spellings, the baseline offsets, the cache-`formatCode` source |
| CHT/secondary-axis | a series moved to a second value axis on a bar and a line plot, and every series moved to it | §5.1: two chart-type elements, four axes, `crosses=max` on the right, gridlines on the primary only, independent scales |
| CHT/date-axis | a seven-day gap in daily dates, the same left to Excel, and a year of month ends | §5.2: positional time scale, ticks per base time unit, equal calendar months |
| CHT/smooth-curves | a smoothed and a straight line over one set of points, plus smoothed scatters at even and uneven x | §3.6: the ⅙ Catmull-Rom control points, the reflected endpoints, index parameterisation |
| CHT/manual-layout | `c:manualLayout` for an inner and an outer target, and the inner one repeated at a wider frame | §4.5: fractions of the chart area, `layoutTarget` inner vs outer |
| CHT/pie-explosion | an unexploded pie, whole-series explosion at 10/25/50, and one exploded slice | §3.3: `r_auto/(1+N/100)`, `(N/100)·r` along the mid-angle ray, and the per-point arm Open 21 carries |
| CHT/stacked-groupings | 14 Excel-authored charts: bar/column, line and area in both stacked groupings, mixed signs on two families, a blank inside a stack on two, and a legend pair (stacked and clustered) that differs in nothing else | §3.1/§3.2/§3.4: `c:overlap` 100 and `c:gapWidth` 150, the two-stack rule for bar/column against the signed running sum for area, the blank closing the stack up, percentStacked's 0…1 axis at `0%`, and §9's reversed legend with its control |
| CHT/doughnut-ofpie | 7 Excel-authored charts: a doughnut, a two-ring doughnut, an explicit `firstSliceAng`, an explicit `holeSize`, and pie-of-pie, bar-of-pie and a percent split | §3.7: `c:holeSize` 50 as a fraction of the outer radius, equal-width rings with series 1 innermost, §3.3's sweeps and start angle; and §3.10's ofPie refusal — the markup defaults beside a layout the part does not state |
| CHT/radar | 4 Excel-authored charts: the three `c:radarStyle` arms and a two-series radar | §3.8: the square plot, spokes at `i × 360°/n` from 12 o'clock, the closed series path, n-gon gridlines, and that this build writes `marker` for an unmarked radar |
| CHT/bubble | 5 Excel-authored charts: the default, `c:bubbleScale` 50 and 200, `c:sizeRepresents` `w`, and negative sizes with `c:showNegBubbles` | §3.10's bubble refusal and the half that IS measured: sizes 4/16/36/64 are perfect squares, so √size and size are separable in four points; `r_max` is not, and the axes move with the scale |
| CHT/stock | 4 Excel-authored charts: HLC, OHLC, VHLC, VOHLC | §3.9: the positional series roles, `c:hiLowLines` at 1.00 pt, `c:upDownBars` at §3.1's width with the two default fills, the close-series `dot` at `c:size` 3, and the four-axis combo a volume column makes |
| CHT/surface | 3 Excel-authored charts: surface, wireframe, top view | §3.10: one placed image per page covering the plot, against zero on every vector family in the same run |
| CHT/view3d | 7 Excel-authored charts: a one-bar "known box", a default 3-D column, an explicit `c:view3D`, right-angle axes at zero rotation, and 3-D line, pie and area | §3.10: the same image census, plus the `c:view3D`/`c:floor`/`c:sideWall`/`c:backWall` Excel writes and the `c:serAx` §12 deliberately does not count |
| CHT/chartex | **detection, not rendering** — a workbook **Excel itself saved**, carrying a treemap and a sunburst `chartEx` part, each reached by `…/office/2014/relationships/chartEx` | FS-01 §2.1's row resolves the part rather than raising W1009; two `F-CHT-other` occurrences `unsupported`, one W4021 per part with `{types}` `chartSpace` — the root the pass stopped at, **Open 26** — exit 2, and no model from either part |

## Traceability

| URS scope item | Covered by |
|---|---|
| M1 stretch: 6 chart families (clustered column, clustered bar, line, pie, area, XY scatter) | §3, §4 |
| M1 committed: cached-value rendering only | §2 (c:f never evaluated) |
| M4: charts certified ≥95% per family | §11 assertions + RUBRIC §9 |
| Differentiator: compat report, no silent approximation | statuses + W4xxx tables throughout |
| M1 committed: deterministic output mode | S8 in §11; no randomness in layout maths |
| M5: CJK/RTL hardening, font fallback | §7 via Rendlio.Text/FS-07 |
| M6: the remaining chart families | §3.1/§3.2/§3.4 (stacked), §3.7 (doughnut), §3.8 (radar), §3.9 (stock) render; §3.10 states why ofPie, bubble, surface, the 3-D views and chartEx do not |

## Open decisions

Rows 1–13 were put to the FS-13 §2 rig by RE-1240 and are struck below with their measurements;
the record is the unpublished oracle-probe record FS-05-open-1-13
and the driver `tools/oracle-probe/fs05-open-1-13.ps1`. Row 5 is not an Excel question and that run had
nothing to say about it. What the run could **not** settle is listed in §16 of the record, and none
of it is inferred in the sections above.

| # | Question | Discovery task |
|---|---|---|
| 1 | ~~Rendering default when c:overlap is ABSENT: 0 per ECMA or Excel's −27?~~ **Resolved (RE-1240): 0, ECMA's default — and absent `c:gapWidth` is 150.** §3.1 stands as written and its formulas were measured to reproduce Excel's own drawing. | ~~Build chart, strip c:overlap from XML, open in Excel, measure bar spacing; encode in §3.1~~ Record §4 |
| 2 | ~~Excel's `auto` marker symbol cycle per series index~~ **Resolved (RE-1240): diamond, square, triangle, x, star, circle, plus, dot**, measured on two arms and two read-outs; §8 carries the table. | ~~Legacy line chart with 8 series, symbol auto; screenshot; encode table in §8~~ Record §5 |
| 3 | ~~Tint/shade factors for series 7–18 (0.40 lighter / 0.75 darker assumed)~~ **Resolved (RE-1240): HSL luminance, not per-channel RGB — series 7–12 `L×0.60` (darker), 13–18 `L×0.80+0.20` (lighter)**, exact on all twelve. §7 carries the table. | ~~18-series chart in Excel; eyedrop colours; calibrate §7~~ Record §6 |
| 4 | ~~Pie auto radius fraction (0.40 assumed) and negative-value handling~~ **Resolved (RE-1240): `r = min(W,H)/2 − 11 pt` over four frames; centre = chart-area centre; a negative value plots at `\|v\|` and a zero draws nothing while keeping its colour slot.** §3.3 amended. | ~~Pie fixtures at 3 frame sizes + one negative value; measure; fix §3.3~~ Record §7 |
| 5 | IR rotation op for true 90° axis titles | Coordinate FS-08 extension (Transform or RotatedTextRun) for M4; until then §10 stands. **Stays open**: it is an IR question rather than an Excel one, and RE-1240's rig run did not address it. |
| 6 | ~~Axis padding fraction (0.05 assumed) and single-value expansion~~ **Resolved (RE-1240) in both constants it names: the 0.05 fraction is Excel's, and a single value expands to zero rather than symmetrically.** §5 was then replayed against the whole matrix rather than spot-checked against it, which moved four more things: step 5's divisor from five to ten (42 of the 45 readings reproduce, against 21 with the old divisor), step 3's include-zero from "bar/column/area only" to every family (42 against 33), the division band from 4–9 to 5–10 — now a consequence of step 5 rather than a clause of step 7 — and the empty default's unit from 0.2 to 0.1. The {1,2,5} ladder is confirmed. The residual is the axis *minimum* for positive data that does not reach zero: on `positive-offset` **no** family starts at zero and two of the three disagree with the other, so step 3 is a documented deviation there and the threshold is not invented — record §16 (3) and **RE-1314**. | ~~Fixture matrix vs Excel-rendered axis bounds; calibrate §5 steps 2 and 4~~ Record §8 |
| 7 | ~~Legend metrics (sample sizes, gaps, caps) calibration~~ **Resolved (RE-1240): swatch 4.94 pt, sample→text gap 2.15 pt, row pitch 16.875 pt, row stride 21.98 pt, line sample 19.20 pt, long names wrap rather than truncate; the 0.30 cap confirmed.** §9 carries the table. | ~~Overlay Excel screenshots for r/b positions; tune §9 constants~~ Record §9 |
| 8 | ~~dateAx label/tick behaviour when treated as category axis~~ **Resolved (RE-1240): Excel picks `c:dateAx` itself for a date column, writes no `c:tickLblSkip`/`c:tickMarkSkip` at all, and labels on a time grid independent of the data points** (13 labels 7 days apart over 30 points 3 days apart). §5's dateAx paragraph amended, and W4017 is earned rather than precautionary. | ~~Date-axis fixture; compare label density vs c:tickLblSkip; refine §5~~ Record §10 |
| 9 | ~~§12 detects a secondary value axis as "more than two axis elements in one c:plotArea"; a plot that declares four axes and binds every series to the primary pair is over-reported~~ **Resolved (RE-1240): §12 keeps the count.** Both shapes Excel authors for a secondary axis — a column/line combo, and two scatter plots on separate pairs — declare exactly **four** axis elements, and Excel writes the unused one as `c:delete val="1"` rather than omitting it, so the count catches both, including the scatter pair an "extra valAx" test would miss. The over-report the row feared cannot be authored in Excel at all, so no oracle run can settle it and nothing is invented for it. | ~~Build a two-axis combo chart and a scatter-on-secondary chart in Excel, save, read the `c:axId`/`c:crossAx` graph out of each~~ Record §11 |
| 10 | ~~§12 keys `F-CHT-markers` on `c:symbol` with `@val` not `none`, so a chart that shows auto markers without an explicit symbol is not detected~~ **Resolved (RE-1240): §12's row gains the arm** "a `c:marker` whose parent is `c:ser` and which has no `c:symbol` child", measured by removing every `c:symbol` from a saved chart and finding Excel still draws the §8 cycle. The parent test is what keeps the childless `<c:marker val="1"/>` flag — a different element — out of the row. | ~~Save a line chart in Excel with markers on and no explicit symbol; extend §12's row to cover the auto arm~~ Record §5 |
| 11 | ~~§12 reads a `c:ser` as evidence of `F-CHT-series-colors`; the narrower reading — that the accent cycle is only exercised when a series has no explicit `c:spPr` solidFill — would report the id on fewer charts~~ **Decided (RE-1240): the broad reading stands**, and the registry row is retitled "how a series is coloured (accent cycle + luminance variants)" so the title matches the scope. The rig supplied the fact that settles it: Excel writes no explicit colour for series 1–6 of an 18-series chart and does write one for 7–18, so the narrow reading fires on part of a chart — a granularity §12's per-part reporting cannot express. | ~~Decide the id's scope against §7 rather than by fixture~~ Record §14 |
| 12 | ~~Whether a chart-sourced picture fill deserves a registry id of its own once the families render~~ **Decided (RE-1240): no id.** Excel's own markup puts `a:blipFill` on a `c:dPt` and on the chart area, both `r:embed`-ing **one** `image` relationship from the chart part, so an id per fill would put two further sentences about one absent chart into the report — the double-count FS-01 §2.1 refuses for the sheet background. Re-openable against a fixture when the families render and W4015 starts firing per fill. | ~~Pie/bar fixture with `a:blipFill` on a `c:dPt` and on the chart area; decide with §7's gradient/pattern row~~ Record §14 |
| 13 | ~~Which relationship type reaches a `chartEx` part, and whether FS-01 §2.1's table needs a row for it. No in-tree artefact states the URI, so it is not written down here~~ **Resolved (RE-1240): `http://schemas.microsoft.com/office/2014/relationships/chartEx`**, content type `application/vnd.ms-office.chartex+xml`, root `cx:chartSpace` in `…/office/drawing/2014/chartex` — identical across all six chartEx kinds Excel offers. FS-01 §2.1 carries the row, §1 and §12 state it, and the workbook is committed as `CHT/chartex`. | ~~Save a treemap or sunburst from Excel 2016+; read `xl/_rels/*.rels` and `[Content_Types].xml` out of the package~~ Record §13 |
| 14 | §12's report entries are located by the chart **part name** alone, and a chart is anchored on a sheet. FS-03 §14's frame pass knows that anchor — sheet, `xdr:from` in A1, `cNvPr/@name` — and deliberately records nothing for a chart frame, because a second entry there would double every construct's count (`ReportBuilder.Add` aggregates by id and status). So the richer location exists and does not reach the report. The obstacle is ordering, not knowledge: §12 runs before MODEL so that a workbook whose sheets fail to parse still carries its chart rows, and simply moving it after the model read would trade that property away. **§1–§2's model read made that move and §12 did not travel with it**, which is the shape this row's option (a) describes and the reason the two chart stages are called separately from `Rendlio.Engine.WorkbookLoading` rather than one from inside the other: the model read has to follow FS-01 §3.1's sequence, because a chart's `a:schemeClr` resolves against the theme that sequence produces, while §12 needs only the part graph and must stay ahead of an intake that throws on a malformed required part. So the property still holds and now has a pin — `WorkbookLoadingTests.The_chart_rows_survive_a_workbook_whose_sheets_do_not_parse`, over the CHT package with its one worksheet made unparsable, which measured **zero** of the eight W4021 sentences when the detection sat behind the intake. What has *not* moved is this row's own question: the recording half is still early, so a chart's location is still its part name. | Not an Excel-behaviour question — an ordering one inside this engine, and it wants settling with FS-01's owner. Either (a) split §12 into a detection half that stays early and a recording half that runs after MODEL with the anchors in hand, and state what a failed sheet read then costs; or (b) give `ReportBuilder` a way to add a location to an existing occurrence without raising its count, which is an FS-09 §6 change and touches every front. Until one lands, a chart's `objectId` is its part name — the reading FS-01 OPEN-12 records for W1008 — and no location is invented for it. Filed by RE-1157, which emitted every OTHER frame kind at the anchor and could not emit this one. |
| 15 | **FS-12 §5 caps no part of a chart's cached data.** §2 reads `c:ptCount` and every `c:pt` of every cache in every series of every plot, and the limit registry has a row for shared strings, styles, merged ranges, images per sheet and used-range cells — and none for chart cache points, series, plots or axes. So a 200 MB chart part with one hundred million `c:pt` elements is bounded only by the limits that are not about charts at all: the total-uncompressed and per-entry byte caps (W8003, W8013), the XML depth cap (W8010), the string-length cap (W8102) and the wall-clock deadline (W8109). Implemented meanwhile, and stated here rather than assumed: no cap, plus a **governor checkpoint on the cached-point cadence** (FS-12 §6's entry interval), so a part whose caches are millions of points observes cancellation and the deadline rather than running to either unchecked. The model itself is proportional to the file, so the byte caps do bound it — what they do not bound is the *time* spent, which is what the checkpoint answers. One consequence of the two passes belongs here rather than in a code comment: a chart part is decompressed twice, by §12's detection pass and by this read, so **its bytes are charged twice** against FS-12 §5's total-uncompressed counter (W8003). The per-entry and ratio guards are unaffected — each open is measured on its own — and the effect is that chart bytes count double toward the one cap the FS states in absolute terms | Measure: build chart parts with 10⁴, 10⁶ and 10⁸ cached points, run each under the shipped limits, and record where the existing caps actually bite and how long a part that passes them takes to model. If the byte caps turn out to bound it adequately, say so in FS-12 §5 as a deliberate absence; if they do not, add a row (`RENDLIO_MAX_CHART_POINTS`) with its breach code, and this section's §2 gains the sentence that states what a breach renders |
| 16 | **Five silences §1–§2 leave the model read**, each of which needed a reading and none of which is an Excel-behaviour guess. (a) **Which `c:lvl` of a `c:multiLvlStrCache` is the leaf.** §2 says "`c:multiLvlStrRef` → leaf level only, W4009" and names no element; implemented as the **first** `c:lvl` in document order. (b) **A token outside a vocabulary §1–§9 states** — a `c:legendPos` that is not one of §4.3's five, a `c:dispBlanksAs` that is not one of §6's three, a `c:grouping` outside §3's four. FS-05 publishes no code for one and FS-01 §6.8's W2010 is the *parse* front's code for SpreadsheetML enums, which a ChartML attribute is not. Implemented: the model carries an `Unknown` reading — "the file stated something this module does not read", which is a different fact from "the file stated nothing" — and **nothing is reported**, because nothing is rendered from it at M1 either. (c) **`c:numLit` and `c:strLit`.** §2 names `c:strRef`/`c:numRef`/`c:multiLvlStrRef` and not the two inline forms, which hold the identical `CT_NumData`/`CT_StrData` content with no formula in front of it. Implemented: read as the caches they are — the alternative is reporting such a series as no-data (W4001) when its values are in the file. (d) **An `a:fld` inside a `c:rich` title.** §4.2 says "text from `c:title/c:tx/c:rich` runs"; a field's `a:t` is a producer's cached rendering of something else. Implemented: `a:r` runs only, so a stale cached field value never reaches the page. (e) **A `c:pt` whose `@idx` is absent or unreadable.** §2 reads a cache as "`c:ptCount` + sparse `c:pt idx`" and states nothing for a point that names no position; the attribute is schema-required, so this is hostile input rather than a shape a producer writes. Implemented: the point **keeps its value and states no index** (`CachePoint.Idx` is null, the reading `DataPoint.Idx` already takes for a `c:dPt`), because 0 is a real position in the cache and two such points would otherwise both claim the first category, indistinguishable from a point the file put there | (a) is the one an oracle settles: build a two-level category axis in Excel, save, read which `c:lvl` carries the labels nearest the data. (b) is an FS-05 owner decision — whether an out-of-vocabulary token owes the report a sentence of its own once a family renders, and under which code. (c) and (d): scan the acquisition corpus for `c:numLit`, `c:strLit` and `a:fld`, and give each a rule in §2/§4.2 if it turns out common. (e) wants a sentence in §2 rather than a probe — whether a point that names no position is carried unplaced, as here, or dropped; a corpus scan would say only whether any producer emits one |
| 17 | Pie `bestFit` label placement. The unpublished oracle-probe record FS-05-m4-features §3.7 fitted four slices and no single "centred at `k·r` along the mid-angle ray" model holds — the residual in the y equation ranges over 8 pt while the x equation gives `d` 70.0–74.7. `bestFit` is adaptive and four slices do not recover it | Export pies at several radii, slice counts and label widths, including labels Excel must push outside the slice; fit placement against slice width and label size rather than against radius alone; replace §4.8's 0.84·r fallback and retire W4013's last arm |
| 18 | What Excel does when two data labels would overlap. The twelve-column probe drew all twelve at `outEnd` with none dropped or displaced, but its bars rise monotonically so the labels never actually collided | Build a chart whose default labels must overlap — near-equal adjacent values at a small frame, and a pie with several thin slices; record whether Excel moves, drops, shrinks or overlaps them, and encode it in §4.8 |
| 19 | Whether Excel draws a leader line, and from where to where. `c:showLeaderLines` was written `0` by the probe build and no leader-line path was drawn, because every label stayed inside its slice | Force a label outside its slice (long category names on thin slices, or a label dragged out) with `c:showLeaderLines val="1"`; read the line's endpoints, width and colour out of the export; encode in §4.8 and lift §3.3's "Leader lines OUT" |
| 20 | Two date-axis questions one probe could not reach: how a **gap** is drawn at `months`/`years` granularity (the month probe's points are consecutive, so equal calendar stepping is pinned and gap behaviour is not), and the label **rotation angle** (Excel rotates rather than thins, and its PDF export draws rotated labels as glyph outlines, so the instrument reads their boxes and not their angle) | A month-granularity series with a deliberate multi-month gap, and a day series dense enough to force rotation; measure the gap's pitch and the label baseline's angle from the glyph-outline boxes or from a re-export at a larger frame; settle §5.2's W4010 arm against FS-05 Open 5's rotation op |
| 21 | The offset of a **single** exploded slice. The series-level law (`r = r_auto/(1+N/100)`, offset `(N/100)·r`) is exact over three magnitudes; a per-`c:dPt` explosion instead leaves the radius alone and moved the slice 10.88 pt at N=25 where that law predicts 24.76. 10.88 is within 0.13 pt of the distance to the chart-area edge, which is one sample against one boundary | Explode one slice at several N, at several mid-angles, and at two frame sizes, so a clamp is separated from a different law; if it is a clamp, state what it clamps against (chart area, plot rect, or the unexploded envelope) and replace §3.3's `min(…, d)` |
| 22 | Whether §4.8's label offsets scale with the label font. Every offset was measured at one size — the default 10 pt, exported at 9.96 — and the 6.1 pt shape-edge gap reproduces all of them at that size alone | Re-export the position matrix at 8, 14 and 24 pt labels; if the gap is constant the offsets are font-independent and §4.8 stands, if it tracks the font state the offsets as multiples of it |
| 23 | A data label of **more than one part**. Every chart this project probed showed the value alone (`c:showVal val="1"`, the other four flags `0`, which is what Excel writes for a label added with no further instruction), so nothing here measures what `c:separator` defaults to, nor the order Excel concatenates category name, series name, value and percentage in. The one reading taken — the object model’s `DataLabels.Separator`, which came back `1` rather than a string — does not answer it either | Turn the flags on in combination (value + category, value + percentage on a pie, all four) with and without an explicit `c:separator`, and read the written `c:dLbls` beside the rendered label text; encode the default and the part order in §4.8 and retire that arm of W4013 |
| 24 | The **top overhang** of an `outer` `c:manualLayout`. §4.5's outer arm predicts a top edge at 133.52 pt where the drawn axis box's top is 139.62 — 6.10 pt that step 4 reserves nothing for, while the same sheet's left, bottom and right edges land on step 4's own bands. One sheet, one font size, one frame: a half-label height, a fixed pad and a percentage of the band all fit 6.10 equally well | Author `outer` manual layouts at two frame heights, at two axis-label font sizes, and with the value axis deleted so the band is zero; read the axis box each time; if the overhang tracks the label height, state it as part of §4.5's outer rule and retire W4005's last arm |
| 25 | W4010's template says text was **rotated** and rendered upright or horizontal, which is not what §5.2's date-axis arm does — there the labels carry no rotation and the engine *thins* them. The code is right (the deviation is real and reportable) and the sentence is wrong for that arm. Changing a template is a byte-gated edit to the Warning table plus `ChartWarnings.cs`, and this task adds no `src/` change | Decide with FS-09 whether a second info code for thinned axis labels is warranted or W4010's template should be widened to cover both; if a new code, it lands with the M4 date-axis implementation rather than here |
| 26 | **What `{types}` names for a part whose root is outside ChartML**, where §12's two statements of it disagree. The W4021 paragraph defines `{types}` as "the comma-joined local names of the **chart-type children** the pass recognised … or `unknown` when it recognises none", and a root element is not a chart-type child — that reading gives `unknown`. §12's evidence table gives the last row's evidence as "a root element outside the ChartML namespace", and every other row's evidence element is exactly what `{types}` names — that reading gives the root's local name. The engine takes the second: `CHT/detect-families`' `dialect.xlsx` and both parts of `CHT/chartex` report `(chartSpace)`, pinned by `ChartPartsTests.A_root_outside_ChartML_is_the_other_families_row_and_stops_the_pass` and `ChartExFixtureTests`. Found by RE-1313 when FS-01 §2.1's row first put a real chartEx part in front of the pass and the fixture's README — which had said `unknown` — was checked against a run. | **Not an Excel question**, so no rig time: nothing here turns on what Excel does, only on which sentence §12 means. Decide the wording and make the two agree — either widen the `{types}` definition to "the element the reading was taken from", which is what the code does and what a reader of the sentence `Chart 'x' (chartSpace) not rendered.` would want, or stop naming the root and let `unknown` stand. Either way it moves the two tests above and `CHT/chartex`'s README; the second also moves `ChartFixtureTests`' `dialect.xlsx` message. |
| 27 | **A `barDir="bar"` value axis takes a coarser unit than §5's ladder gives.** On the same three series, in the same frame, the vertical value axis of `col-stacked` measured 0 … 90 at unit 10 — which §5 steps 1–8 reproduce exactly — while the horizontal one of `bar-stacked` measured **0 … 100 at unit 20**, and the same one-rung step appears on the percentStacked pair (0.2 against 0.1). §5 has no width term and no axis-direction term, so it gives the vertical answer for both, and a horizontal value axis is therefore a **documented deviation** of one ladder rung wherever it bites. Two observations of one phenomenon are not a threshold and none is invented here (the unpublished oracle-probe record FS-05-m6-families §3.2, §10 (1)) | Re-run §5's fifteen-case matrix with `barDir="bar"`, at two frame widths and two axis-label font sizes, so a label-density rule can be separated from a fixed offset in the ladder; then either add the term to §5 step 5 or state the deviation with the `ReportBuilder` entry it owes |
| 28 | **Two constants this module states as "what Excel writes" disagree with what Excel wrote here, and they look like one phenomenon: the creation route selects a chart style.** (a) §7 gives the series line 2.25 pt, measured and "confirmed" by RE-1240 on build 16.0.20326; RE-1246 measured the stroked polyline of a stacked line series and of a radar series at **3.00 pt** on build 16.0.20326.20144 (the 1.00 pt strokes in the same colour are marker outlines). (b) §3.1 says Excel writes `gapWidth` 219 and `overlap` −27 on a new clustered chart; the clustered control RE-1246 authored writes `c:gapWidth val="150"` and **no `c:overlap`**, and so does every Excel-authored clustered bar chart committed under `spec/fixtures/CHT/`. Both readings are from charts built with `ChartObjects().Add` then `ChartType`; neither constant is amended on the strength of one route (the unpublished oracle-probe record FS-05-m6-families §3.1, §5.4) | Author a plain `c:lineChart` and a clustered `c:barChart` by **both** routes in one run — `ChartObjects().Add` + `ChartType`, and `Shapes.AddChart2(style, …)` at a stated style id — and for each read the drawn stroke width, the written `c:spPr/a:ln/@w`, the written `c:gapWidth` and whether `c:overlap` is present, plus the `chartStyleN.xml`/`colorsN.xml` parts each route emits. If the four track the style part, §3.1's and §7's sentences each gain the condition and W4018's "built-in defaults" paragraph gains the consequence; if they do not, both constants move and `CHT/series-color-cycle` and `CHT/column-clustered-basic` re-pin them |
| 29 | **What sets a bubble's largest radius.** §3.10 refuses `c:bubbleChart` on exactly this: the size→radius law is exact (`r = r_max × √(\|s\|/max\|s\|)`, or `\|s\|/max\|s\|` for `sizeRepresents="w"`, confirmed on two data sets) and `r_max` is not a function of `c:bubbleScale` — 50, 100 and 200 gave 15.72, 27.82 and 45.20 pt — while Excel simultaneously inflates **both** value axes past §5's scale to make room, so the radius and the axis are solved together (the unpublished oracle-probe record FS-05-m6-families §6.3) | Export bubble charts at several `c:bubbleScale` values **at two frame sizes and two value-axis ranges**, with `c:scaling/c:min`/`c:max` fixed explicitly on one arm so the axis cannot move; fit `r_max` against the plot rectangle and the scale with the axis held still, then state it in a §3.x of its own and lift the family out of §3.10 |
| 30 | **ofPie's two-plot layout.** `c:ofPieType`, `c:splitType`/`c:splitPos`, `c:secondPieSize` and `c:gapWidth` are in the file; neither plot's centre, neither radius, the *Other* wedge's position in the point order and the four `c:serLines` endpoints are not. One frame was authored and no layout law is inferred (the unpublished oracle-probe record FS-05-m6-families §4.5) | Export pie-of-pie and bar-of-pie at two frame sizes, at `secondPieSize` 50/75/100 and `gapWidth` 50/150/300, with the split by position, by percentage and by value; fit both centres and both radii against the plot rectangle, and read the connector endpoints against the primary sector's own edges. Then either state the layout in a §3.x and lift the family out of §3.10, or record that Excel's placement is adaptive and keep the refusal with the evidence |
| 31 | **percentStacked over values that are not all one sign.** §3.1's percentStacked rule is measured over **positive values only**: every one of the twelve segments of `col-stacked100` has height `(v_j / Σv) × plotHeight` to four decimals. What a category of mixed signs does — whether the denominator is `Σv` or `Σ\|v\|`, and which side of the axis each segment goes — and what a category summing to **zero** does, are unmeasured, and §3.1/§3.4 state neither | One workbook, percentStacked on column, line and area, over `stack-neg`'s mixed signs and over a category whose values sum to zero; read the segment extents against both candidate denominators. Until it runs, the implementation child takes FS-00 §3's documented fallback — the category plots nothing and the occurrence is reported — and states which, rather than picking a denominator |
| 32 | **Seventeen silences the first rendering family met, and one policy question §12 raises.** Every one of them needed a reading and none is an Excel-behaviour guess. (a) **What §4 and §7 paint when the workbook declares no theme.** §4 step 1 names bg1 and §7 names the accents, and `spec/fixtures/CHT/detect-families` is a package with no theme part; FS-01 §6.7 rule 5 answers for a *colour* that references a slot, not for a rule whose whole input is the scheme. Implemented: no chart-area fill is painted, and §7's cycle, having no base, colours every series with §7's own sRGB(89,89,89) with the lighter/darker variants still applied — so the chart draws, deterministically, in three greys — and `F-CHT-series-colors` is reported `approximated`. (b) **Where a label's baseline sits.** §5 gives a value-axis label a horizontal rule and no vertical one; §9 gives a legend entry a line height and not where in it the baseline goes. Implemented: optically centred on FS-06 §5's own metrics, `baseline = centre + (ascent − descent) × size / 2`, which is what every other text-placing stage in this engine positions by. (c) **§10's "shared x"** — the runs' origins, or the axis they are centred on. Read as the axis, which is FS-06 §9's construction and the one §10 says this *is*. (d) **How a `cross` tick mark straddles its axis line, and how long an `in` one is.** §5 measures the *absent* element's default — `cross` — and gives its rule a length, 5.63 pt "across the axis line"; it gives `out` 2.25 pt and calls that length unmeasured; and it gives `in` no length at all. Two readings follow, and both are this renderer's rather than the section's. **The split:** a rule "across" a line with no side named is the symmetric one, so `cross` draws 2.815 pt each way. **The inward length:** the only inward extent §5 states anywhere is the 2.25 pt it gives `out`, so `in` takes it. A third consequence is left exactly as §4 step 4 writes it: that step reserves "2.25 pt tick" whatever token the axis carries, so an axis taking the `cross` default reserves 0.565 pt less than its mark draws outward and the mark overhangs its band by that much — §4 states one number and this is not the place to invent a second. (e) **A horizontal value axis's label position.** §5 says "or below for horizontal value axis" and states no alignment; implemented centred on the tick. Its consequence is visible and is left as the section reads: §4 step 4 reserves no band on that side, so the outermost label overhangs the plot and is clipped by the chart area. (f) **Which series' `c:cat` wins.** §2 gives the category axis one set of labels and does not say which cache decides when two disagree; implemented as the first series in document order that states one, which is the direction §2's `n` already takes by maximising over all of them. (g) **Series order inside a `barDir=bar` slot.** §3.1 step 3 puts series *j* at an increasing along-axis coordinate and §3's preamble runs that axis bottom→top, so series 0 is drawn at the **bottom** of each slot. That is the section applied literally and it is what `CHT/bar-clustered-negative` pins. (h) **`r`/`l` legend anchoring.** §9 gives `tr` its own anchor ("the top of the band") and states nothing for the other two; the contrast is read as centring them in the band. (i) **Where §9 cuts a truncated entry.** §9 states the 0.30 cap and not the unit; implemented at a FS-06 §12 break opportunity, so no cut lands inside a word. A name with no break opportunity in it — one long word, which is what a legend entry often is — has exactly one unit and nothing to cut at, and cutting there alone left the ellipsis by itself with none of the name; so the fallback below it walks back by code point instead, which can separate a combining mark from its base and keeps the prefix that fits. (j) **Three FS-02 answers an axis label has nowhere to put.** A `*` fill repeats to a *cell's* width, a `_` skip advances by a character to keep a *column* aligned, and a section colour is a *cell's* foreground; an axis label has no cell, no column and — per §7 — its own colour. Implemented: the literal text segments are the label, the two spacing segments contribute nothing, the colour override is not applied, and `F-CHT-axis-numfmt` is reported `approximated` when a format asks for one. (k) **A part two graphic frames embed.** §12 says one chart is reported once; both frames are drawn, at their own rectangles, and only the first writes occurrences. So a geometry decision the second rectangle would have reported differently — a legend that fits at one size and clips at the other — is not reported a second time. (l) **The policy question, and the one a verb raises.** A chart part no plan consumed keeps this section's sentence, which covers four different facts: no frame embeds it, its frame states no rectangle (§14's OPEN-49 shape), its sheet is outside the selection, or its family is not implemented. The third is the one FS-01 OPEN-27(b) would read as `skipped` rather than `unsupported` for the same shape elsewhere, and this section does not distinguish them. And `diagnose` runs no LAYOUT stage at all (`WorkbookInspection` reports `LayoutMs: 0`), so it cannot know what a `convert` of the same workbook would draw. Implemented, and the documented fallback: every unconsumed part keeps §12's sentence at `unsupported`, and a `diagnose` run's occurrences carry a `detail` naming the verb and pointing at `convert --report`, which is definitive. (m) **How small a `c:majorUnit` §5 step 8 will honour.** Step 8 replaces the computed unit with the file's, and states no bound: `majorUnit="1e-9"` over a span of 100 asks for a hundred billion gridlines out of one attribute, and `c:min`/`c:max` can ask for as many with the computed unit. Measured before the bound: the tick count wrapped through `(int)` and the conversion ended `error` at exit 5 with no report at all, and a milder `majorUnit="0.00001"` was still running at 4.75 GB after five minutes. Implemented: two ticks closer together than a point are one tick, so the renderer will draw no more major ticks than the frame's longer side has points, and a unit below that is stepped up §5's own {1,2,5} ladder until the axis fits — `F-CHT-axis-value` `approximated`, with the coarsening named in the detail. The count the renderer then draws is the axis's **own** ticks between `axisMin` and `axisMax`, never the frame's capacity: the smaller of the two is still a walk off the end of the axis, formatting `axisMin + i·u` past `axisMax`, which near the top of the double range is an infinity FS-02 rejects by contract — the bound that holds is the coarsened unit, and the case it does not cover is (q)'s. (n) **How large a `c:ptCount` §2 will lay out.** A cache is "`c:ptCount` plus sparse `c:pt idx`", so a declared two hundred million with three points is two kilobytes of markup describing two hundred million categories; **Open 15** records that FS-12 §5 caps no part of a chart's cached data, and its reasoning is about *reading* a hundred million `c:pt` elements, which the byte caps do bound. A count nothing in the part pays for is the amplification that row does not cover. Implemented: `n` is clamped to 1,048,576 — a worksheet column's own height, which is the most cells a `c:numRef` range can address, so no cache a producer wrote can reach it — and the clamp is reported as `F-CHT-axis-category` `approximated`. The renderer also holds the points sparsely rather than one slot per category, so the declared count costs no memory at all. (o) **Whether a deleted axis keeps its title.** §4 step 4 says `c:delete val="1"` omits an axis's "line/ticks/labels" and drops its reserve — and names the title in neither list, while the title's band is part of the reserve it drops. Implemented: a deleted axis draws no title and reserves no band for one, and because the file did state a title the occurrence is `F-CHT-title` `approximated` rather than `rendered`. The same list omits `c:majorGridlines`, which is the same silence one element along and is read the other way: gridlines are §4 step 7's own layer, painted between the plot fill and the series and taking no band, so `c:delete` drops the axis's furniture and leaves its gridlines drawn — which is why the thinning in (p) has to be reported from the gridline paint rather than from the axis paint. The status is the load-bearing half: FS-09 §6 keeps `rendered` out of a convert report, so a title dropped and called rendered leaves no row at all. (p) **How many tick marks and gridlines a dense category axis draws.** §5 puts a tick at every slot boundary and gridlines at every tick, and `c:tickMarkSkip`/`c:tickLblSkip` override §5's own thinning formula — so `skip=1` over a declared `n` is one line op per slot on an axis a few hundred points long. Implemented: both skips take a floor that keeps two boundaries at least a point apart, which draws every mark the axis can show apart and none it cannot, reported as `F-CHT-axis-category` `approximated` when the floor bites — including on an axis whose `c:delete` is `1`, which drops its line, ticks and labels and not the gridlines the same element asked for, so the entry is written where the thinning happens rather than beside the marks. (q) **What §5 does with a span that is not a finite number.** Steps 5–7 divide by the span, walk its decades and take `floor(log10())` of a fifth of it, and §3's `y(v)` divides by it again — and a span is a *difference*, which two finite doubles can make infinite. Two cached `c:v` values at ±1e308 are the whole input by one route, with no axis attribute anywhere; a `c:min`/`c:max` pair of the same two numbers is the other; and step 4's pad can push a finite pair over the same edge. §5 tests each number it is handed for finiteness — a cached value, a `c:min`, a `c:max`, a `c:majorUnit` — and never their difference. Measured before the bound: the ladder walked some nine hundred rungs to an infinite unit, the division count went `NaN`, the walk back down called `floor(log10(∞))`, and the conversion ended `error` at exit 5 with **zero** `features` rows — the differentiator lost exactly as in (m)'s measurement, and the user told the input is fine and Rendlio broken. Implemented: a span that is not a finite number is not a scale, so step 1's empty scale — 0 to 1 by 0.1, this section's own answer to "nothing this axis can be scaled to" — is drawn in its place. `c:orientation` survives it, step 8's bounds are dropped whole rather than in half (half of a pair the file stated together is a scale it asked for no more than the whole), every plotted value is clamped onto the scale by §3.1 step 4, and `F-CHT-axis-value` is `approximated` with the substitution named in the detail. (r) **Five things §9's measured table does not carry into a layout.** Its metrics were read off eight legend pages at one font size and one set of names, and five of them need a rule the section does not state. **The row pitch's font.** §9 gives 16.875 pt "at 9 pt text" and §7 gives every non-title chart text 9 pt, so the two agree exactly on every chart this milestone draws; a `c:txPr` stating another size is what they say nothing about, and the pitch is implemented as the ratio `16.875 / 9 = 1.875 × size` so that a 14 pt legend's lines do not overlap. **What a wrapped entry costs.** §9 says an over-wide entry "wraps onto further lines rather than being truncated" and measures one case of it (a 39-character name doubling the row pitch to 27.75 pt); implemented as one pitch per line, with the sample centred on the entry's **first** line rather than on the entry, so the swatch stays beside the line a reader starts at. **What a `t`/`b` entry wraps to.** The wrap is stated against "the reserve", which the `r`/`l`/`tr` arm has and the row arm does not — a row's reserve is a height; implemented as the inner width, which is the row arm's analogue across the axis the entries run along. **Where in §4 step 3's reserve the box sits.** §9's last row — legend box to chart-area edge, **10 pt** — is the only *placement* in that table: step 3 states how wide the reserve is and not where inside it the box goes. Implemented as the row reads, at every position — the box's outer edge stands 10 pt off the chart-area edge its reserve is taken from, which against step 1's 6 pt inset leaves 4 pt of step 3's own pad outside the box: half of the `r`/`l` reserve's 8 pt, with the other half falling between the plot and the legend, and the whole of the `t`/`b` reserve's 4 pt, which leaves that arm no gap to the plot at all. Neither section states that split. It is applied as a distance from the edge rather than as a centring inside the reserve because the record measures it not moving when the 0.30 cap binds (10.03 pt at `lr`; 10.07 pt at `llong`, whose legend is 0.295 of its chart area), and it is applied at `l`, `t` and `b` too — and at `tr` on the edge its reserve is taken from, the right-hand one, since §9's own "anchored to the top of the band" already states that position's other edge — because §9 states the row with no position beside it, while the run measured the right-hand edge alone. **What an entry pads by.** The table gives an entry box of **10.985 pt** inside a row pitch of **16.875 pt** and attaches no rule to the 5.89 pt between them. Implemented as no padding anywhere — not above the first entry, not below the last, not between two — because the pitch is what an entry occupies and that leading is already inside it, so a legend box is exactly as tall as the entries it holds. The 2 pt this renderer added on each side before that reading came from the pre-measurement §9, which stated a "vertical entry padding" this one does not. | (a), (c)–(e) and (g)–(i) are Excel-behaviour questions and want the oracle: author a themeless chart, a `cross` tick, a bar chart with three series, an `r` legend in a tall frame and a long legend entry, and read each back. (o) and (p) want it too — a chart with a deleted axis that has a title, and one with more categories than its axis has points — and each is one workbook. (b), (f), (j) and (k) are readings inside a documented fallback and want settling with this FS's owner rather than probing. (m) and (n) are the two this row shares with **Open 15**, and they are the ones that want a *registry* answer rather than a rendering one: the bound each takes here is the renderer's own geometry, where FS-12 §5's is the engine's, and Open 15's discovery task is where a `RENDLIO_MAX_CHART_POINTS` row with its own breach code would land. (l) is an engine-ordering question like **Open 14**'s and wants the same conversation: whether an off-selection chart is `skipped`, and whether a verb that renders nothing should say so per occurrence or once. (r) is the one row here the oracle has already half-answered: the rig ran the legend pages that produced §9's table, so what is wanted is a second pass at *that* record rather than a new workbook — one legend at a non-default `c:txPr` size, one entry long enough to wrap, one `t` legend whose entries do not fit a row, and a reading of where the box sits relative to the chart-area edge under each — at the `l`, `t` and `b` edges as well as the `r` the run measured, and with the entry box's 10.985 pt placed inside its 16.875 pt pitch. (q) is not an Excel-behaviour question either — nothing a producer writes states such a pair — and wants a sentence in §5 rather than a fallback inside a renderer: whether an axis whose bounds name no finite span is drawn on the empty scale, as here, or not drawn at all with its series reported unrendered, and whether the same rule covers a `c:majorUnit` the ladder cannot reach. Pinned meanwhile by `ChartRendererTests`, `ValueScaleTests`, `ChartRenderFixtureTests` and the twelve `CHT/` render fixtures' READMEs, each of which states the reading it exercises. |
| 33 | **Error bars on a series (`c:errBars`).** FS-05 names no error bars anywhere, and real line and scatter parts carry them: three `c:errBars` in one third-party line/scatter part this family's corpus census measured (RE-1163), beside a `c:trendline` and a `c:extLst` of later-namespace children. Nothing about them is stated — not which way `c:errDir` runs, how `c:errBarType` (`both`, `plus`, `minus`) and `c:errValType` (`fixedVal`, `percentage`, `stdDev`, `stdErr`, `cust`) turn a value into an extent, whether `c:noEndCap` draws a cap and how long, nor their pen — so none of it is inferred. Implemented, and the documented fallback: **the bars are not drawn**, the series is, and the occurrence is reported on the series' own family id — `F-CHT-line`, `F-CHT-area`, or the bar family's for a bar series — at `approximated`, with this row named in the detail. **No warning code**: the Warning-codes table has none for it, and FS-00 §15 rule 2 forbids inventing one. A series of a stacked plot owes nothing more, because its series are not drawn either and W4003 already says so. Pinned by `ChartRendererTests.Error_bars_and_trendlines_are_reported_on_the_series_family_and_raise_no_code` | Author a line chart and a scatter chart carrying error bars of every `c:errValType`, both `c:errDir` values on the scatter, each `c:errBarType`, and one with `c:noEndCap val="1"`; read the drawn strokes, their extents against `y(v ± e)` and the cap lengths off the export; state the geometry in a §3.x of its own, draw it, and retire this fallback |
| 34 | **A trendline on a series (`c:trendline`).** From the same census as Open 33, and silent in the same way: FS-05 names no trendline, and nothing about one is stated — the fit each `c:trendlineType` (`linear`, `exp`, `log`, `movingAvg`, `poly`, `power`) computes and over which points, how far `c:forward` and `c:backward` extend it past the data, what `c:intercept` constrains, and the `c:dispRSqr`/`c:dispEq` labels. Each is arithmetic over the cached values that this module would have to choose, which is the inference FS-00 §3 forbids. Implemented, and the documented fallback: **not drawn**, the series is, and the occurrence is reported on the series' family id at `approximated` with this row named in the detail; **no warning code**, for Open 33's reason. Pinned by the same test as Open 33 | Author a line and a scatter chart with one trendline of each `c:trendlineType`, with and without `c:forward`/`c:backward` and with a set `c:intercept`; read each curve's points off the export and fit them against the candidate formulas; state each type's construction — or refuse a type for a measured reason — in a §3.x of its own |
| 35 | **Fifteen silences the line family met** (RE-1163), each needing a reading and none an Excel-behaviour guess. (a) **The show-markers flag alone.** `<c:marker val="1"/>` directly under `c:lineChart` is a flag and not a marker (§12's markers row, Open 10). The rig measured a series `c:marker` whose `c:symbol` was removed — §8's cycle is drawn — and did not measure a series carrying **no** `c:marker` under a plot whose flag is set. §3.2's "none unless element present", read literally, draws none, and the occurrence is `F-CHT-markers` `approximated` naming this row. It is not a hand-written shape: `PUB-0237` in the public corpus mirror, a real-world line chart, sets the flag and states no `c:marker` on either series. (b) **A run of one numeric point.** Under `gap` a point with a blank on each side has nothing to join: no segment is drawn and its marker is, because §8's markers are per numeric point; with no marker it draws nothing at all. (c) **The series index across a combo.** §7's `j`, §2's `"Series N"` and §8's `auto` cycle all count series and none says what the count runs over when a plot area has several chart-type children. Implemented as the series' position among every `c:ser` of the plot area in document order, drawn or not — the order the `c:idx` values Excel wrote run in across the two chart-type elements of `CHT/secondary-axis`'s first two charts (0, then 1) — so a combo's line takes the accent after the bars' rather than restarting the cycle, and keeps it when a sibling family starts drawing the plot beside it. (d) **A series' own line, and a marker's own outline.** §3.2 states 2.25 pt in the series colour and §7 the `c:spPr` solidFill override; neither states the series' `c:spPr/a:ln`. Implemented as §3.1 honours a bar's explicit outline: the `a:ln` colour and width are the polyline's — and so its markers' fill and its legend sample's, by §7's "marker fill = line colour" — and `a:ln/a:noFill` draws the markers alone. A marker's own `c:spPr/a:ln` is drawn over a filled shape as its outline and is the pen of a stroked one. (e) **A `c:dPt` on a line series.** Its `c:marker` overrides the series' field by field — a symbol, a size or a paint it does not state is the series'. Its `c:spPr/a:ln` restyles "the line" without saying which segment — the one arriving at the point, the one leaving it, or both — so the line is drawn in the series' stroke throughout and the occurrence is `F-CHT-line` `approximated`; a point that restates the series' own stroke deviates from nothing and is not reported. (f) **The triangle, and the rectangle behind three stroked shapes.** §8 says "triangle (up, equilateral)", and the record behind it measured every `auto` symbol's bounding box at 5.04 × 5.04 pt at size 5 — the triangle's included, which no equilateral triangle of side 5 (height 4.33) fills. §8's word is what is drawn: side = `c:size`, height `size × √3/2`, its bounding box centred on the point as every other shape's is. The same record notes that `x`, `star` and `plus` each also emitted a 5.04 × 5.04 closed rectangle in the series colour beside their arms; §8 does not list it and it is not drawn. (g) **The plot's own `c:smooth`.** `CT_LineChart` carries a `c:smooth` beside the show-markers flag, distinct from a series'. At this milestone nothing depends on which governs — every series is drawn straight — so the flag earns W4004 and `F-CHT-smooth` `approximated` once per plot; whether a series stating `0` under a plot stating `1` takes §3.6's curve is the M4 question this row keeps. (h) **`zero` over a declared count.** §6 substitutes 0 for every blank, and a cache may declare far more points than it states (Open 15, OPEN-32(n)). The polyline writes only the two ends of each stretch of blanks — the vertices between are collinear and change nothing a stroke draws — and a substituted zero, being a point of value 0, takes the marker any point takes; those markers are thinned to the category axis's points of length, two closer than a point being one, and the occurrence is then `F-CHT-markers` `approximated`. Whether Excel draws a marker at a substituted zero at all was not measured. (i) **A vertex far outside the value axis.** §3.2 joins the points and §4 step 7 clips them, and neither clamps a value onto the scale the way §3.1 step 4 clamps a bar's: a cached value far outside an explicit `c:min`/`c:max`, or on OPEN-32(q)'s empty scale, maps to a coordinate millions of points off the page, or to no number at all. The vertex is held a million plot heights beyond the axis — a segment to it then leaves the plot within `W / 10⁶` of where it would have — and `F-CHT-line` is `approximated` when the hold bites. (j) **§9's sample for a series that draws only part of it.** §9's line sample is a line "with the series marker centred on it"; a series whose `a:ln` is `a:noFill` shows its marker alone, and one with no marker its line alone — the sample is the series' own look. (k) **`c:varyColors val="1"` on a single-series line plot.** §7 applies its cycle per point "when c:varyColors val=1 and m == 1" and §9 gives such a legend one entry per category, and neither says what a point's colour is on a line — its marker, the segment arriving at it, or the one leaving it. Implemented: the series is drawn in its own colour throughout, its legend keeps one entry, and `F-CHT-series-colors` is `approximated`. (l) **Drop lines, high-low lines, up/down bars and series lines on a plot that is not a stock plot.** §3.9 states `c:hiLowLines` and `c:upDownBars` for the M6 stock family alone, and nothing states `c:dropLines` or `c:serLines`; on any other plot none of the four is drawn and the plot's family id is `approximated`. (m) **A line plot on a `barDir="bar"` pair.** That pair's category axis runs up the plot, and §3.2 places a line's points along a horizontal one; FS-05 states no rule for the pairing, so the line plot is not drawn and is reported `unsupported` with the constructs inside it. (n) **A `c:size` outside `ST_MarkerSize`'s 2–72.** Read as absent, so §8's 5 pt — the reading `ChartXml` gives every value outside its type. (o) **Where a combo legend's text starts.** §9 measures a bar entry's sample (a 4.94 pt square) and a line entry's (a 19.20 pt line), each followed by the 2.15 pt gap, on pages that each held one family; no page held both. Implemented as the table reads, entry by entry: each entry's text starts 2.15 pt after its own sample, so in a column holding both kinds the samples share a left edge and a line entry's text starts 14.26 pt to the right of a bar entry's. Pinned meanwhile by `ChartRendererTests`, `MarkerGeometryTests` and `ChartRenderFixtureTests`, and by the two line fixtures' READMEs | (a), (b), (e), (f), (h), (k) and (l) are Excel-behaviour questions and one workbook answers most of them: a line-with-markers chart with every series' `c:marker` removed and the plot's flag kept; a `gap` line with an isolated point, with and without markers; a `c:dPt` stating its own line colour; triangle markers at sizes 5 and 20 with their vertices read back; a `zero` line with markers; `c:varyColors` on a single-series line; a line plot with drop lines and high-low lines — each read back from the export. (c) and (o) want a column + line combo authored with no series colours, `auto` symbols and a legend at `r`, read for the line's colour and symbol and for where each legend entry's text starts; (d) and (j) one line legend whose series state their own `a:ln` — a colour, a width, `a:noFill` — beside a series with no marker; (g) a hand-written plot-level `c:smooth` opened in Excel, read for whether it changes anything at all. (i) and (n) are not Excel questions — no producer writes either — and want a sentence in §3.2 and §8 from this FS's owner. (m) wants a horizontal bar + line combo authored in Excel and read for what Excel makes of the pairing |
| 36 | **Five silences the cross-family fixtures met** (RE-1163), each needing a reading and none an Excel-behaviour guess. (a) **What §5 step 8's "others recomputed around them" recomputes.** Step 8 replaces a computed value with the file's and states no procedure for the rest. Implemented as **steps 5–7 run again with the stated values held**: a stated `c:min` or `c:max` replaces the padded data bound it stands for and is used as stated, not snapped; a unit the file does not state comes out of step 5 over the span the bounds now make, with step 7's walk; a bound the file does not state is snapped by step 6 to that unit. Steps 1–4 are the data's and do not move, so step 4's pad is the one taken over the data's own span. Over 20 … 80 that gives −40 … 100 at 20 for a `c:min` of −40, 0 … 200 at 20 for a `c:max` of 200, 0 … 100 for a `c:majorUnit` of 25 and −100 … 150 at 50 for the pair — where keeping the computed companions drew fourteen labels, twenty-one, an axis whose top was no tick, and twenty-six. (b) **The height and baseline of a title line carrying several sizes.** §4 step 2 reserves "wrappedTextHeight + 6 pt" and step 4 defines a line height as 1.2 × size; neither says what a line holding a 12 pt and an 18 pt run is. Implemented: the line is as tall as its tallest run, and every run on it sits on that run's optically centred baseline. A title of one run is unchanged by it. (c) **How a run's properties combine with the ones around them.** §7's defaults are "overridable by `c:txPr`/`c:title/c:tx/c:rich` run properties" and the section says neither in what order nor how whole. Implemented: a title run's `a:rPr` is applied over the title's own properties attribute by attribute — a run stating only a size keeps the title's face, weight and colour — while an axis's `c:txPr`, like the legend's, is the nearest set of properties for that axis's labels and replaces the chart-level `c:txPr` whole. An axis title takes the chart-level properties — not its axis's `c:txPr`, and not yet its own runs' `a:rPr` either, which §7 does name: that gap, unreported until it is fixed, is RE-1881's. (d) **Which `a:bodyPr/@rot` is a rotation.** §10's last sentence draws a rotated label horizontally with W4010 and names no angle. Implemented: any finite value other than 0, reported where the labels are drawn — so an axis that draws none owes nothing — on that axis's own id, `F-CHT-axis-category` or `F-CHT-axis-value`, at `approximated`. (e) **An omitted plot's series and the legend.** §9 gives one entry per series, §1 omits a plot W4002 names, and §5.1's secondary group is not drawn at this milestone; neither says whether those series keep an entry. Implemented: the legend lists the series of the plots the chart draws — a stacked plot's included, since W4003 draws its frame, axes and legend — and a plot the plan leaves out contributes none. Pinned by `CHT/axis-explicit`, `CHT/title-legend-text` and `CHT/unsupported-detect`, whose READMEs work each one through, and by `ValueScaleTests` for (a) | (a) and (b) want the oracle: author a clustered column chart with a `c:min` alone, a `c:max` alone and a `c:majorUnit` alone over one data set and read back each axis's bounds and unit, and a title of two runs at two sizes, reading the band and the baseline each run sits on. (c) wants one chart whose title runs state some attributes and not others and whose axes state their own `c:txPr`, read for which properties each text takes. (d) wants labels at a few angles, a fraction of a degree among them, read for whether Excel draws each tilted. (e) wants a column + doughnut combo and a secondary-axis column chart authored in Excel and read for the entries each legend lists |
| 37 | **Nine silences the area family met** (RE-1163), each needing a reading and none an Excel-behaviour guess. (a) **An outline the series states.** §3.4 says "Outline: none by default" and nothing about a `c:spPr/a:ln` the file states, where §3.1 says a bar's is "honoured when explicit". An `a:ln` carrying `a:noFill` states no outline and agrees with the default; any other is not drawn, and the occurrence is `F-CHT-area` `approximated` naming this row. (b) **An area plot sharing a `c:catAx` with a scatter plot** — a shape real workbooks carry. §1 binds each plot to the axes its `c:axId` pair names, §3.5 scales a scatter's x on a value axis and §3.4 puts an area's points in category slots, and nothing says what a scatter's x is when its pair's x axis is a category axis. Fallback: each plot on the axes its axIds name; where a `c:scatterChart`'s x axis is a `c:catAx`, x is the ordinal 1 … n — §3.5's rule for a string `c:xVal`, by analogy — and `F-CHT-scatter` is `approximated` naming this row. That half belongs to §3.5's family and lands with it; until then the scatter plot is omitted with W4002 and keeps its detection status, and whichever of the two families lands second reconciles onto this row. (c) **The series index across a combo** — **OPEN-35**(c)'s question, met from this family's side. §7's `j` and §2's `"Series N"` count series, and neither says what the count runs over when a plot area has several chart-type children. OPEN-35(c)'s reading applies unchanged — the series' position among every `c:ser` of the plot area in document order, drawn or not — so a combo's area takes the accent after the bars' or the line's rather than restarting the cycle, and keeps it when a sibling family starts drawing the plot beside it. (d) **A vertex far outside the value axis.** §3.4 places `(x_i, y(v_i))` and §4 step 7 clips, and neither clamps a value the way §3.1 step 4 clamps a bar's: a cached value far outside an explicit `c:min`/`c:max`, or on OPEN-32(q)'s empty scale, maps to a coordinate millions of points off the page, or to no number at all. The vertex is held a million plot heights beyond the axis — an edge to it then leaves the plot within `S / 10⁶` of where it would have — and `F-CHT-area` is `approximated` when the hold bites. (e) **`c:varyColors val="1"` on a single-series area plot.** §7 colours each point from the cycle and §9 gives such a legend one entry per category; neither says what a point's colour is on a polygon. Drawn in the series colour with one legend entry, `F-CHT-series-colors` `approximated`. (f) **A `c:dPt` stating its own fill or outline on an area series.** §7's "`c:dPt/c:spPr` solidFill overrides" names a point's colour, and §3.4 draws one polygon per run; which part of it a point colours is unstated. Drawn in the series colour throughout, `F-CHT-series-colors` `approximated`. (g) **An area plot on a `barDir="bar"` pair.** That pair's category axis runs up the plot, and §3.4 places an area's points along a horizontal one; FS-05 states no rule for the pairing, so the area is not drawn and is reported `unsupported` with the constructs inside it. (h) **Where the value axis sits when §3's preamble reverses the category axis.** A `c:orientation` of `maxMin` on the category axis "reverses that axis", and every family that draws honours it — the slots, the ticks and the labels run the other way together — while §4 step 4 reserves the value axis's band on the plot's left edge (its bottom on `barDir="bar"`) whatever the category axis does, and §5 places an axis by `c:crosses` only inside §5.1's secondary group. Kept where §4 step 4 puts it: that is the section's own rule, so nothing is reported, and what `c:crosses val="autoZero"` does against a reversed axis is the question. (i) **A series fill stated as `a:noFill`** — §7's silence, which this family met first and §3.1's bars share. §7 states an explicit `solidFill`'s override and the solid a gradient, pattern or picture fill is drawn as, and nothing for `a:noFill`; FS-19 §4 states it for the same DrawingML fill on a shape — nothing is painted, `rendered` — and that is the reading here. An area series stating it draws no polygon and a bar series no bar, while a bar's explicit `a:ln` still draws its edge (§3.1); §9's square sample, which the series' fill fills, is not painted either — **OPEN-35**(j)'s "the sample is the series' own look", read for the square — and the entry's text keeps its place. The file's statement is applied, so nothing is reported; what a legend key shows for such a series is the question. Pinned meanwhile by `ChartRendererTests`, `ChartRenderFixtureTests` and `CHT/area-basic`'s README | (a), (c), (e), (f), (h) and (i) are Excel-behaviour questions and one workbook answers most of them: an area chart whose series states a visible `a:ln`; a clustered column + area combo authored with no series colours, read for the area's colour; `c:varyColors` on a single-series area plot; a `c:dPt` fill on one area point; an area chart with its category axis set to reverse order, read for where the value axis and its labels are drawn; an area series and a column series each set to no fill beside a filled one, under a legend, read for what the plot and each legend key draw — each read back from the export. (b) wants an area + scatter combo on a shared category axis, authored in Excel and read for the scatter's x positions, and is settled with §3.5's family. (g) wants a horizontal bar + area combo authored in Excel and read for what Excel makes of the pairing. (d) is not an Excel question — no producer writes such a value beside such a bound — and wants a sentence in §3.4 from this FS's owner |

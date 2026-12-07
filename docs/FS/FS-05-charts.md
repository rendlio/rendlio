# FS-05 — Charts

Purpose: Defines how Rendlio.Charts renders DrawingML charts (ChartML, `c:` namespace) into IR vector ops using cached series values only (`c:numCache`/`c:strCache`; `c:f` is never evaluated). Covers the six M1-stretch families — clustered column, clustered bar, line, pie, area, XY scatter — their layout pipeline, axis algorithms, styling defaults, and the per-family certification checklist used for the M4/M5 ≥95% fidelity gates. Everything renders as FillPath/StrokePath/FillRect/Line/TextRun — no raster.

## Scope

| Capability | M1S | M4 | M5 | M6/OUT |
|---|---|---|---|---|
| c:barChart barDir bar/col, grouping clustered | In | certify ≥95% | — | — |
| c:barChart stacked/percentStacked | Detect → unsupported | — | — | M6 |
| c:lineChart (grouping standard), markers; c:smooth → straight + approximated | In | smooth curves §3.6 | — | — |
| c:pieChart single series, firstSliceAng; explosion detect → approximated | In | explosion §3.3, labels §4.8 | — | — |
| c:areaChart (grouping standard) | In | certify | — | — |
| c:scatterChart lineMarker/marker/line; smooth styles → straight + approximated | In | smooth curves §3.6 | — | — |
| Automatic plot layout; manual c:layout | Auto (manual → approximated) | manual honoured §4.5 | — | — |
| Data labels (value only, per-family default positions) | Detect → W4013 | In §4.8; pie bestFit approximated | — | — |
| Secondary value axes | Detect → unsupported | In §5.1 | — | — |
| Date axis (c:dateAx) as category axis; log scaling | Approximated / linear+warn | date axis §5.2 | — | log M6 |
| Doughnut, radar, bubble, stock, surface, ofPie, 3-D variants, chartEx | Detect → unsupported | — | — | M6 |
| CJK/RTL chart text hardening | Basic via Rendlio.Text | — | In | — |

## 1. Source model and anchoring

- A chart is referenced from `xl/drawings/drawingN.xml` via `xdr:graphicFrame/a:graphic/a:graphicData/c:chart/@r:id` → relationship to `xl/charts/chartN.xml` (`c:chartSpace`). Anchor geometry (twoCellAnchor/oneCellAnchor → frame rectangle in points, EMU/12700) is computed by the layout module (FS-03 §14, drawing anchors); Rendlio.Charts receives `frameRect` in **sheet points, plus the page transform** — *not* in page coordinates. The two are different contracts and the distinction is load-bearing: a chart is laid out **once** and emitted once per page that holds part of it, so a frame straddling a horizontal break would have to be laid out twice, at two origins, if its rectangle arrived already projected. Sheet points are also what FS-03 §5.3's closing paragraph asks for — scale is applied "at emission", to every coordinate, font size and glyph advance alike — so a chart lays out at its true size and the transform multiplies the result. The seam is `Rendlio.Layout.IChartFramePainter`: `Plan(ChartFramePlanRequest)` is called once per (selected sheet, chart frame) with the sheet-space rectangle and FS-09 §2's location, and the plan it returns is painted once per page with that page's own `FrameTransform` and clip rectangle. Every report entry the decision to draw owes is written from `Plan` and never from the paint, which is what keeps a straddling chart's counts at one (FS-00 §3 R2).
- Chart style parts (`chartStyleN.xml`, `colorsN.xml`, MS extensions) are ignored at M1S; built-in defaults in §7 approximate the Office 2013+ look (W4018). Ignoring them is measured to be free at M1S: removing both parts from a saved chart and re-exporting changed no number on the page (`docs/internal/oracle-probes/FS-05-open-1-13.md` §4).
- A **`chartEx` part** (`cx:` treemap, sunburst, histogram, waterfall, box & whisker, funnel) → W4002, `F-CHT-other`. It is reached by its own relationship type, **`http://schemas.microsoft.com/office/2014/relationships/chartEx`**, and declared as `application/vnd.ms-office.chartex+xml`, with root element `cx:chartSpace` in `http://schemas.microsoft.com/office/drawing/2014/chartex` — measured on the rig at build 16.0.20326 over all six kinds Excel offers, and identical for every one (`docs/internal/oracle-probes/FS-05-open-1-13.md` §13; fixture `CHT/chartex`). That type is **not** `…/officeDocument/2006/relationships/chart`, so FS-01 §2.1 carries its own row for it; without that row the part is `PartRole.Unknown`, raises W1009 and is never opened, and §12's "root outside ChartML" arm never fires. **A second gate sits in front of the drawing's frame**, measured on the same run: Excel does not write the chartEx `xdr:graphicFrame` bare — it wraps each one in `mc:AlternateContent`, an `mc:Choice` requiring `cx1` = `http://schemas.microsoft.com/office/drawing/2015/9/8/chartex` (note: the **2015** namespace, where the frame's own `a:graphicData/@uri` and the part's root are the **2014** one) beside an `mc:Fallback` holding a placeholder `xdr:sp`. Unless `cx1` is in FS-01 §2.3's understood set the Fallback is taken and the drawing yields a shape rather than a chart frame. **That gate does not reach this section's report** (RE-1313, measured over `CHT/chartex`): §12 walks the OPC part graph, which FS-01 §2 builds from `.rels` parts alone, and the drawing's `.rels` declares both chartEx arrows outside any `mc:AlternateContent` — so FS-01 §2.1's row on its own is what makes both parts reachable, reported and `unsupported`. What the `cx1` gate governs is linking a **frame** to its part — the anchor rectangle §12 does not use and FS-03 §14's pass does — and that needs a third change besides: `DrawingReader` maps only the ChartML and diagram graphic-data URIs, so a chartEx frame is `Other` whatever §2.3 understands.
- Structure consumed: `c:chartSpace/c:chart` → `c:title`, `c:autoTitleDeleted`, `c:plotArea` (one or more chart-type children + `c:catAx`/`c:valAx`/`c:dateAx`), `c:legend`, `c:dispBlanksAs`, `c:spPr`, `c:txPr`. **At M1 the part is fully parsed into a `ChartSpace` model** — that list, plus §2's series extraction with its cached values, its `c:spPr`/`c:txPr` styling and its DrawingML colours resolved to sRGB through FS-01 §6.7 — and **nothing is rendered from it**. The model carries what the file states and applies none of the defaults below, because every one of them belongs to the section that states it and a model that had substituted one could not tell a file that asked for it from a file that asked for nothing (Open 1 turns on exactly that difference). What the compat report carries until the families below land is still **§12**, whose element-name pass runs over the same part.
- Combo plots: every supported chart-type child of `c:plotArea` renders in document order. Each chart-type child carries its own `c:axId` pair and renders against **that** pair's axes — a series is bound to an axis group by which chart-type element it sits in, not by anything on the `c:ser` (measured: Excel writes a **second chart-type element**, not a second series in the first, when a series is moved to the secondary axis). Unsupported children → W4002. A plot whose chart-type children resolve to more than one value axis is a secondary-axis plot and renders per **§5.1**.

## 2. Series data extraction (cached values only)

Per `c:ser`: name from `c:tx/c:strRef/c:strCache/c:pt[0]` (fallback `"Series N"`, 1-based); categories from `c:cat` (`c:strRef/c:strCache` or `c:numRef/c:numCache`; `c:multiLvlStrRef` → leaf level only, W4009); values from `c:val/c:numRef/c:numCache` (scatter: `c:xVal`, `c:yVal`). Each cache gives `ptCount` and sparse `c:pt idx` entries; missing idx = blank point. `c:pt/@formatCode` or cache-level `c:formatCode` feeds FS-02. A series with no value cache renders as no-data: it occupies a legend entry and a colour slot but plots nothing; W4001, feature occurrence approximated. If NO series has a cache, axes render with the empty default scale (§5 step 1) and the plot area is empty.

Category count n = max over series of ptCount(cat/val). Category labels: strings from strCache; numCache → formatted per its formatCode; absent c:cat → "1".."n".

## 3. Family geometry

Throughout: plot rect P (left,top,width W,height H). Value→pixel mapping for a vertical value axis: `y(v) = P.bottom − (v − axisMin)/(axisMax − axisMin) × H` (orientation maxMin mirrors). Category slot width `S = W/n` (slots left→right for `barDir=col`, line, area; `barDir=bar`: slots bottom→top, i.e. first category at the BOTTOM, S = H/n, axes swapped; `c:orientation` val maxMin on either axis reverses that axis).

### 3.1 Clustered column/bar (c:barChart, grouping=clustered)

m = series count (including no-data series). `gapWidth` default 150 when the element is absent; `overlap` default 0 when absent. Excel writes both explicitly on a new chart (`gapWidth` 219, `overlap` −27), so the defaults are what its own reader resolves when the element is stripped: **measured on the rig at build 16.0.20326, absent `c:overlap` resolves to 0 and absent `c:gapWidth` to 150** (`docs/internal/oracle-probes/FS-05-open-1-13.md` §4). The same measurement fits the formulas below to Excel's drawing of an ordinary clustered column chart and recovers −27% and 219% — the values in the file. With `g = gapWidth/100`, `o = overlap/100`:
1. bar width `b = S / (m − (m−1)·o + g)`.
2. group width `gw = b × (m − (m−1)·o)`; group start within slot i: `x0 = P.left + i·S + (S − gw)/2`.
3. series j bar x: `x_j = x0 + j·b·(1−o)`, width b.
4. bar extent: from `y(clamp(0, axisMin, axisMax))` to `y(clamp(v, axisMin, axisMax))` → FillRect (negative values extend past the zero line). No outline by default; `c:spPr/a:ln` honoured when explicit.
barDir=bar: identical maths on the transposed axes. Stacked/percentStacked: series not rendered, W4003, F-CHT-stacked unsupported.

### 3.2 Line (c:lineChart)

Point x: `x_i = P.left + (i + 0.5)·S` (crossBetween=between default; `midCat`/`crossBetween=midCat` same at M1S). Polyline through numeric points as StrokePath, width 2.25 pt, series colour; `c:smooth val=1` → the curve of **§3.6**. Blanks per §6. Markers per §8 when `c:marker/c:symbol` ≠ none (line-family default: none unless element present; symbol `auto`, and a `c:marker` with no `c:symbol` child, take the per-series cycle in §8). grouping stacked/percentStacked → W4003.

### 3.3 Pie (c:pieChart)

First `c:ser` only; extra series → W4006, skipped. Values: **a numeric point plots at its magnitude** — `|v|` — so a negative value takes a slice of the size its magnitude earns and `sum = Σ|v|`; a zero or non-numeric point draws no slice, consumes its colour slot and raises W4008. (Measured on the rig at build 16.0.20326: a pie over 30, −20, 50, 40 draws four slices whose sweeps are those of 30, 20, 50, 40 over Σ = 140, and one over 30, 0, 50, 40 draws three, accent2 absent — `docs/internal/oracle-probes/FS-05-open-1-13.md` §7.) Start angle `A0 = firstSliceAng` degrees (default 0) clockwise from 12 o'clock; slice i sweep `θ_i = |v_i|/sum × 360°`, drawn clockwise in point order — measured exact on the same run. Centre = plot rect centre; radius **`r = min(W,H)/2 − 11 pt`**, measured over four chart-area frames from 188 to 402 pt including one taller than it is wide (same record, §7); the fraction-of-`min(W,H)` form this section used to state is not constant across frame sizes. Slice path: MoveTo(centre) → LineTo(arc start) → arc → close, arc split into ≤90° segments each drawn as a cubic Bézier with control-point factor `k = 4/3 × tan(θseg/4)`: for a segment from angle α to α+θseg on radius r, control points are `p0 + k·r·tangent(α)` and `p3 − k·r·tangent(α+θseg)`. Slice colours: per-point cycle (§7) unless `c:dPt/c:spPr` solidFill overrides. Leader lines OUT. `varyColors` default 1 for pie.

**Explosion.** `c:explosion val="N"` (N a percentage, default 0 when absent) appears in two places and they behave differently.

- On the **`c:ser`**, it explodes every slice. The auto radius shrinks so the exploded figure occupies the radius the unexploded chart would have used: `r = r_auto / (1 + N/100)`, where `r_auto` is §3.3's auto radius (`min(W,H)/2 − 11 pt`; the explosion run was measured before that radius was, and its fit is a ratio against whatever `r_auto` is, so it is unaffected). Each slice's apex then moves `(N/100) × r` along its own mid-angle ray — mid-angle = `A0 + Σ(earlier sweeps) + θ_i/2`, measured clockwise from 12 o'clock — and the whole slice translates with it; the sweep angles are unchanged. Measured at N = 10, 25 and 50 against `r_auto` 99.03 pt: radii 90.03, 79.23, 66.03 (products 99.03, 99.04, 99.05) and apex displacements matching `(N/100)·r` in both coordinates to 0.01 pt.
- On a **`c:dPt`** (beside its `c:idx`), it explodes that one slice, and **the radius is not reduced**. The offset is NOT `(N/100) × r`: measured at N = 25 with `r` 99.03 pt, the slice moved 10.88 pt where that rule predicts 24.76. Until **Open 21** settles it, a per-point `c:explosion` is rendered with the slice offset `min((N/100) × r, d)` where `d` is the distance from the slice's outermost point to the chart-area edge along the mid-angle ray, and the occurrence is reported `approximated` with **W4007**.

`c:firstSliceAng` and the per-point offset compose: explosion moves the slice, it does not rotate it.

At **M1S** neither arm is drawn: `c:explosion` → rendered unexploded, **W4007**, `approximated`. At M4 the series-level arm above is `rendered` and raises nothing; the per-point arm is `approximated` and keeps W4007 until Open 21 settles its offset. W4007 is therefore not retired at M4 — it is the M1S arm's code and the per-point arm's code both.

### 3.4 Area (c:areaChart, grouping=standard)

Same x positions as line. Baseline `yb = y(clamp(0, axisMin, axisMax))`. For each contiguous run of numeric points (gaps split runs, §6): FillPath polygon (x_first,yb) → (x_i, y(v_i))… → (x_last,yb) → close, fill = series colour at 100% (later series paint over earlier). Stacked/percentStacked → W4003. Outline: none by default.

### 3.5 Scatter (c:scatterChart)

`c:scatterStyle` val: `marker`/`none` → markers only; `lineMarker` → line + markers; `line` → line only; `smooth`/`smoothMarker` → the curve of **§3.6** through the same points. X from `c:xVal` numCache; strCache or missing → ordinal 1..n, W4009. Y from `c:yVal`. Both axes are value axes scaled per §5 **including its step-3 include-zero**, which was measured on both of them: on the value axis over the fifteen-case matrix, and on the x axis Excel derives from a text column (ordinal 1 … n), where applying step 3 reproduces all fifteen readings (0 … 4.5 at unit 0.5 for four points) and withholding it reproduces one (`docs/internal/oracle-probes/FS-05-open-1-13.md` §8). A scatter with **numeric** x was not authored, so that x axis takes the same rule by this section's reading of those fifteen rather than by measurement (record §16 (10)). Points sorted by document idx (not by x). Line width 2.25 pt; markers per §8, size 5. §8's `auto` cycle was measured on the **line** family only; a scatter chart's `auto` was not put to the rig, so a scatter series whose symbol is `auto`/absent takes the same cycle by this section's decision rather than by measurement (`docs/internal/oracle-probes/FS-05-open-1-13.md` §16).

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

## 4. Layout pipeline

1. `rect_chart = frameRect`. Paint chart-area fill (default theme bg1) and border (default 0.75 pt sRGB(217,217,217), measured — §7); `c:roundedCorners` ignored (square, W4018-class info). Inner rect = rect_chart inset 6 pt on all sides. **The 6 pt is not measured**: every axis-bearing page the rig exported carries a title and a legend, so the plot's inset from the chart area is the sum of this inset and the reserves of steps 2–4 and the run could not separate them (`docs/internal/oracle-probes/FS-05-open-1-13.md` §16).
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
1. No data → axisMin 0, axisMax 1, unit **0.1**; go to step 8. (Measured: data that is all zeros gives 0 … 1 at unit 0.1 on all three families — `docs/internal/oracle-probes/FS-05-open-1-13.md` §8.)
2. If dMin == dMax == v: dMin = min(0, v); dMax = max(0, v) — the single value is expanded **to zero**, not symmetrically about itself. (Measured: v = 7 → 0 … 8 at unit 1; v = 1500 → 0 … 1600 at unit 200; a single point of 42 → 0 … 45 at unit 5; v = 0 → step 1's empty scale. A single **negative** value was not put to the rig, so the `min`/`max` form is this section's reading of the three positive cases and the zero one — record §16.)
3. Include-zero, on **every** family: if dMin > 0 → dMin = 0; if dMax < 0 → dMax = 0. The earlier "bar/column/area only; line/scatter never" is **measured false** — withholding the step from line and scatter reproduces 33 of the rig's 45 readings where applying it to all three reproduces 42, and it is this step that puts `0 … 45` under data of 10 … 40 and `−45 … 0` over data of −40 … −10 on a scatter exactly as on a column (`docs/internal/oracle-probes/FS-05-open-1-13.md` §8). **One case refutes the forced zero itself**, on all three families at once: `positive-offset` (1010 … 1040) measured 995 … 1045 on column and line and 1005 … 1045 on scatter, where this section as written gives 0 … 1200 at unit 200. What separates that case from the fourteen that do start at zero is a ratio of dMin to the span, and one case is not enough to write it: it is **not inferred here**. Until RE-1314's matrix settles it, M1S forces the zero and a positive dataset standing far above it is a **documented deviation** of this step rather than faithful rendering (record §8 and §16 (3)). **The `ReportBuilder` entry that deviation owes is owed with the threshold, and deliberately not added here.** FS-00 §3 and FS-09 §6 make every deviation an entry at the moment of decision, and the Warning-codes table below carries no code for this one — because at the moment of decision the engine cannot yet tell the deviating case from the fourteen the rig measured to be faithful, and a code that fired on every axis this step pulls to zero would report a deviation on all fifteen. The measurement and the entry it obliges are one item, and RE-1314 carries both.
4. Pad: `pad = 0.05 × (dMax − dMin)`; if dMin ≠ 0 → dMin −= pad; if dMax ≠ 0 → dMax += pad. **Measured: the 0.05 fraction is Excel's**, confirmed on the high end in every row of the rig's fifteen-case matrix. The span it multiplies is the one step 3 leaves, not the raw data's: data of 10 … 40 pads from the zero step 3 forced, 40 → **42** → 45 at unit 5; 480 000 → 504 000 → 600 000 at unit 100 000; 0.004 → 0.0042 → 0.0045 at unit 0.0005. Reading the fraction over the raw span instead reproduces 39 of the 45 readings against this order's 42 — it breaks `huge` on all three families — so the step order here is measured, not stylistic (`docs/internal/oracle-probes/FS-05-open-1-13.md` §8).
5. Unit ladder: `span = dMax − dMin`; `rough = span/10`; `k = floor(log10(rough))`; `f = rough/10^k`; `u = (f ≤ 1 ? 1 : f ≤ 2 ? 2 : f ≤ 5 ? 5 : 10) × 10^k` — the smallest ladder unit that cuts the padded span into **ten** parts or fewer. **Measured: the divisor is ten, not five.** Steps 1–7 as written here reproduce Excel's minimum, maximum and unit together on **42 of the rig's 45 readings** (fifteen data cases × three families), the three exceptions being step 3's `positive-offset` deviation above; the same replay with `rough = span/5` reproduces **21**, landing one ladder rung high wherever it differs. Every major unit Excel chose is on the {1, 2, 5} × 10^k ladder (0.0005, 0.1, 1, 5, 10, 200, 100 000). Record §8 carries the matrix; the driver beside it prints the replay and every count in it, this section's and the three readings it displaces.
6. Snap: `axisMin = floor(dMin/u)×u`; `axisMax = ceil(dMax/u)×u`; divisions `d = (axisMax − axisMin)/u`.
7. While d > 10: u = next ladder step up ({1,2,5}×10^k sequence), re-snap. **There is no lower clause.** Step 5 leaves u below 2.5 × rough, so `span/u > 4` and hence `d ≥ 5` before any snap widens it: the measured band **5–10** — ten divisions for 0 … 47, 0 … 95 and the empty scale, five the smallest, at 0 … 25 — falls out of step 5 rather than being imposed here, and the `while d < 5` clause this section used to carry fired on none of the fifteen cases when the driver replayed it (record §8). The band is **not** 4–9, which this section assumed before the rig ran.
8. Explicit `c:scaling/c:min`, `c:max`, `c:majorUnit` each override their computed value (others recomputed around them). `c:logBase` → linear scale used, W4016, occurrence unsupported. `c:orientation maxMin` flips the mapping.
Major ticks at axisMin + i·u; tick marks per `c:majorTickMark`, whose **default when the element is absent is `cross`** — measured on the rig at build 16.0.20326 by stripping the element and reading back `xlTickMarkCross`, drawn as a rule 5.63 pt long across the axis line in the axis colour (same record, §12); `out` / `in` / `none` honoured literally; **`out`'s 2.25 pt outward length is unmeasured** — the rig read the absent-element default and never authored an explicit tick mark to draw (record §16 (9)). Minor ticks/gridlines not rendered (W4011, approximated if present). Major gridlines: when `c:majorGridlines` present — Line ops across the plot at each tick, 0.75 pt sRGB(217,217,217). Labels: each tick value formatted per §6-numFmt, font §7, right-aligned 2 pt left of tick (or below for horizontal value axis).

Category axis: line along the plot edge at the value-axis zero crossing (crosses autoZero; if 0 outside [axisMin,axisMax], the edge nearest zero). Tick marks at slot boundaries (crossBetween=between). Labels centred per slot, drawn in the reserved band; when the axis line is interior (negative bars) labels remain in the band adjacent to the plot edge. Label skipping: `maxLabelWidth` = widest label at axis font + 4 pt; `N = ceil(n × maxLabelWidth / axisLengthPt)`; render labels where `i mod N == 0`; explicit `c:tickLblSkip`/`c:tickMarkSkip` override. `c:dateAx` → **§5.2**.

At M1S the axis is treated as a category axis, W4017, approximated — and **W4017 is earned rather than precautionary**. Measured on the rig at build 16.0.20326 (`docs/internal/oracle-probes/FS-05-open-1-13.md` §10): for a date column Excel chooses `c:dateAx` of its own accord, writes `c:baseTimeUnit val="days"` and `c:auto val="1"`, and writes **no `c:tickLblSkip` and no `c:tickMarkSkip` at all** — so the skip elements are not the carrier of its label density and the formula above cannot reproduce it. Over thirty points three days apart Excel drew thirteen labels **seven days** apart, on a time grid that eleven of them share with no data point, and rotated them. The category-axis treatment therefore puts the labels in visibly different places, which is exactly what W4017 says.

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

Measured on the rig at build 16.0.20326 over an 18-series line chart, matching all twelve variant colours exactly (`docs/internal/oracle-probes/FS-05-open-1-13.md` §6). The darker variant comes **before** the lighter one, and the transform is on HSL luminance rather than per channel in RGB.

Explicit `c:spPr`/`c:dPt/c:spPr` solidFill overrides; gradient/pattern/picture fills → solid of first stop/foreground, W4015, approximated. Marker fill = line colour unless `c:marker/c:spPr` overrides.

Text defaults (overridable by `c:txPr`/`c:title/c:tx/c:rich` run properties; fonts resolved and shaped by Rendlio.Text): family = theme minor latin (script fallback per FS-06 §6); title 14 pt regular sRGB(89,89,89); axis labels, axis titles, legend, data labels **9 pt** sRGB(89,89,89). Both sizes are measured on the rig at build 16.0.20326, on three paths that agree — the drawn spans, Excel's own `ChartTitle.Font.Size` / `TickLabels.Font.Size` / `LegendEntry.Font.Size`, and the `<a:defRPr sz="1400"/>` and `sz="900"` its writer emits (same record, §12). The measurement was taken with the workbook's Normal font at 11 pt and the run did not vary it, so whether the 9 pt tracks the Normal font is not established (record §16). Axis lines 0.75 pt sRGB(217,217,217); series lines 2.25 pt; chart border 0.75 pt sRGB(217,217,217); chart fill theme bg1 — every one of those four measured and confirmed on the same run.

## 8. Markers

`c:marker/c:symbol` values and vector construction (side/diameter = `c:size` default 5 pt, centred on the point; filled shapes = FillPath, stroked = StrokePath 0.75 pt): circle (4-Bézier, k=0.5523); square; diamond (rotated square); triangle (up, equilateral); x (two crossed lines); plus (two lines); dash (short horizontal line 0.75×size); dot (filled bar 0.5×size long and 0.19×size tall); star (x plus vertical line); none → no marker. Unknown name → circle + W4014. The 5 pt default size, the 0.75 pt pen and `dot`'s proportions are measured on the rig at build 16.0.20326 (`docs/internal/oracle-probes/FS-05-open-1-13.md` §5, §12).

**`auto`, and a `c:marker` with no `c:symbol` child, take a cycle by series index** — not a circle. Measured on the rig at build 16.0.20326 on two arms of one eight-series chart (the symbol replaced by `auto`, and the element removed) and on two independent read-outs (the shapes Excel drew, and the `MarkerStyle` its own reader resolved), which agree:

| series index j (1-based) | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|---|---|---|---|---|---|---|---|---|
| symbol | diamond | square | triangle | x | star | circle | plus | dot |

The cycle repeats with period 8 for j > 8 — a decision of this section, since the rig authored eight series and did not measure a ninth. Note that no modern Excel *writes* `auto`: it writes an explicit `c:symbol` per series, so the `auto` and absent arms are reached by files other writers produce, and by files Excel wrote before this build.

## 9. Legend

Entries: one per series in document order (name §2); pie/varyColors single-series → one per category, swatch = point colour.

Every constant below is measured on the rig at build 16.0.20326 over eight legend pages — positions r, l, t, b, tr, overlay, long names, and one line-family page — on two agreeing paths, the drawn geometry and Excel's own `Legend`/`LegendEntry` rectangles (`docs/internal/oracle-probes/FS-05-open-1-13.md` §9):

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

Everything above is written for **M1S** and none of it runs at M1: no chart is drawn, so a chart's
frame is left as the sheet beneath it renders. That absence is **reported per construct**, because
`docs/RUBRIC.md` §8 builds *O(f)* from **tag ids** and requires a `features[]` entry whose `id` is
the tag — so a single "a chart is present" id would leave every per-family tag failing. §12 is that
reporting stage. It renders nothing and it is replaced construct by construct as the families land.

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
| more than two axis elements in one `c:plotArea` | `F-CHT-secondary-axis` | §1, W4019 — a proxy, and the one the rig endorses: both shapes Excel authors for a secondary axis (a column/line combo, and two scatter plots on separate pairs) declare exactly **four** axis elements, the fourth being a `c:delete val="1"` axis Excel writes rather than omits (`docs/internal/oracle-probes/FS-05-open-1-13.md` §11) |
| `c:majorGridlines` | `F-CHT-gridlines` | §5 |
| `c:legend` | `F-CHT-legend` | §9 |
| `c:title`, at chart or axis level | `F-CHT-title` | §4.2, and the registry row's own title |
| `c:symbol` whose `@val` is not `none`, **or a `c:marker` whose parent is `c:ser` and which has no `c:symbol` child** | `F-CHT-markers` | §8 — the second arm is measured: a chart whose `c:symbol` elements are removed still draws the §8 cycle, so a bare `c:marker` on a series is a marker (`docs/internal/oracle-probes/FS-05-open-1-13.md` §5). The parent test is what keeps `<c:marker val="1"/>` out: that is a **different element** — a show-markers flag, a direct child of `c:lineChart`, childless by definition — and keying on it would report a marker for a chart whose every series says `none`. |
| `c:numFmt` whose parent is `c:valAx`, `c:catAx` or `c:dateAx` | `F-CHT-axis-numfmt` | §5's axis-number-format paragraph |
| `c:ser` | `F-CHT-series-colors` | §7 — a series has to be given a colour and §7 is the rule that gives it. The narrower reading (only a series with no explicit `c:spPr` solidFill) is **rejected**: Excel writes no explicit colour for series 1–6 of an 18-series chart and does write one for 7–18 (`docs/internal/oracle-probes/FS-05-open-1-13.md` §6), so that reading fires on some series of a chart and not others, at a granularity §12 — which reports per part — cannot express. |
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
(`docs/internal/oracle-probes/FS-05-open-1-13.md` §14): Excel writes `a:blipFill` on a `c:dPt/c:spPr`
and on the chart area, both `r:embed`-ing **one** `image` relationship from the chart part, so a
single media part can serve two fills of one chart. An id per fill would put a second and a third
sentence about one absent chart into the report, which is the double-count FS-01 §2.1 refuses for the
sheet background; the question can be re-opened against a fixture when the families render and W4015
starts firing per fill, which is the point at which a per-fill claim would say something the
chart-level entry does not.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-CHT-column-clustered | clustered column charts | M1S |
| F-CHT-bar-clustered | clustered bar charts | M1S |
| F-CHT-line | line charts (standard grouping) | M1S |
| F-CHT-pie | pie charts (single series) | M1S |
| F-CHT-area | area charts (standard grouping) | M1S |
| F-CHT-scatter | XY scatter charts | M1S |
| F-CHT-axis-value | value axis auto-scaling + explicit overrides | M1S |
| F-CHT-axis-category | category axis incl. label skipping | M1S |
| F-CHT-gridlines | major gridlines | M1S |
| F-CHT-legend | legend positions r/l/t/b/tr | M1S |
| F-CHT-title | chart and axis titles | M1S |
| F-CHT-markers | line/scatter markers | M1S |
| F-CHT-axis-numfmt | axis label number formats (sourceLinked/explicit) | M1S |
| F-CHT-series-colors | how a series is coloured (accent cycle + luminance variants) | M1S |
| F-CHT-smooth | smoothed line/scatter curves | M4 |
| F-CHT-manual-layout | manual plot-area layout | M4 |
| F-CHT-data-labels | data labels (value) | M4 |
| F-CHT-secondary-axis | secondary value axes | M4 |
| F-CHT-date-axis | true date axis behaviour | M4 |
| F-CHT-pie-explosion | exploded pie slices | M4 |
| F-CHT-stacked | stacked/percentStacked groupings | M6 |
| F-CHT-other | doughnut/radar/bubble/stock/surface/ofPie/3-D/chartEx | M6 |

## Warning codes

| code | severity | message template | when |
|---|---|---|---|
| W4001 | warn | Series '{name}' has no cached values; rendered as no-data | numCache/strCache absent |
| W4002 | warn | Chart type {element} not supported; plot omitted | non-M1S chart-type child |
| W4003 | warn | Grouping '{grouping}' not supported; series not rendered | stacked/percentStacked |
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
the rig, `docs/internal/oracle-probes/FS-05-open-1-13.md` §7 — that a **negative** pie value is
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
| CHT/line-markers-gaps | markers, blanks (gap/zero/span), smooth flag | vertices; run splitting; W4004 |
| CHT/pie-firstsliceang | firstSliceAng 90, dPt colours, explosion | slice angles; per-point colours; W4007 |
| CHT/area-basic | 2 series, gaps, negatives | polygons incl. baseline; overpaint order |
| CHT/scatter-styles | all 6 scatterStyle values, string xVal | style matrix; ordinal fallback + W4009 |
| CHT/axis-autoscale-matrix | data ranges spanning signs/magnitudes per family | axisMin/Max/unit table per §5 steps 1–7 |
| CHT/axis-explicit | c:min/c:max/c:majorUnit, maxMin, delete, logBase | overrides; W4016 |
| CHT/category-label-skip | 60 long labels | N per formula; rendered subset |
| CHT/legend-positions | r/l/t/b/tr, overlay, long names | reserves; wrapping/truncation; W4012 |
| CHT/series-color-cycle | 18 series line chart | full cycle incl. §7's luminance variants |
| CHT/numfmt-sourcelinked | linked + explicit formatCode axes | label strings via FS-02 |
| CHT/no-cache-detect | series without caches; empty chart | no-data render; W4001; empty default axis |
| CHT/unsupported-detect | stacked, doughnut, 3-D, chartEx, secondary axis | W4002/W4003/W4019; report statuses |
| CHT/title-legend-text | rich-run title, axis titles, txPr overrides | fonts/sizes/colours; vertical stack + W4010 |
| CHT/detect-families | one chart part per §12 row: the six M1S families, a stacked grouping, an M6 family, a chartEx, both axis kinds, a date axis, a secondary pair, gridlines, legend, titles, markers, an axis numFmt, smooth, a manual layout, live and deleted data labels, an explosion — and a malformed part. The same eight parts are §1–§2's model fixture, since every element the model reads is one §12's table already keys on | §12's whole table: one W4021 per part naming its chart-type children, every listed id `unsupported`, W4020 on the malformed part, exit 2. And §1–§2's model per part: series counts and cached values, category strings, axis ids/crossings/scaling, legend position, title runs, the manual layout, the marker, the explosion, the smooth flag, the deleted labels — with the malformed and dialect parts yielding **no model** |
| CHT/data-labels-defaults | 18 Excel-authored charts: the six families' default labels, every `c:dLblPos` token, a crowded plot, a money format | §4.8's default table (absent `c:dLblPos`), the token spellings, the baseline offsets, the cache-`formatCode` source |
| CHT/secondary-axis | a series moved to a second value axis on a bar and a line plot, and every series moved to it | §5.1: two chart-type elements, four axes, `crosses=max` on the right, gridlines on the primary only, independent scales |
| CHT/date-axis | a seven-day gap in daily dates, the same left to Excel, and a year of month ends | §5.2: positional time scale, ticks per base time unit, equal calendar months |
| CHT/smooth-curves | a smoothed and a straight line over one set of points, plus smoothed scatters at even and uneven x | §3.6: the ⅙ Catmull-Rom control points, the reflected endpoints, index parameterisation |
| CHT/manual-layout | `c:manualLayout` for an inner and an outer target, and the inner one repeated at a wider frame | §4.5: fractions of the chart area, `layoutTarget` inner vs outer |
| CHT/pie-explosion | an unexploded pie, whole-series explosion at 10/25/50, and one exploded slice | §3.3: `r_auto/(1+N/100)`, `(N/100)·r` along the mid-angle ray, and the per-point arm Open 21 carries |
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

## Open decisions

Rows 1–13 were put to the FS-13 §2 rig by RE-1240 and are struck below with their measurements;
the record is [`docs/internal/oracle-probes/FS-05-open-1-13.md`](../internal/oracle-probes/FS-05-open-1-13.md)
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
| 17 | Pie `bestFit` label placement. `docs/internal/oracle-probes/FS-05-m4-features.md` §3.7 fitted four slices and no single "centred at `k·r` along the mid-angle ray" model holds — the residual in the y equation ranges over 8 pt while the x equation gives `d` 70.0–74.7. `bestFit` is adaptive and four slices do not recover it | Export pies at several radii, slice counts and label widths, including labels Excel must push outside the slice; fit placement against slice width and label size rather than against radius alone; replace §4.8's 0.84·r fallback and retire W4013's last arm |
| 18 | What Excel does when two data labels would overlap. The twelve-column probe drew all twelve at `outEnd` with none dropped or displaced, but its bars rise monotonically so the labels never actually collided | Build a chart whose default labels must overlap — near-equal adjacent values at a small frame, and a pie with several thin slices; record whether Excel moves, drops, shrinks or overlaps them, and encode it in §4.8 |
| 19 | Whether Excel draws a leader line, and from where to where. `c:showLeaderLines` was written `0` by the probe build and no leader-line path was drawn, because every label stayed inside its slice | Force a label outside its slice (long category names on thin slices, or a label dragged out) with `c:showLeaderLines val="1"`; read the line's endpoints, width and colour out of the export; encode in §4.8 and lift §3.3's "Leader lines OUT" |
| 20 | Two date-axis questions one probe could not reach: how a **gap** is drawn at `months`/`years` granularity (the month probe's points are consecutive, so equal calendar stepping is pinned and gap behaviour is not), and the label **rotation angle** (Excel rotates rather than thins, and its PDF export draws rotated labels as glyph outlines, so the instrument reads their boxes and not their angle) | A month-granularity series with a deliberate multi-month gap, and a day series dense enough to force rotation; measure the gap's pitch and the label baseline's angle from the glyph-outline boxes or from a re-export at a larger frame; settle §5.2's W4010 arm against FS-05 Open 5's rotation op |
| 21 | The offset of a **single** exploded slice. The series-level law (`r = r_auto/(1+N/100)`, offset `(N/100)·r`) is exact over three magnitudes; a per-`c:dPt` explosion instead leaves the radius alone and moved the slice 10.88 pt at N=25 where that law predicts 24.76. 10.88 is within 0.13 pt of the distance to the chart-area edge, which is one sample against one boundary | Explode one slice at several N, at several mid-angles, and at two frame sizes, so a clamp is separated from a different law; if it is a clamp, state what it clamps against (chart area, plot rect, or the unexploded envelope) and replace §3.3's `min(…, d)` |
| 22 | Whether §4.8's label offsets scale with the label font. Every offset was measured at one size — the default 10 pt, exported at 9.96 — and the 6.1 pt shape-edge gap reproduces all of them at that size alone | Re-export the position matrix at 8, 14 and 24 pt labels; if the gap is constant the offsets are font-independent and §4.8 stands, if it tracks the font state the offsets as multiples of it |
| 23 | A data label of **more than one part**. Every chart this project probed showed the value alone (`c:showVal val="1"`, the other four flags `0`, which is what Excel writes for a label added with no further instruction), so nothing here measures what `c:separator` defaults to, nor the order Excel concatenates category name, series name, value and percentage in. The one reading taken — the object model’s `DataLabels.Separator`, which came back `1` rather than a string — does not answer it either | Turn the flags on in combination (value + category, value + percentage on a pie, all four) with and without an explicit `c:separator`, and read the written `c:dLbls` beside the rendered label text; encode the default and the part order in §4.8 and retire that arm of W4013 |
| 24 | The **top overhang** of an `outer` `c:manualLayout`. §4.5's outer arm predicts a top edge at 133.52 pt where the drawn axis box's top is 139.62 — 6.10 pt that step 4 reserves nothing for, while the same sheet's left, bottom and right edges land on step 4's own bands. One sheet, one font size, one frame: a half-label height, a fixed pad and a percentage of the band all fit 6.10 equally well | Author `outer` manual layouts at two frame heights, at two axis-label font sizes, and with the value axis deleted so the band is zero; read the axis box each time; if the overhang tracks the label height, state it as part of §4.5's outer rule and retire W4005's last arm |
| 25 | W4010's template says text was **rotated** and rendered upright or horizontal, which is not what §5.2's date-axis arm does — there the labels carry no rotation and the engine *thins* them. The code is right (the deviation is real and reportable) and the sentence is wrong for that arm. Changing a template is a byte-gated edit to the Warning table plus `ChartWarnings.cs`, and this task adds no `src/` change | Decide with FS-09 whether a second info code for thinned axis labels is warranted or W4010's template should be widened to cover both; if a new code, it lands with the M4 date-axis implementation rather than here |
| 26 | **What `{types}` names for a part whose root is outside ChartML**, where §12's two statements of it disagree. The W4021 paragraph defines `{types}` as "the comma-joined local names of the **chart-type children** the pass recognised … or `unknown` when it recognises none", and a root element is not a chart-type child — that reading gives `unknown`. §12's evidence table gives the last row's evidence as "a root element outside the ChartML namespace", and every other row's evidence element is exactly what `{types}` names — that reading gives the root's local name. The engine takes the second: `CHT/detect-families`' `dialect.xlsx` and both parts of `CHT/chartex` report `(chartSpace)`, pinned by `ChartPartsTests.A_root_outside_ChartML_is_the_other_families_row_and_stops_the_pass` and `ChartExFixtureTests`. Found by RE-1313 when FS-01 §2.1's row first put a real chartEx part in front of the pass and the fixture's README — which had said `unknown` — was checked against a run. | **Not an Excel question**, so no rig time: nothing here turns on what Excel does, only on which sentence §12 means. Decide the wording and make the two agree — either widen the `{types}` definition to "the element the reading was taken from", which is what the code does and what a reader of the sentence `Chart 'x' (chartSpace) not rendered.` would want, or stop naming the root and let `unknown` stand. Either way it moves the two tests above and `CHT/chartex`'s README; the second also moves `ChartFixtureTests`' `dialect.xlsx` message. |

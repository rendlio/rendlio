# FS-05 — Charts

Purpose: Defines how Rendlio.Charts renders DrawingML charts (ChartML, `c:` namespace) into IR vector ops using cached series values only (`c:numCache`/`c:strCache`; `c:f` is never evaluated). Covers the six M1-stretch families — clustered column, clustered bar, line, pie, area, XY scatter — their layout pipeline, axis algorithms, styling defaults, and the per-family certification checklist used for the M4/M5 ≥95% fidelity gates. Everything renders as FillPath/StrokePath/FillRect/Line/TextRun — no raster.

## Scope

| Capability | M1S | M4 | M5 | M6/OUT |
|---|---|---|---|---|
| c:barChart barDir bar/col, grouping clustered | In | certify ≥95% | — | — |
| c:barChart stacked/percentStacked | Detect → unsupported | — | — | M6 |
| c:lineChart (grouping standard), markers; c:smooth → straight + approximated | In | smooth Béziers | — | — |
| c:pieChart single series, firstSliceAng; explosion detect → approximated | In | explosion, labels | — | — |
| c:areaChart (grouping standard) | In | certify | — | — |
| c:scatterChart lineMarker/marker/line; smooth styles → straight + approximated | In | smooth curves | — | — |
| Automatic plot layout; manual c:layout | Auto (manual → approximated) | manual honoured | — | — |
| Data labels (value only, per-family default positions) | Detect → W4013 | In | — | — |
| Secondary value axes | Detect → unsupported | In | — | — |
| Date axis (c:dateAx) as category axis; log scaling | Approximated / linear+warn | date axis | — | log M6 |
| Doughnut, radar, bubble, stock, surface, ofPie, 3-D variants, chartEx | Detect → unsupported | — | — | M6 |
| CJK/RTL chart text hardening | Basic via Rendlio.Text | — | In | — |

## 1. Source model and anchoring

- A chart is referenced from `xl/drawings/drawingN.xml` via `xdr:graphicFrame/a:graphic/a:graphicData/c:chart/@r:id` → relationship to `xl/charts/chartN.xml` (`c:chartSpace`). Anchor geometry (twoCellAnchor/oneCellAnchor → frame rectangle in points, EMU/12700) is computed by the layout module (FS-03 §14, drawing anchors); Rendlio.Charts receives `frameRect` in **sheet points, plus the page transform** — *not* in page coordinates. The two are different contracts and the distinction is load-bearing: a chart is laid out **once** and emitted once per page that holds part of it, so a frame straddling a horizontal break would have to be laid out twice, at two origins, if its rectangle arrived already projected. Sheet points are also what FS-03 §5.3's closing paragraph asks for — scale is applied "at emission", to every coordinate, font size and glyph advance alike — so a chart lays out at its true size and the transform multiplies the result. The seam is `Rendlio.Layout.IChartFramePainter`: `Plan(ChartFramePlanRequest)` is called once per (selected sheet, chart frame) with the sheet-space rectangle and FS-09 §2's location, and the plan it returns is painted once per page with that page's own `FrameTransform` and clip rectangle. Every report entry the decision to draw owes is written from `Plan` and never from the paint, which is what keeps a straddling chart's counts at one (FS-00 §3 R2).
- Chart style parts (`chartStyleN.xml`, `colorsN.xml`, MS extensions) are ignored at M1S; built-in defaults in §7 approximate the Office 2013+ look (W4018). `chartEx` parts (`cx:` treemap/sunburst/etc.) → W4002, F-CHT-other.
- Structure consumed: `c:chartSpace/c:chart` → `c:title`, `c:autoTitleDeleted`, `c:plotArea` (one or more chart-type children + `c:catAx`/`c:valAx`/`c:dateAx`), `c:legend`, `c:dispBlanksAs`, `c:spPr`, `c:txPr`. **At M1 the part is fully parsed into a `ChartSpace` model** — that list, plus §2's series extraction with its cached values, its `c:spPr`/`c:txPr` styling and its DrawingML colours resolved to sRGB through FS-01 §6.7 — and **nothing is rendered from it**. The model carries what the file states and applies none of the defaults below, because every one of them belongs to the section that states it and a model that had substituted one could not tell a file that asked for it from a file that asked for nothing (Open 1 turns on exactly that difference). What the compat report carries until the families below land is still **§12**, whose element-name pass runs over the same part.
- Combo plots: every supported chart-type child of `c:plotArea` renders in document order on the shared axes; unsupported children → W4002. Series whose `c:axId` pair resolves to a second value axis → W4019, not rendered (M4).

## 2. Series data extraction (cached values only)

Per `c:ser`: name from `c:tx/c:strRef/c:strCache/c:pt[0]` (fallback `"Series N"`, 1-based); categories from `c:cat` (`c:strRef/c:strCache` or `c:numRef/c:numCache`; `c:multiLvlStrRef` → leaf level only, W4009); values from `c:val/c:numRef/c:numCache` (scatter: `c:xVal`, `c:yVal`). Each cache gives `ptCount` and sparse `c:pt idx` entries; missing idx = blank point. `c:pt/@formatCode` or cache-level `c:formatCode` feeds FS-02. A series with no value cache renders as no-data: it occupies a legend entry and a colour slot but plots nothing; W4001, feature occurrence approximated. If NO series has a cache, axes render with the empty default scale (§5 step 1) and the plot area is empty.

Category count n = max over series of ptCount(cat/val). Category labels: strings from strCache; numCache → formatted per its formatCode; absent c:cat → "1".."n".

## 3. Family geometry

Throughout: plot rect P (left,top,width W,height H). Value→pixel mapping for a vertical value axis: `y(v) = P.bottom − (v − axisMin)/(axisMax − axisMin) × H` (orientation maxMin mirrors). Category slot width `S = W/n` (slots left→right for `barDir=col`, line, area; `barDir=bar`: slots bottom→top, i.e. first category at the BOTTOM, S = H/n, axes swapped; `c:orientation` val maxMin on either axis reverses that axis).

### 3.1 Clustered column/bar (c:barChart, grouping=clustered)

m = series count (including no-data series). `gapWidth` default 150 when the element is absent; `overlap` default 0 when absent (Excel writes −27 explicitly for new charts — see Open 1). With `g = gapWidth/100`, `o = overlap/100`:
1. bar width `b = S / (m − (m−1)·o + g)`.
2. group width `gw = b × (m − (m−1)·o)`; group start within slot i: `x0 = P.left + i·S + (S − gw)/2`.
3. series j bar x: `x_j = x0 + j·b·(1−o)`, width b.
4. bar extent: from `y(clamp(0, axisMin, axisMax))` to `y(clamp(v, axisMin, axisMax))` → FillRect (negative values extend past the zero line). No outline by default; `c:spPr/a:ln` honoured when explicit.
barDir=bar: identical maths on the transposed axes. Stacked/percentStacked: series not rendered, W4003, F-CHT-stacked unsupported.

### 3.2 Line (c:lineChart)

Point x: `x_i = P.left + (i + 0.5)·S` (crossBetween=between default; `midCat`/`crossBetween=midCat` same at M1S). Polyline through numeric points as StrokePath, width 2.25 pt, series colour; `c:smooth val=1` → straight segments + W4004 (approximated; Catmull-Rom→cubic Bézier at M4). Blanks per §6. Markers per §8 when `c:marker/c:symbol` ≠ none (line-family default: none unless element present; symbol `auto` → circle, W4014-adjacent rule, see Open 2). grouping stacked/percentStacked → W4003.

### 3.3 Pie (c:pieChart)

First `c:ser` only; extra series → W4006, skipped. Values: numeric, > 0; non-positive/non-numeric → slice skipped, W4008 (see Open 4). `sum = Σv`. Start angle `A0 = firstSliceAng` degrees (default 0) clockwise from 12 o'clock; slice i sweep `θ_i = v_i/sum × 360°`, drawn clockwise in point order. Centre = plot rect centre; radius `r = 0.40 × min(W,H)` (see Open 4). Slice path: MoveTo(centre) → LineTo(arc start) → arc → close, arc split into ≤90° segments each drawn as a cubic Bézier with control-point factor `k = 4/3 × tan(θseg/4)`: for a segment from angle α to α+θseg on radius r, control points are `p0 + k·r·tangent(α)` and `p3 − k·r·tangent(α+θseg)`. Slice colours: per-point cycle (§7) unless `c:dPt/c:spPr` solidFill overrides. `c:explosion` → rendered unexploded, W4007, approximated. Leader lines OUT. `varyColors` default 1 for pie.

### 3.4 Area (c:areaChart, grouping=standard)

Same x positions as line. Baseline `yb = y(clamp(0, axisMin, axisMax))`. For each contiguous run of numeric points (gaps split runs, §6): FillPath polygon (x_first,yb) → (x_i, y(v_i))… → (x_last,yb) → close, fill = series colour at 100% (later series paint over earlier). Stacked/percentStacked → W4003. Outline: none by default.

### 3.5 Scatter (c:scatterChart)

`c:scatterStyle` val: `marker`/`none` → markers only; `lineMarker` → line + markers; `line` → line only; `smooth`/`smoothMarker` → straight-line rendering + W4004, approximated (true curves M4). X from `c:xVal` numCache; strCache or missing → ordinal 1..n, W4009. Y from `c:yVal`. Both axes are value axes scaled per §5 WITHOUT the include-zero rule. Points sorted by document idx (not by x). Line width 2.25 pt; markers per §8 (scatter default symbol when `auto`/absent: circle, size 5).

## 4. Layout pipeline

1. `rect_chart = frameRect`. Paint chart-area fill (default theme bg1) and border (default 0.75 pt sRGB(217,217,217)); `c:roundedCorners` ignored (square, W4018-class info). Inner rect = rect_chart inset 6 pt on all sides.
2. Title: shown if `c:title` present, or `autoTitleDeleted=0` and exactly one series with a name (title = that name). Text from `c:title/c:tx/c:rich` runs, else the auto name. Font default 14 pt (§7). Wrap to inner width; reserve top band `h = wrappedTextHeight + 6 pt`; title centred horizontally in the band; inner.top += h.
3. Legend (`c:legend`, default position `r`, `c:overlay` default 0): entry list per §9. Reserve (overlay=0): pos r/l → width `min(maxEntryWidth + 8 pt, 0.30 × inner.width)` on the right/left; pos t/b → height `min(rowsHeight + 4 pt, 0.30 × inner.height)` top/bottom; pos tr → same reserve as r, legend box anchored to the top of the band. overlay=1 → no reserve; drawn last over the plot.
4. Axis reserves (axis-based families; pie skips 4–6): bottom band = category label height (font line height = 1.2 × size; only horizontal labels at M1S) + 2 pt gap + 2.25 pt tick; left band = max formatted value-label width + 2 pt + 2.25 pt tick. Axis titles add one line height + 2 pt each (category: below bottom band; value: left of left band, vertical text per §10). `c:delete val=1` on an axis → its line/ticks/labels are omitted but its reserve is dropped and its scale still computed.
5. `rect_plot` = remaining rect. `c:plotArea/c:layout/c:manualLayout` present → ignored at M1S, W4005, approximated (honoured M4: x/y/w/h fractions of chart area, layoutTarget inner).
6. Compute axis scales (§5); draw plot-area fill (default none), major gridlines (§5), axis lines and ticks, axis labels (§5), axis titles.
7. Draw series geometry (§3) wrapped in Save → ClipRect(rect_plot) → ops → Restore. Paint order: chart fill → plot fill → gridlines → series (document order; within bar family, series back-to-front = document order) → axis lines/ticks/labels → title → legend.
8. Data labels: M4 (defaults: col/bar outEnd, line/scatter t (above), pie bestFit, area ctr). At M1S if `c:dLbls` requests them → W4013, approximated.

## 5. Axes

Value-axis auto scale — given plotted numeric data (union over all rendered series on the axis) dMin, dMax:
1. No data → axisMin 0, axisMax 1, unit 0.2; go to step 8.
2. If dMin == dMax == v: dMin = v − max(|v|/2, 0.5); dMax = v + max(|v|/2, 0.5).
3. Include-zero (bar/column/area only): if dMin > 0 → dMin = 0; if dMax < 0 → dMax = 0. Line/scatter: never forced (zero appears only if data crosses it).
4. Pad: `pad = 0.05 × (dMax − dMin)`; if dMin ≠ 0 → dMin −= pad; if dMax ≠ 0 → dMax += pad (see Open 6).
5. Unit ladder: `span = dMax − dMin`; `rough = span/5`; `k = floor(log10(rough))`; `f = rough/10^k`; `u = (f ≤ 1 ? 1 : f ≤ 2 ? 2 : f ≤ 5 ? 5 : 10) × 10^k`.
6. Snap: `axisMin = floor(dMin/u)×u`; `axisMax = ceil(dMax/u)×u`; divisions `d = (axisMax − axisMin)/u`.
7. While d > 9: u = next ladder step up ({1,2,5}×10^k sequence), re-snap. Then while d < 4: candidate u' = next step down; if it yields d ≤ 9 adopt and re-snap, else stop.
8. Explicit `c:scaling/c:min`, `c:max`, `c:majorUnit` each override their computed value (others recomputed around them). `c:logBase` → linear scale used, W4016, occurrence unsupported. `c:orientation maxMin` flips the mapping.
Major ticks at axisMin + i·u; tick marks per `c:majorTickMark` (out default: 2.25 pt outward; in / cross / none honoured literally). Minor ticks/gridlines not rendered (W4011, approximated if present). Major gridlines: when `c:majorGridlines` present — Line ops across the plot at each tick, 0.75 pt sRGB(217,217,217). Labels: each tick value formatted per §6-numFmt, font §7, right-aligned 2 pt left of tick (or below for horizontal value axis).

Category axis: line along the plot edge at the value-axis zero crossing (crosses autoZero; if 0 outside [axisMin,axisMax], the edge nearest zero). Tick marks at slot boundaries (crossBetween=between). Labels centred per slot, drawn in the reserved band; when the axis line is interior (negative bars) labels remain in the band adjacent to the plot edge. Label skipping: `maxLabelWidth` = widest label at axis font + 4 pt; `N = ceil(n × maxLabelWidth / axisLengthPt)`; render labels where `i mod N == 0`; explicit `c:tickLblSkip`/`c:tickMarkSkip` override. `c:dateAx` → treated as category axis, labels formatted via its numFmt, W4017, approximated.

Axis number formats: `c:numFmt @sourceLinked=1` (or element absent) → formatCode of the first cached point that has one, else General; explicit `@formatCode` → used directly. All formatting through the FS-02 engine, workbook locale rules.

## 6. Blanks and no-data

`c:dispBlanksAs` (chart-level, default `gap`): `gap` → point omitted; line/scatter polylines break into runs; area polygons split per run; bar slot empty; pie slice skipped. `zero` → value 0 substituted. `span` (line/scatter only) → straight segment connects the numeric neighbours (rendered at M1S); for other families treated as gap. Error cached values are treated as blank points.

## 7. Colours, fonts, defaults

Series colour cycle (also per-point when varyColors applies: pie always; other families when `c:varyColors val=1` and m == 1): index j → `k = j mod 6`, base = theme accent(k+1); `r = floor(j/6) mod 3`: r=0 base; r=1 lighter `c' = round(c + (255−c)×0.40)`; r=2 darker `c' = round(c×0.75)` per channel (cycle period 18; see Open 3). Explicit `c:spPr`/`c:dPt/c:spPr` solidFill overrides; gradient/pattern/picture fills → solid of first stop/foreground, W4015, approximated. Marker fill = line colour unless `c:marker/c:spPr` overrides.

Text defaults (overridable by `c:txPr`/`c:title/c:tx/c:rich` run properties; fonts resolved and shaped by Rendlio.Text): family = theme minor latin (script fallback per FS-06 §6); title 14 pt regular sRGB(89,89,89); axis labels, axis titles, legend, data labels 10 pt sRGB(89,89,89). Axis lines 0.75 pt sRGB(217,217,217); series lines 2.25 pt; chart border 0.75 pt sRGB(217,217,217); chart fill theme bg1.

## 8. Markers

`c:marker/c:symbol` values and vector construction (side/diameter = `c:size` default 5 pt, centred on the point; filled shapes = FillPath, stroked = StrokePath 0.75 pt): circle (4-Bézier, k=0.5523); square; diamond (rotated square); triangle (up, equilateral); x (two crossed lines); plus (two lines); dash (short horizontal line 0.75×size); dot (filled circle 0.5×size); star (x plus vertical line); auto → circle (Open 2); none → no marker. Unknown name → circle + W4014.

## 9. Legend

Entries: one per series in document order (name §2); pie/varyColors single-series → one per category, swatch = point colour. Sample: line/scatter families → horizontal line 13.5 pt long at series width/colour with the series marker centred on it; bar/area/pie → 7.5 pt filled square. Sample→text gap 3 pt; entry line height = 1.3 × font size; vertical entry padding 2 pt. Layout: pos r/l/tr → single column, entries top-down; entry text wider than 0.30 × inner.width → ellipsis-truncated; column taller than available height → additional columns while total width ≤ reserve cap, then remaining entries clipped + W4012. pos t/b → rows filled left→right with 10 pt gaps, wrapping; rows beyond the 0.30 height cap clipped + W4012. Legend box: no fill/border by default.

## 10. Rotated text

The IR has no rotation/transform op at M1S. Value-axis titles (`vert270` semantics) are rendered as an upright-glyph vertical stack: one TextRun per grapheme cluster with shared x and descending yBaseline steps of 1.1 × font size; status approximated, W4010. True rotation is an FS-08 IR extension targeted M4 (Open 5). `c:txPr/a:bodyPr/@rot` on axis labels → labels rendered horizontal + W4010.

## 11. Per-family fixture assertions (feeding M4/M5 certification)

Every assertion below is a **fixture-level assertion** (golden IR ± stated tolerances; positions ±0.5 pt, angles ±0.1°, colours exact sRGB) evaluated by the harness per chart of that family; its findings feed the harness's chart-frame probing and `M-CHART-STRUCT` adjudication (FS-13 §3, RUBRIC §3.2). Certification arithmetic is owned entirely by **RUBRIC §9**: a family certifies when ≥95% of its tagged files show zero chart-attributed CRITICAL/MAJOR findings, with a minimum population of 15 tagged files. Assertion ids `CHT-<family>-Snn/Fnn` name fixture assertions, not rubric rules.

Shared assertions S1–S8 (all families): S1 chart area rect/fill/border; S2 title text, font, centring; S3 legend position, entry order, sample colours; S4 value-axis min/max/unit exactly per §5 and label strings per FS-02; S5 gridline count and positions; S6 series/point colours per §7 cycle and spPr overrides; S7 no-cache series → no-data handling, W4001, report status approximated; S8 two runs produce byte-identical deterministic IR.

| Family | F-assertions |
|---|---|
| column-clustered | F1 bar count = numeric points; F2 bar width per §3.1(1); F3 bar x per §3.1(2–3); F4 bar heights map to scale; F5 negatives cross zero line; F6 explicit gapWidth/overlap honoured; F7 category label text/skip/centring |
| bar-clustered | F1–F6 as columns on transposed axes; F7 first category at bottom, maxMin reverses; F8 value-axis labels below plot |
| line | F1 vertex coordinates per §3.2; F2 gap/zero/span behaviours; F3 marker symbol/size/colour per point; F4 smooth flag → straight + W4004; F5 line width/colour; F6 category x at slot centres; F7 no forced zero on value axis |
| pie | F1 slice angles = v/sum×360 and sum 360; F2 firstSliceAng start; F3 clockwise point order; F4 per-point colours incl. dPt overrides; F5 extra series skipped + W4006; F6 non-positive values skipped + W4008; F7 radius/centre per §3.3 |
| area | F1 polygon vertices incl. baseline; F2 gap splits polygons; F3 overpaint order = series order; F4 baseline at zero crossing; F5 forced zero on value axis; F6 category x at slot centres |
| scatter | F1 x from xVal, y from yVal mapping; F2 no include-zero on either axis; F3 scatterStyle line/marker combinations; F4 smooth styles → straight + W4004; F5 ordinal fallback for string xVal + W4009; F6 point order by idx; F7 marker geometry per §8 |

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
alone, and the chartEx URI is deliberately not written down here because no in-tree artefact states
it (**Open 13**).

**One sentence per part.** **W4021** (warn), whose `{name}` is the OPC part name and whose `{types}`
is the comma-joined local names of the chart-type children the pass recognised — distinct, in
document order — or `unknown` when it recognises none. A part reached by a `chart` relationship is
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
| `c:doughnutChart`, `c:radarChart`, `c:bubbleChart`, `c:stockChart`, `c:surfaceChart`, `c:surface3DChart`, `c:ofPieChart`, `c:bar3DChart`, `c:line3DChart`, `c:pie3DChart`, `c:area3DChart`, **or a root element outside the ChartML namespace** — a `cx:chartSpace` chartEx part, or any later dialect | `F-CHT-other` | §1 and the scope table's last row; **Open 13** for how a chartEx part is reached |
| `c:valAx` | `F-CHT-axis-value` | §5 |
| `c:catAx` | `F-CHT-axis-category` | §5 |
| `c:dateAx` | `F-CHT-date-axis` | §5, W4017 |
| more than two axis elements in one `c:plotArea` | `F-CHT-secondary-axis` | §1, W4019 — a proxy, **Open 9** |
| `c:majorGridlines` | `F-CHT-gridlines` | §5 |
| `c:legend` | `F-CHT-legend` | §9 |
| `c:title`, at chart or axis level | `F-CHT-title` | §4.2, and the registry row's own title |
| `c:symbol` whose `@val` is not `none` | `F-CHT-markers` | §8, **Open 10** |
| `c:numFmt` whose parent is `c:valAx`, `c:catAx` or `c:dateAx` | `F-CHT-axis-numfmt` | §5's axis-number-format paragraph |
| `c:ser` | `F-CHT-series-colors` | §7 — a series has to be given a colour and §7 is the rule that gives it, **Open 11** |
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
FS-01 §2.1 gives for keeping the sheet background out of `F-IMG-*`. Whether a chart-sourced picture
fill deserves a registry id once the families render is **Open 12**.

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
| F-CHT-series-colors | accent cycle + tint/shade variants | M1S |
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
| W4004 | info | Smoothed line rendered as straight segments | c:smooth=1 / smooth scatterStyle |
| W4005 | info | Manual plot-area layout ignored; automatic layout used | c:manualLayout at M1S |
| W4006 | warn | Pie chart has {n} extra series; only the first rendered | >1 c:ser in pieChart |
| W4007 | info | Pie slice explosion ignored | c:explosion > 0 |
| W4008 | warn | Pie value at idx {i} non-positive or non-numeric; slice skipped | §3.3 |
| W4009 | info | Non-numeric or multi-level category/X data coerced to ordinal indices | §2/§3.5 |
| W4010 | info | Rotated chart text rendered as upright glyph stack / horizontal | §10 |
| W4011 | info | Minor gridlines/ticks not rendered | c:minorGridlines present |
| W4012 | info | Legend entries clipped after {n} | §9 overflow |
| W4013 | info | Data labels not rendered at this milestone | c:dLbls at M1S |
| W4014 | warn | Unknown marker symbol '{name}'; circle used | §8 |
| W4015 | info | Gradient/pattern/picture fill approximated as solid | §7 |
| W4016 | warn | Logarithmic axis unsupported; linear scale used | c:logBase |
| W4017 | info | Date axis treated as category axis | c:dateAx |
| W4018 | info | Chart style part ignored; built-in defaults used | chartStyleN.xml present |
| W4019 | warn | Series bound to secondary axis not rendered | second valAx pair |
| W4020 | error | Chart XML malformed ({detail}); chart skipped | parse failure in chart part |
| W4021 | warn | Chart '{name}' ({types}) not rendered. | §12: a chart part is present at M1, before any family renders |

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
| CHT/series-color-cycle | 18 series line chart | full cycle incl. tint/shade variants |
| CHT/numfmt-sourcelinked | linked + explicit formatCode axes | label strings via FS-02 |
| CHT/no-cache-detect | series without caches; empty chart | no-data render; W4001; empty default axis |
| CHT/unsupported-detect | stacked, doughnut, 3-D, chartEx, secondary axis | W4002/W4003/W4019; report statuses |
| CHT/title-legend-text | rich-run title, axis titles, txPr overrides | fonts/sizes/colours; vertical stack + W4010 |
| CHT/detect-families | one chart part per §12 row: the six M1S families, a stacked grouping, an M6 family, a chartEx, both axis kinds, a date axis, a secondary pair, gridlines, legend, titles, markers, an axis numFmt, smooth, a manual layout, live and deleted data labels, an explosion — and a malformed part. The same eight parts are §1–§2's model fixture, since every element the model reads is one §12's table already keys on | §12's whole table: one W4021 per part naming its chart-type children, every listed id `unsupported`, W4020 on the malformed part, exit 2. And §1–§2's model per part: series counts and cached values, category strings, axis ids/crossings/scaling, legend position, title runs, the manual layout, the marker, the explosion, the smooth flag, the deleted labels — with the malformed and dialect parts yielding **no model** |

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

| # | Question | Discovery task |
|---|---|---|
| 1 | Rendering default when c:overlap is ABSENT: 0 per ECMA or Excel's −27? | Build chart, strip c:overlap from XML, open in Excel, measure bar spacing; encode in §3.1 |
| 2 | Excel's `auto` marker symbol cycle per series index | Legacy line chart with 8 series, symbol auto; screenshot; encode table in §8 |
| 3 | Tint/shade factors for series 7–18 (0.40 lighter / 0.75 darker assumed) | 18-series chart in Excel; eyedrop colours; calibrate §7 |
| 4 | Pie auto radius fraction (0.40 assumed) and negative-value handling | Pie fixtures at 3 frame sizes + one negative value; measure; fix §3.3 |
| 5 | IR rotation op for true 90° axis titles | Coordinate FS-08 extension (Transform or RotatedTextRun) for M4; until then §10 stands |
| 6 | Axis padding fraction (0.05 assumed) and single-value expansion | Fixture matrix vs Excel-rendered axis bounds; calibrate §5 steps 2 and 4 |
| 7 | Legend metrics (sample sizes, gaps, caps) calibration | Overlay Excel screenshots for r/b positions; tune §9 constants |
| 8 | dateAx label/tick behaviour when treated as category axis | Date-axis fixture; compare label density vs c:tickLblSkip; refine §5 |
| 9 | §12 detects a secondary value axis as "more than two axis elements in one c:plotArea". §1's rule is narrower — a *series* whose `c:axId` pair resolves to the second value axis — so a plot that declares four axes and binds every series to the primary pair is over-reported, and a combo of two scatter plots on separate pairs (four `c:valAx`, no `c:catAx`) is the case the axis count catches and an "extra valAx" test would miss | Build a two-axis combo chart and a scatter-on-secondary chart in Excel, save, read the `c:axId`/`c:crossAx` graph out of each; decide whether §12 resolves axIds or keeps the count, and encode it |
| 10 | §12 keys `F-CHT-markers` on `c:symbol` with `@val` not `none`. §3.2 also gives a marker to `c:marker` with **no** `c:symbol` child (symbol `auto` → circle), and `<c:marker val="1"/>` under `c:lineChart` is a different element — a show-markers flag, not a marker spec. So a legacy chart that shows auto markers through the flag alone is not detected | Save a line chart in Excel with markers on and no explicit symbol; read the written `c:marker`/`c:symbol` shape; extend §12's row to cover the auto arm (and Open 2 settles what `auto` draws) |
| 11 | §12 reads a `c:ser` as evidence of `F-CHT-series-colors`, on the ground that §7 is what gives a series its colour and nothing paints it at M1. The narrower reading — that the *accent cycle* is only exercised when a series has no explicit `c:spPr` solidFill — would report the id on fewer charts | Decide the id's scope against §7 rather than by fixture: whether "accent cycle + tint/shade variants" is the title of "how a series is coloured" or of "the default when nothing overrides it". Until then §12's reading over-reports rather than staying silent, which is the direction FS-00 §7 prefers |
| 12 | Whether a chart-sourced picture fill deserves a registry id of its own once the families render. §12 reports it under the chart's own W4021; §7 will render it as a solid (W4015, `approximated`), which is a per-fill claim the chart-level entry cannot make | Pie/bar fixture with `a:blipFill` on a `c:dPt` and on the chart area; decide with §7's gradient/pattern row, which has the same shape and the same absence of an id |
| 13 | Which relationship type reaches a `chartEx` part, and whether FS-01 §2.1's table needs a row for it. §12 detects a chartEx by its root being outside the ChartML namespace, which only fires when the part was reached by an ordinary `chart` relationship; reached by an MS-namespaced type of its own it is `PartRole.Unknown`, raises FS-01's W1009 and is not opened — an honest sentence, but not `F-CHT-other`. No in-tree artefact states the URI, so it is not written down here | Save a treemap or sunburst from Excel 2016+; read `xl/_rels/*.rels` and `[Content_Types].xml` out of the package; add the relationship type to FS-01 §2.1 with `PartRole.Chart` if that is what it turns out to be, and commit the workbook as `CHT/chartex` |
| 14 | §12's report entries are located by the chart **part name** alone, and a chart is anchored on a sheet. FS-03 §14's frame pass knows that anchor — sheet, `xdr:from` in A1, `cNvPr/@name` — and deliberately records nothing for a chart frame, because a second entry there would double every construct's count (`ReportBuilder.Add` aggregates by id and status). So the richer location exists and does not reach the report. The obstacle is ordering, not knowledge: §12 runs before MODEL so that a workbook whose sheets fail to parse still carries its chart rows, and simply moving it after the model read would trade that property away. **§1–§2's model read made that move and §12 did not travel with it**, which is the shape this row's option (a) describes and the reason the two chart stages are called separately from `Rendlio.Engine.WorkbookLoading` rather than one from inside the other: the model read has to follow FS-01 §3.1's sequence, because a chart's `a:schemeClr` resolves against the theme that sequence produces, while §12 needs only the part graph and must stay ahead of an intake that throws on a malformed required part. So the property still holds and now has a pin — `WorkbookLoadingTests.The_chart_rows_survive_a_workbook_whose_sheets_do_not_parse`, over the CHT package with its one worksheet made unparsable, which measured **zero** of the eight W4021 sentences when the detection sat behind the intake. What has *not* moved is this row's own question: the recording half is still early, so a chart's location is still its part name. | Not an Excel-behaviour question — an ordering one inside this engine, and it wants settling with FS-01's owner. Either (a) split §12 into a detection half that stays early and a recording half that runs after MODEL with the anchors in hand, and state what a failed sheet read then costs; or (b) give `ReportBuilder` a way to add a location to an existing occurrence without raising its count, which is an FS-09 §6 change and touches every front. Until one lands, a chart's `objectId` is its part name — the reading FS-01 OPEN-12 records for W1008 — and no location is invented for it. Filed by RE-1157, which emitted every OTHER frame kind at the anchor and could not emit this one. |
| 15 | **FS-12 §5 caps no part of a chart's cached data.** §2 reads `c:ptCount` and every `c:pt` of every cache in every series of every plot, and the limit registry has a row for shared strings, styles, merged ranges, images per sheet and used-range cells — and none for chart cache points, series, plots or axes. So a 200 MB chart part with one hundred million `c:pt` elements is bounded only by the limits that are not about charts at all: the total-uncompressed and per-entry byte caps (W8003, W8013), the XML depth cap (W8010), the string-length cap (W8102) and the wall-clock deadline (W8109). Implemented meanwhile, and stated here rather than assumed: no cap, plus a **governor checkpoint on the cached-point cadence** (FS-12 §6's entry interval), so a part whose caches are millions of points observes cancellation and the deadline rather than running to either unchecked. The model itself is proportional to the file, so the byte caps do bound it — what they do not bound is the *time* spent, which is what the checkpoint answers. One consequence of the two passes belongs here rather than in a code comment: a chart part is decompressed twice, by §12's detection pass and by this read, so **its bytes are charged twice** against FS-12 §5's total-uncompressed counter (W8003). The per-entry and ratio guards are unaffected — each open is measured on its own — and the effect is that chart bytes count double toward the one cap the FS states in absolute terms | Measure: build chart parts with 10⁴, 10⁶ and 10⁸ cached points, run each under the shipped limits, and record where the existing caps actually bite and how long a part that passes them takes to model. If the byte caps turn out to bound it adequately, say so in FS-12 §5 as a deliberate absence; if they do not, add a row (`RENDLIO_MAX_CHART_POINTS`) with its breach code, and this section's §2 gains the sentence that states what a breach renders |
| 16 | **Five silences §1–§2 leave the model read**, each of which needed a reading and none of which is an Excel-behaviour guess. (a) **Which `c:lvl` of a `c:multiLvlStrCache` is the leaf.** §2 says "`c:multiLvlStrRef` → leaf level only, W4009" and names no element; implemented as the **first** `c:lvl` in document order. (b) **A token outside a vocabulary §1–§9 states** — a `c:legendPos` that is not one of §4.3's five, a `c:dispBlanksAs` that is not one of §6's three, a `c:grouping` outside §3's four. FS-05 publishes no code for one and FS-01 §6.8's W2010 is the *parse* front's code for SpreadsheetML enums, which a ChartML attribute is not. Implemented: the model carries an `Unknown` reading — "the file stated something this module does not read", which is a different fact from "the file stated nothing" — and **nothing is reported**, because nothing is rendered from it at M1 either. (c) **`c:numLit` and `c:strLit`.** §2 names `c:strRef`/`c:numRef`/`c:multiLvlStrRef` and not the two inline forms, which hold the identical `CT_NumData`/`CT_StrData` content with no formula in front of it. Implemented: read as the caches they are — the alternative is reporting such a series as no-data (W4001) when its values are in the file. (d) **An `a:fld` inside a `c:rich` title.** §4.2 says "text from `c:title/c:tx/c:rich` runs"; a field's `a:t` is a producer's cached rendering of something else. Implemented: `a:r` runs only, so a stale cached field value never reaches the page. (e) **A `c:pt` whose `@idx` is absent or unreadable.** §2 reads a cache as "`c:ptCount` + sparse `c:pt idx`" and states nothing for a point that names no position; the attribute is schema-required, so this is hostile input rather than a shape a producer writes. Implemented: the point **keeps its value and states no index** (`CachePoint.Idx` is null, the reading `DataPoint.Idx` already takes for a `c:dPt`), because 0 is a real position in the cache and two such points would otherwise both claim the first category, indistinguishable from a point the file put there | (a) is the one an oracle settles: build a two-level category axis in Excel, save, read which `c:lvl` carries the labels nearest the data. (b) is an FS-05 owner decision — whether an out-of-vocabulary token owes the report a sentence of its own once a family renders, and under which code. (c) and (d): scan the acquisition corpus for `c:numLit`, `c:strLit` and `a:fld`, and give each a rule in §2/§4.2 if it turns out common. (e) wants a sentence in §2 rather than a probe — whether a point that names no position is carried unplaced, as here, or dropped; a corpus scan would say only whether any producer emits one |

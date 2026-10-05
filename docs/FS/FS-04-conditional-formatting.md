# FS-04 — Conditional formatting

Purpose: Defines how Rendlio parses, evaluates and renders SpreadsheetML conditional formatting using cached cell values only (no formula engine at M1). It specifies the rule model, exact matching semantics per rule type, the colour-scale/data-bar/icon-set mathematics, dxf style composition, and how every unsupported construct is detected and reported. Consumers: Rendlio.Ooxml (parse), Rendlio.Model (rule model), Rendlio.Layout (per-cell resolved formatting), Rendlio.Report.

## Scope

| Capability | M1 | M4 | M5 | OUT |
|---|---|---|---|---|
| cellIs, all 8 operators, literal or single-cell-reference operands | In | — | — | — |
| cellIs operands containing functions/arithmetic | Detect → unsupported | In (recalc) | — | — |
| containsText / notContainsText / beginsWith / endsWith | In | — | — | — |
| containsBlanks / notContainsBlanks / containsErrors / notContainsErrors | In | — | — | — |
| duplicateValues / uniqueValues, top10 (rank/percent/bottom), aboveAverage (all variants) | In | — | — | — |
| colorScale (2- and 3-colour), dataBar (classic + x14 attrs), iconSet (built-in sets) | In | — | — | — |
| timePeriod (always status=approximated) | In | — | — | — |
| expression rules | Detect → unsupported | In (recalc, all-or-nothing) | — | — |
| formula-typed cfvo that is not a numeric literal | Detect → unsupported | In (recalc) | — | — |
| x14 custom icons (x14:cfIcon), x14 iconSet/databar rules beyond attribute twins | Detect → approximated/unsupported | In | — | — |
| Pivot-table conditional formatting (@pivot=1) | Detect → unsupported | — | — | M6 |
| RTL data-bar direction=context resolved from sheet RTL | LTR assumed | — | In | — |

## 1. Source model (ECMA-376 mapping)

- `xl/worksheets/sheetN.xml` contains zero or more `<conditionalFormatting sqref="A1:B10 D2:D20">` blocks; `@sqref` is a space-separated list of A1 ranges. Each block holds one or more `<cfRule>`.
- `cfRule` attributes: `@type` (ST_CfType, all 18 values listed in §5), `@dxfId` (index into `xl/styles.xml//dxfs`), `@priority` (required, positive int, unique per sheet; duplicates broken by document order), `@stopIfTrue` (default 0), `@operator`, `@text`, `@timePeriod`, `@rank`, `@percent`, `@bottom`, `@aboveAverage` (default 1), `@equalAverage` (default 0), `@stdDev`.
- `cfRule` children: `<formula>` (0–3), `<colorScale>` (2–3 `<cfvo>` + equal count `<color>`), `<dataBar>` (`@minLength` default 10, `@maxLength` default 90, `@showValue` default 1; 2 `<cfvo>` + 1 `<color>`), `<iconSet>` (`@iconSet` default `3TrafficLights1`, `@showValue` default 1, `@reverse` default 0, `@percent` ignored — cfvo types are authoritative; n `<cfvo>`).
- `<cfvo>`: `@type` in {min, max, num, percent, percentile, formula}, `@val`, `@gte` (default 1, meaningful only for iconSet thresholds).
- x14 extension: `<extLst>/<ext uri="{78C0D931-6437-407d-A8EE-F0AAD7539E65}">/<x14:conditionalFormattings>`. An `x14:cfRule` is matched to its classic twin by `@id` (GUID) and `xm:sqref`. At M1 Rendlio reads from x14 only: `x14:dataBar` attributes `@minLength` (default 0), `@maxLength` (default 100), `@border`, `@gradient` (default 1), `@direction` (leftToRight | rightToLeft | context, default context), `@negativeBarColorSameAsPositive` (default 0), `@negativeBarBorderColorSameAsPositive` (default 1), `@axisPosition` (automatic | middle | none, default automatic), child colours `x14:borderColor`, `x14:negativeFillColor`, `x14:negativeBorderColor`, `x14:axisColor`, and cfvo types `autoMin`/`autoMax`. When an x14 twin exists, x14 attributes override the classic ones (including minLength/maxLength). Any other x14-only rule content → see W2507/W2501.
- All `<color>` elements (`@rgb`, `@theme`+`@tint`, `@indexed`, `@auto`) are resolved to sRGB RGBA by Rendlio.Model per FS-01 before this module runs.

## 2. Data structures

```csharp
record CfRule(int Priority, CfRuleType Type, bool StopIfTrue, int? DxfId,
    IReadOnlyList<CellRange> Ranges,          // union of sqref, document order
    CfOperator? Operator, string? Text, TimePeriod? TimePeriod,
    int? Rank, bool Percent, bool Bottom, bool AboveAverage, bool EqualAverage, int? StdDev,
    IReadOnlyList<CfOperand> Operands,        // parsed <formula> children (cellIs only)
    ColorScaleSpec? ColorScale, DataBarSpec? DataBar, IconSetSpec? IconSet);

record CfOperand(CfOperandKind Kind, double? Number, string? Str, bool? Bool, CellRef? Ref);
record Cfvo(CfvoType Type, double? Val, bool Gte);   // Val=null for min/max/autoMin/autoMax
record ColorScaleSpec(IReadOnlyList<Cfvo> Cfvos, IReadOnlyList<Rgba> Colors);
record DataBarSpec(Cfvo Min, Cfvo Max, Rgba Fill, int MinLength, int MaxLength, bool ShowValue,
    bool Gradient, bool Border, Rgba? BorderColor, Rgba? NegativeFill, Rgba? AxisColor,
    DataBarDirection Direction, DataBarAxisPosition AxisPosition, bool NegativeSameAsPositive);
record IconSetSpec(string SetName, IReadOnlyList<Cfvo> Cfvos, bool ShowValue, bool Reverse);
```

Cached cell values (from FS-01 parse of `<c>/<v>`): `CellValue = Number(double) | Text(string) | Boolean(bool) | Error(kind) | Blank`. Error kinds: `#DIV/0!`, `#N/A`, `#NAME?`, `#NULL!`, `#NUM!`, `#REF!`, `#VALUE!`, `#SPILL!`, `#CALC!`. Dates are Numbers (serials, FS-02 date system).

## 3. Rule collection, priority, stopIfTrue

1. Collect every `cfRule` from all `conditionalFormatting` blocks of the sheet into one list; attach each rule's range union.
2. Sort ascending by `Priority` (LOWER number wins), ties by document order.
3. For a cell C, the candidate list is the sorted rules whose range union contains C.
4. Evaluate candidates in order. When a rule matches and has `stopIfTrue=1`, evaluation for C stops after that rule (no later rule may match or claim facets). `stopIfTrue` on colorScale/dataBar/iconSet rules is ignored (ECMA-376 forbids it there).
5. At most one dataBar, one iconSet and one colour-scale fill render per cell: the first matching rule of each kind in priority order wins; later rules of the same kind are ignored for C.
6. `dxfId` referencing a missing dxf → rule still evaluated for stopIfTrue purposes but applies no formatting; W2504.

Hidden rows/columns: hidden cells are excluded from rendering but their cached values ARE included in all range statistics (§4). Merged cells: the rule is evaluated against the anchor cell's cached value; formatting applies to the merged region per FS-03.

## 4. Range statistics

All statistics for a rule are computed once over the union of that rule's ranges, intersected with the sheet's used range, using numeric cached values only (Text/Boolean/Error/Blank excluded), hidden cells included. Definitions:

- `min(V)`, `max(V)`: IEEE-754 min/max. `mean(V) = Σv / n`. `stddev(V) = sqrt(Σ(v−mean)² / (n−1))` (sample; undefined for n<2 → rule matches nothing).
- `percentile(V, p)` (PERCENTILE.INC): sort V ascending as v[0..n−1]; `r = p/100 × (n−1)`; `i = floor(r)`; `f = r − i`; result `= v[i] + f × (v[i+1] − v[i])` (`f=0` → `v[i]`).
- cfvo resolution: `min`→min(V); `max`→max(V); `autoMin`→min(0, min(V)); `autoMax`→max(0, max(V)); `num`→literal `@val` (invariant double); `percent p`→`min(V) + p/100 × (max(V) − min(V))`; `percentile p`→percentile(V,p); `formula` whose `@val` parses as a bare numeric literal → that number, otherwise the whole rule is unsupported (W2501). Missing/non-numeric `@val` where required → W2505, rule not applied.

## 5. Matching semantics per rule type

Disposition of all 18 ST_CfType values: `cellIs`, `containsText`, `notContainsText`, `beginsWith`, `endsWith`, `containsBlanks`, `notContainsBlanks`, `containsErrors`, `notContainsErrors`, `duplicateValues`, `uniqueValues`, `top10`, `aboveAverage`, `timePeriod`, `colorScale`, `dataBar`, `iconSet` = M1; `expression` = M4 (unsupported + W2502 at M1, still detected and reported with F-CF-expression).

For types other than `cellIs` and `expression`, any `<formula>` children (Excel writes derived formulas such as `NOT(ISERROR(SEARCH(...)))`) are IGNORED; semantics come from attributes only.

### 5.1 cellIs

Operators: `lessThan`, `lessThanOrEqual`, `equal`, `notEqual`, `greaterThanOrEqual`, `greaterThan` (1 operand), `between`, `notBetween` (2 operands). Operand grammar (anything else → whole rule unsupported, W2501):

```
operand  := number | string | boolean | cellref
number   := ['-'] digits ['.' digits] [('E'|'e') ['+'|'-'] digits]     (invariant)
string   := '"' (any char, '""' escapes a quote) '"'
boolean  := 'TRUE' | 'FALSE'                                           (case-insensitive)
cellref  := [sheet '!'] ['$'] col ['$'] row      sheet may be quoted 'Na me'
```

Cell-reference operands: anchor = top-left cell of the FIRST range in sqref. For evaluated cell C, `Δr = C.row − anchor.row`, `Δc = C.col − anchor.col`. Relative row/column parts shift by Δ; absolute (`$`) parts do not. Shifted parts wrap modulo sheet bounds: `row' = ((row−1+Δr) mod 1048576) + 1`, `col' = ((col−1+Δc) mod 16384) + 1` (mod result non-negative). The operand value is the referenced cell's cached value; Blank → Number 0; Error → rule does not match C.

Comparison rules (`cmp(a,b)` where a = cell value, b = operand value):
- Number vs Number: IEEE-754 comparison, no epsilon.
- Text vs Text: ordinal comparison of the two strings after Unicode simple case folding (culture-invariant).
- Boolean vs Boolean: FALSE(0) < TRUE(1).
- Blank cell: coerces to Number 0 when b is Number; to "" when b is Text; to FALSE when b is Boolean.
- Error in cell: never matches (all operators false).
- Mixed classes after coercion (e.g. Number vs Text): `equal`→false, `notEqual`→true, all ordering operators→false; `between`→false, `notBetween`→true.
- `between`: matches when `a ≥ op1 AND a ≤ op2` (no operand swap — see Open 2). `notBetween` is its negation.

### 5.2 Text rules (containsText, notContainsText, beginsWith, endsWith)

Needle T = `@text` (may be empty; empty T: contains/beginsWith/endsWith match every cell including Blank; notContainsText matches none). Cell text S: Text → the string; Number → the cached value formatted with the General format, invariant locale, via the FS-02 engine (see Open 3); Boolean → `TRUE`/`FALSE`; Error → its literal; Blank → "". Both S and T are Unicode-simple-case-folded; `containsText` = S contains T (ordinal), `beginsWith`/`endsWith` analogous, `notContainsText` = negation.

### 5.3 containsBlanks / notContainsBlanks / containsErrors / notContainsErrors

Blank test: cell is Blank, or is Text consisting solely of U+0020 characters (including ""). Error test: cell value is any Error kind. `not…` variants are exact negations (an Error cell IS matched by notContainsBlanks).

### 5.4 duplicateValues / uniqueValues

Scope: the rule's own range union. Key per cell: Text → `"T:" + caseFold(s)`; Number → `"N:" + v.ToString("G15", invariant)` (15-significant-digit equality); Boolean → `"B:TRUE"/"B:FALSE"`. Blank and Error cells are never counted and never match. duplicateValues matches cells whose key occurs ≥2 times; uniqueValues matches key count == 1. Number never equals Text ("1" ≠ 1 — see Open 4).

### 5.5 top10

Values = numeric cells in scope (statistics domain, §4), count n. `k = @rank` if `@percent=0`, else `k = floor(n × rank / 100)` (see Open 5). If k ≤ 0 → no matches; k ≥ n → all numeric cells match. Sort descending (`@bottom=1`: ascending); threshold = k-th element; match: `v ≥ threshold` (bottom: `v ≤ threshold`). Ties beyond k are included. Non-numeric cells never match.

### 5.6 aboveAverage

m = mean(V). If `@stdDev` s present (1–3): match `v > m + s×stddev(V)` when `@aboveAverage=1`, `v < m − s×stddev(V)` when 0; `@equalAverage` ignored. Without stdDev: aboveAverage=1: `v > m` (`v ≥ m` if equalAverage=1); aboveAverage=0: `v < m` (`v ≤ m` if equalAverage=1). Non-numeric cells never match.

### 5.7 timePeriod (always status=approximated, W2503)

Reference date R: `--reference-date YYYY-MM-DD` if given; else in `--deterministic` mode 2000-01-01; else the conversion-time UTC date. Cell matches when it is numeric and `d = floor(serial)` converted through the workbook date system satisfies (weeks start Sunday; `weekStart(x) = x − dow(x)` where `dow` is 0 for Sunday … 6 for Saturday):

| @timePeriod | Condition |
|---|---|
| today / yesterday / tomorrow | d == R / d == R−1 / d == R+1 |
| last7Days | R−6 ≤ d ≤ R |
| thisWeek / lastWeek / nextWeek | weekStart(R) ≤ d ≤ weekStart(R)+6 / that window −7 days / +7 days |
| thisMonth / lastMonth / nextMonth | d in the calendar month of R / of R minus 1 month / of R plus 1 month |

### 5.8 colorScale

Thresholds t0..t(m−1) (m = 2 or 3) from cfvos in XML order (2-colour: min,max; 3-colour: min,mid,max; mid default percentile 50), resolved per §4, then clamped monotone: `t_i = clamp(t_i, t_{i−1}, t_{m−1})`. Only numeric cells receive a fill. For value v:
1. v ≤ t0 → colour c0; v ≥ t(m−1) → c(m−1).
2. Else find i with `t_i ≤ v ≤ t_{i+1}`. If `t_{i+1} == t_i` → use c_{i+1}.
3. `f = (v − t_i) / (t_{i+1} − t_i)`; per channel ch in {R,G,B}: `out.ch = round(c_i.ch + f × (c_{i+1}.ch − c_i.ch))` — linear interpolation per channel in 8-bit sRGB space; alpha 255. (Degenerate all-equal data: see Open 8.)

### 5.9 dataBar

Resolve barMin, barMax per §4 (classic defaults: cfvo min/max; x14 autoMin/autoMax as defined). Guard: if barMax ≤ barMin → barMax = barMin + 1. Let `usable` = cell interior width (inside grid borders), `u(v) = (clamp(v,barMin,barMax) − barMin)/(barMax − barMin)`, `p(v) = (MinLength + u(v)×(MaxLength − MinLength))/100 × usable` (classic MinLength/MaxLength 10/90; x14 present → x14 values, default 0/100). Bar band vertically: cell interior height inset 0.75 pt top and bottom.

- Classic (no x14 twin): bar = rect from leading edge, width p(v), fill colour, all values including negatives (positive colour, no axis).
- x14, `axisPosition=automatic`: if barMin ≥ 0 → bar = [p(barMin), p(v)]; if barMax ≤ 0 → bar = [p(v), p(barMax)]; else bar spans [min(p(0),p(v)), max(p(0),p(v))] and a vertical axis Line is drawn at x = p(0) (colour = axisColor default sRGB(0,0,0), width 0.75 pt, dash [1.5,1.5]).
- `axisPosition=middle`: axisX = 0.5×usable; `M = max(barMax, −barMin)`; positive v → [axisX, axisX + v/M × 0.5×usable]; negative v → [axisX − |v|/M × 0.5×usable, axisX]; axis Line at axisX as above.
- `axisPosition=none`: bar = [0, p(v)] from leading edge; v < 0 uses negative fill colour; no axis line.
- Negative fill colour: `negativeFillColor` if present, else positive colour if `negativeBarColorSameAsPositive=1`, else sRGB(255,0,0).
- `direction=rightToLeft` → mirror all x within the cell (`x → usable − x`); `context` → LTR at M1 (RTL M5).
- Gradient (`@gradient=1`): IR has no gradient op; render 16 equal vertical strips along the bar length, strip i (0 at the axis/leading end) colour `= lerp(fill, tip, i/15)` per channel where `tip.ch = fill.ch + (255 − fill.ch) × 0.85`; occurrence status approximated, W2506. Solid (`gradient=0`): one FillRect.
- Border (`@border=1`): StrokePath rectangle on the bar outline, 0.75 pt, borderColor (default = fill colour; negative bars use negativeBorderColor unless `negativeBarBorderColorSameAsPositive=1`).
- `showValue=0`: suppress the cell's TextRun ops.

### 5.10 iconSet

Built-in sets and glyph order (lowest → highest). Glyph geometry is normative in the bundled asset `spec/icons/cf-icons.json` (per icon id: 1×1 viewBox, list of {fillRgba, path} rendered as IR FillPath ops):

| Set | Icon ids (lowest → highest) |
|---|---|
| 3Arrows | arrow-down-red, arrow-side-yellow, arrow-up-green |
| 3ArrowsGray | arrow-down-gray, arrow-side-gray, arrow-up-gray |
| 3Flags | flag-red, flag-yellow, flag-green |
| 3TrafficLights1 | circle-red, circle-yellow, circle-green |
| 3TrafficLights2 | light-red, light-yellow, light-green (rimmed) |
| 3Signs | diamond-red, triangle-yellow, circle-green |
| 3Symbols | cross-circled-red, exclaim-circled-yellow, check-circled-green |
| 3Symbols2 | cross-red, exclaim-yellow, check-green |
| 4Arrows | arrow-down-red, arrow-downincline-yellow, arrow-upincline-yellow, arrow-up-green |
| 4ArrowsGray | same shapes, gray |
| 4RedToBlack | circle-black, circle-gray, circle-lightred, circle-red |
| 4Rating | bars-1, bars-2, bars-3, bars-4 |
| 4TrafficLights | circle-black, circle-red, circle-yellow, circle-green |
| 5Arrows | arrow-down-red, arrow-downincline-yellow, arrow-side-yellow, arrow-upincline-yellow, arrow-up-green |
| 5ArrowsGray | same shapes, gray |
| 5Rating | bars-0, bars-1, bars-2, bars-3, bars-4 |
| 5Quarters | quarter-0, quarter-1, quarter-2, quarter-3, quarter-4 |
| 3Triangles (x14) | triangle-down-red, dash-yellow, triangle-up-green |
| 3Stars (x14) | star-empty, star-half, star-full |
| 5Boxes (x14) | boxes-0, boxes-1, boxes-2, boxes-3, boxes-4 |

Semantics: n icons require n cfvos; the first is by convention `percent 0` and is taken literally. Thresholds `t_i` for i=1..n−1 resolve per §4. For numeric v: `idx` = largest i in [0, n−1] such that i == 0 OR (`cfvo_i.gte==1` ? v ≥ t_i : v > t_i) — walk from i = n−1 downward. `reverse=1` → glyph = icons[n−1−idx] (thresholds unchanged). Non-numeric cells get no icon. Unknown set name → rule not applied, W2508. x14 per-position custom icons (`x14:cfIcon`) → M4; at M1 the built-in `@iconSet` set is used, status approximated, W2507.

Rendering: icon square side `= min(12 pt, cellHeight − 1.5 pt)` (see Open 7), vertically centred, leading inset 1.5 pt. `showValue=0` suppresses the cell's TextRun ops; otherwise left-aligned text shifts right by side + 1.5 pt (centre/right alignment unchanged).

## 6. dxf application and composition

Facets a dxf may claim: `font.bold`, `font.italic`, `font.strike`, `font.underline`, `font.color`, `fill`, `border.left`, `border.right`, `border.top`, `border.bottom`, `numFmt`. dxf content outside these (font name/size/family/scheme, alignment, protection, diagonal borders) is ignored with W2510. `gradientFill` in a dxf → solid fill of the first gradient stop, W2511. A matched colorScale claims the `fill` facet at its rule's priority.

Composition algorithm for cell C:
1. `matched` = matching rules in priority order, truncated after the first match with stopIfTrue (§3).
2. `claimed = ∅`. For each rule in `matched`: for each facet its dxf defines: if facet ∉ claimed → record the value and add facet to claimed.
3. Apply the claimed facets over the cell's base resolved style (FS-01): claimed facets replace; unclaimed facets keep base values. `numFmt` replaces the format code used by FS-02 to produce the cell's display text. Per-edge CF borders replace that edge in the FS-03 border-conflict pass.

## 7. Evaluation pipeline

```
EvaluateSheet(sheet):
  rules = CollectRules(sheet)                         // §3 steps 1–2
  for r in rules: r.Stats = Lazy(ComputeStats(r))     // §4, union of ranges
  index = IntervalIndex(rules)                        // range → rules, priority-sorted
  for cell in sheet.RenderedCells:                    // cells on any printed page
    cand = index.RulesContaining(cell.Ref)
    if cand.IsEmpty: continue
    claimed = {}; bar = icon = scaleFill = null
    for rule in cand:                                 // ascending priority
      if not Matches(rule, cell): continue            // §5
      switch rule.Kind:
        dataBar:    bar ??= BuildBar(rule, cell)       // §5.9, first wins
        iconSet:    icon ??= BuildIcon(rule, cell)     // §5.10
        colorScale: ClaimFacet(claimed, fill, Interp(rule, cell))  // §5.8
        default:    ClaimFacets(claimed, Dxf(rule))    // §6 step 2
      if rule.StopIfTrue and rule.Kind not in {colorScale,dataBar,iconSet}: break
    EmitResolved(cell, claimed, bar, icon)             // consumed by Rendlio.Layout
```

Paint order inside the cell (within the FS-03 cell pass): background fill (base or CF-claimed) → data bar (strips/fill, border, axis line) → icon FillPaths → TextRun ops (unless suppressed by showValue=0). Cell grid borders are drawn by the FS-03 border pass using the composed border facets.

## 8. Limits (hostile files)

- Max 65,536 cfRules per sheet; max 4,000,000 cells in one rule's statistics domain; max 10,000,000 (rule × cell) evaluations per sheet. Exceeding any cap: remaining rules are skipped, W2512 (error), affected features reported status=skipped, exit code ≥ 2.
- Statistics use streaming single-pass algorithms except percentile/top10/duplicates, which may buffer at most the capped domain.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-CF-cellis | cellIs rules, literal/cell-ref operands | M1 |
| F-CF-cellis-expr | cellIs with computed operands (recalc) | M4 |
| F-CF-text-match | containsText/notContainsText/beginsWith/endsWith | M1 |
| F-CF-blanks | containsBlanks/notContainsBlanks | M1 |
| F-CF-errors | containsErrors/notContainsErrors | M1 |
| F-CF-dup-unique | duplicateValues/uniqueValues | M1 |
| F-CF-top10 | top10 rank/percent/bottom | M1 |
| F-CF-above-avg | aboveAverage all variants | M1 |
| F-CF-color-scale | 2-/3-colour scales | M1 |
| F-CF-data-bar | data bars incl. x14 attributes | M1 |
| F-CF-icon-set | built-in icon sets | M1 |
| F-CF-icon-custom | x14 custom icon lists | M4 |
| F-CF-time-period | timePeriod rules (approximated) | M1 |
| F-CF-expression | expression rules (recalc) | M4 |
| F-CF-dxf | dxf facet composition | M1 |
| F-CF-pivot | pivot-table conditional formatting | M6 |

## Warning codes

| code | severity | message template | when |
|---|---|---|---|
| W2501 | warn | CF rule operand '{formula}' is not a literal or single cell reference; rule not applied | cellIs/cfvo formula fails §5.1 grammar |
| W2502 | warn | Expression CF rule requires recalculation; rule not applied | type=expression before M4/recalc off |
| W2503 | info | timePeriod rule evaluated against reference date {date}; result is date-dependent | every timePeriod rule |
| W2504 | error | CF rule references missing dxfId {id}; formatting skipped | dxfId out of range |
| W2505 | warn | Malformed cfvo ({detail}); rule not applied | missing/non-numeric @val |
| W2506 | info | Gradient data bar rendered as 16-band approximation | x14 gradient=1 |
| W2507 | warn | Custom icon entries not supported; built-in set {name} used | x14:cfIcon present |
| W2508 | warn | Unknown icon set '{name}'; rule not applied | unknown ST_IconSetType |
| W2509 | info | Whole-column CF range evaluated over rendered cells only | sqref covers full rows/columns |
| W2510 | info | dxf facet '{facet}' not applicable in CF; ignored | §6 non-facet content |
| W2511 | info | dxf gradient fill approximated as solid (first stop) | gradientFill in dxf |
| W2512 | error | CF limit exceeded ({what}); remaining rules skipped | §8 caps |
| W2513 | warn | Pivot-table CF not supported; rule skipped | conditionalFormatting @pivot=1 |

## Fixtures

| fixture id | exercises | key assertions |
|---|---|---|
| CF/cellis-operators | all 8 operators, numeric/string/bool literals | matched cell set; dxf fill FillRects in golden IR |
| CF/cellis-cellref | relative/absolute operand refs incl. edge wrap | per-cell operand resolution; wrap rows/cols |
| CF/cellis-mixed-types | number vs text vs bool vs blank comparisons | §5.1 mixed-class and blank-coercion table |
| CF/text-rules | 4 text types, case folding, numeric cells | fold-insensitive match; General-format serialization |
| CF/blanks-errors | 4 blank/error types incl. space-only text | blank test incl. U+0020-only strings |
| CF/dup-unique | duplicates across ranges, text vs number keys | G15 keying; blanks/errors excluded |
| CF/top10-variants | rank/percent/bottom, ties, k>n, k=0 | threshold and tie inclusion per §5.5 |
| CF/above-average | 6 variants + stdDev 1–3, n<2 | mean/sample-stddev maths |
| CF/color-scale | 2- and 3-colour, all cfvo types | exact interpolated sRGB per cell |
| CF/data-bar-classic | classic 10/90 bars, negatives | p(v) widths ±0.05 pt |
| CF/data-bar-x14 | automatic/middle/none axis, gradient, border, RTL direction | axis x, bar rects, 16-band colours |
| CF/icon-sets-all | all 17 classic sets, gte, reverse, showValue | idx selection; glyph ids; text suppression |
| CF/time-period | all 10 periods, pinned --reference-date | match windows; W2503 + approximated status |
| CF/priority-stop | interleaved priorities across blocks, stopIfTrue | truncation and facet claiming order |
| CF/dxf-merge | multi-rule facet composition, numFmt, gradient dxf | facet-by-facet winner; W2510/W2511 |
| CF/expression-detect | expression rule present | status=unsupported, W2502, feature counted |

## Traceability

| URS scope item | Covered by |
|---|---|
| M1 committed: conditional formatting rendered from cached values | §§3–7 |
| M1 committed: cached-value rendering only (no formula engine) | §5.1 grammar, W2501/W2502 gating |
| Differentiator: machine-readable compat report, no silent approximation | statuses in §5.7/§5.9/§5.10, warning tables |
| M1 committed: hostile-file limits | §8 |
| M1 committed: deterministic output mode | §5.7 reference-date rule; stat maths input-only |
| M4: optional recalculation (strict all-or-nothing) | M4 rows in scope + registry |

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| 1 | Mixed-type ordering in cellIs (Number vs Text vs Bool) | Build fixture cf-open-mixed in Excel: column of 1, "1", "a", TRUE, blank; rules `>0`, `="a"`, `<"b"`; observe highlights, encode in §5.1 |
| 2 | Does Excel swap reversed `between` operands? | Fixture: between 5 and 1 over 0..6; observe; adjust §5.1 |
| 3 | Text-rule serialization of numeric cells: General vs formatted display | Fixture: date-formatted serial + containsText "2024"; observe; fix §5.2 |
| 4 | duplicateValues: number 1 vs text "1"; confirm 15-digit equality | Fixture with 1, "1", 0.1+0.2 vs 0.3; observe |
| 5 | top10 percent rounding (floor assumed) | Fixture: 7 values, rank=10 percent; count highlighted |
| 6 | Automatic data-bar axis: pure proportional or capped? | Fixture: barMin=−1000, barMax=10, x14 automatic; measure axis x in Excel screenshot |
| 7 | Icon glyph size/placement calibration | Overlay Excel screenshots at 3 row heights; tune §5.10 size clamp |
| 8 | colorScale when all values equal (min==max) | Fixture: constant column, 3-colour scale; observe colour; fix §5.8 degenerate rule |
| 9 | **A classic-only `dataBar` has no stated value for the six members §2's `DataBarSpec` takes from x14.** §1 gives `@gradient`, `@direction`, `@negativeBarColorSameAsPositive` and `@axisPosition` defaults **only on the `x14:dataBar` element**, and `@border` no default even there — yet `DataBarSpec` declares `Gradient`, `Border`, `Direction`, `AxisPosition` and `NegativeSameAsPositive` non-nullable, so a classic `dataBar` with no x14 twin has to be given values the section never states for it. Implemented (FS-01's parse front, `Rendlio.Ooxml`): the x14 defaults, because they are the only values the spec states anywhere for those attributes — `Gradient` = true, `Direction` = context, `AxisPosition` = automatic, `NegativeSameAsPositive` = false — with `Border` = false because §1 states no default for `@border` at all, and `BorderColor`/`NegativeFill`/`AxisColor` left null. The reading is scoped to members with **no** classic source: `MinLength`, `MaxLength` and `ShowValue` do have one, and x14's own 0/100/1 defaults are never written over §1's classic 10/90/1. Nothing is lost when a twin exists, because the x14 side is parsed into an unmerged `CfRuleExtension` and this section's override still runs with both sides in hand. Pinned by `CfBlocksFixtureTests.A_classic_dataBar_takes_the_x14_defaults_for_the_members_with_no_classic_source`. | Oracle probe: one workbook, four classic-only `dataBar` rules with no `extLst` at all (positive-only data, data spanning zero, one long column, one short), exported to PDF by real Excel on the FS-13 rig. Measure four things off the bar rectangles: whether the fill is banded or flat (gradient), whether the bar carries an outline (border), whether an axis line is drawn and where (axisPosition), and what colour a negative bar takes (negativeBarColorSameAsPositive). Encode the four observed defaults in §1 as a *classic* default column, then delete this row. |
| 10 | **Three facts §1/§5 name that §2's records cannot hold.** (a) §5.9 renders a negative bar's border from `negativeBarBorderColorSameAsPositive` and `DataBarSpec` declares no member for it. (b) §5.1's `cellref` production admits an optional `sheet '!'` part and `CfOperand.Ref` is a sheet-less `CellRef`. (c) §1 matches an x14 twin "by `@id` (GUID) and `xm:sqref`", and `CfRule` has no member for the classic side's own `cfRule/extLst/ext[@uri="{B025F937-C7B1-47D3-B67F-A62EFF666E3E}"]/x14:id`, so the GUID half of that key only ever has one side. Implemented (FS-01's parse front) without coercing any of them: (a) the value is parsed and carried on `CfDataBarExtension.NegativeBarBorderColorSameAsPositive`, so §5.9 can reach it once §2 has a member for it; (b) a sheet-qualified operand comes back as `CfOperandKind.Expression` with the `formula` text verbatim, so this module refuses it with W2501 rather than the parse silently retargeting it at the evaluated sheet by dropping the name; (c) the classic-side GUID is consumed unread, which leaves `xm:sqref` against the block's `@sqref` as the only key a twin match can use. Pinned by `CfBlocksFixtureTests.The_x14_dataBar_carries_every_attribute_and_colour_FS_04_1_lists`, `The_operand_grammar_classifies_every_shape_FS_04_5_1_admits` and `An_ext_the_CF_module_does_not_own_yields_no_carrier_entry`. | **Not an Excel-behaviour question — §2's sketch is simply short of three members.** Settle it with the FS-04 owner and amend §2: add `bool NegativeBorderSameAsPositive` to `DataBarSpec`; give `CfOperand` somewhere to keep a reference's sheet (a `string? Sheet`, plus a §5.1 rule for what a cross-sheet operand resolves against — §5.1 states none today); and add a `string? TwinId` to `CfRule` if the twin match is to key on the GUID rather than on the range union. Until then the readings above stand and are reported, never silent. |

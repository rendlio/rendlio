# FS-04 — Conditional formatting

Purpose: Defines how Rendlio parses, evaluates and renders SpreadsheetML conditional formatting using cached cell values only (no formula engine at M1). It specifies the rule model, exact matching semantics per rule type, the colour-scale/data-bar/icon-set mathematics, dxf style composition, and how every unsupported construct is detected and reported. Consumers: Rendlio.Ooxml (parse), Rendlio.Model (rule model), Rendlio.Layout (per-cell resolved formatting), Rendlio.Report.

## Scope

| Capability | M1 | M4 | M5 | OUT |
|---|---|---|---|---|
| cellIs, all 8 operators, literal or single-cell-reference operands | In | — | — | — |
| cellIs operands outside §5.1's grammar: functions, arithmetic, or a sheet-qualified reference | Detect → unsupported | In (recalc) | — | — |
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
- x14 extension: `<extLst>/<ext uri="{78C0D931-6437-407d-A8EE-F0AAD7539E65}">/<x14:conditionalFormattings>`. At M1 Rendlio reads from x14 only: `x14:dataBar` attributes `@minLength` (default 0), `@maxLength` (default 100), `@border`, `@gradient` (default 1), `@direction` (leftToRight | rightToLeft | context, default context), `@negativeBarColorSameAsPositive` (default 0), `@negativeBarBorderColorSameAsPositive` (default 1), `@axisPosition` (automatic | middle | none, default automatic), child colours `x14:borderColor`, `x14:negativeFillColor`, `x14:negativeBorderColor`, `x14:axisColor`, and cfvo types `autoMin`/`autoMax`. Any other x14-only rule content → see W2507/W2501.
- **Classic `dataBar` defaults for the five x14-only attributes.** The five attributes above exist only on `x14:dataBar`, yet §2's `DataBarSpec` declares all five non-nullable, so a classic `dataBar` with **no x14 twin** needs a value for each. These are the values, measured on the oracle rig — not the x14 defaults, two of which Excel does not apply here:

  | attribute | classic default (no x14 twin) | x14 default, for contrast |
  |---|---|---|
  | `@gradient` | **1** — the bar is gradient-filled | 1 |
  | `@border` | **0** — no outline is drawn | *(none stated; observably absent-means-none)* |
  | `@axisPosition` | **none** — bar from the leading edge, no axis line, at every sign of the data | automatic |
  | `@negativeBarColorSameAsPositive` | **1** — a negative bar takes the positive colour | 0 |
  | `@direction` | **context** — LTR at M1 per §5.9, RTL at M5 | context |

  `x14:borderColor`, `x14:negativeFillColor`, `x14:negativeBorderColor` and `x14:axisColor` have no classic counterpart and stay **unset**: nothing in the file states them, and §5.9 derives the effective colour from the flags above. `@minLength`, `@maxLength` and `@showValue` are *not* in this table — they have a classic source (10/90/1 above) and x14's 0/100/1 never apply to a twinless element.

  Evidence: [`docs/internal/oracle-probes/FS-04-open-9.md`](../internal/oracle-probes/FS-04-open-9.md), input `spec/fixtures/CF/data-bar-classic-defaults`, Excel 16.0.20326.20100 (`Production::CC`). Two independent read-out paths — the exported PDF's content stream, which carries all five on its own, and Excel's resolved object model, which corroborates every one — agree on all five. Observed at that build only; no pinned-channel re-baseline (FS-13 §2.4) has been run.

- Twin key (resolved, Open 10 (c)). The classic side keeps its half of the twin GUID at `cfRule/extLst/ext[@uri="{B025F937-C7B1-47D3-B67F-A62EFF666E3E}"]/x14:id`; §2's `CfRule.TwinId` holds it, null when the rule states no such ext. An `x14:cfRule` is the twin of the one classic rule for which **both** halves agree: `x14:cfRule/@id` equals that rule's `TwinId`, compared as an ASCII case-insensitive string (a GUID's hex digits are case-insensitive, RFC 4122 §3), **and** the `xm:sqref` covers the same cells as that rule's `Ranges`. Neither half decides alone — every rule in a block carries the block's `@sqref`, so `xm:sqref` cannot choose between them, and one GUID written into two blocks would otherwise merge across ranges. The range half is compared **as a cell set, not element-wise**: `A1:A2 A3:A4` is the same twin range as `A1:A4`, and the order the ranges are written in never matters. §2 makes `Ranges` a document-order list of corner-equality `CellRange`s, so list equality is what those types give for free — but this half exists to separate *different* areas, not two spellings of one, and list equality would refuse the second spelling with W2514 and drop the twin's styling. Decided without materialising cells: let `L_row` be the sorted distinct values of every range's `From.Row1` and `To.Row1 + 1` taken over **both** sides and `L_col` the same for columns; each range covers a set of tiles of the grid those lines cut, and the two sides are equal exactly when their tile sets are. That is at most `(2n)²` tiles for `n` ranges across the two sides, so a whole-column `xm:sqref` costs no more than a single-cell one.
- Twin merge. When a twin exists, the x14 attributes it **states** override the classic ones (including minLength/maxLength); an attribute the x14 element omits overrides nothing. The members with no classic source at all — `Gradient`, `Border`, `Direction`, `AxisPosition`, `NegativeSameAsPositive`, `NegativeBorderSameAsPositive` and the four nullable colours — come from the twin where it states them. Where it does not, the five carrying a *classic* default column above take that column's value, and the remaining five — `NegativeBorderSameAsPositive` and the four nullable colours — this section's x14 defaults. So `DataBarSpec.NegativeBorderSameAsPositive`, which §5.9 reads and no classic attribute supplies, is the twin's `@negativeBarBorderColorSameAsPositive` when there is a twin and that attribute's own default 1 when there is not. `MinLength`/`MaxLength` and the five with a classic default column are all "the twin's value where it states one, otherwise the value already on the classic spec" — which is why x14's own attribute defaults (`automatic`, `0`, `0`, `100`) are never materialised into a merged spec. This bullet covers the x14 **attributes** and those ten members; whether the twin's two `x14:cfvo` children replace the classic `Min`/`Max` pair is **Open 13**, and until it is settled they do not.
- Unmatchable twin. An `x14:cfRule` with no `@id`, or whose `@id` and `xm:sqref` together select no classic rule or more than one, is not merged: W2514, and the block's classic rules render from their own attributes. The converse is not an error and reports nothing — a classic rule whose `TwinId` names no `x14:cfRule` (a producer may keep the ext after the x14 half is deleted) simply has no twin. The match is tested first and independently of what the twin holds, so an `x14:cfRule` that is both unmatchable and outside this section's read list draws W2514 for the failed match **and** W2507/W2501 for the content. Both, deliberately: they are two separate facts about the element, and suppressing either would leave the report silent about one of them.
- All `<color>` elements (`@rgb`, `@theme`+`@tint`, `@indexed`, `@auto`) are resolved to sRGB RGBA by Rendlio.Model per FS-01 before this module runs.

## 2. Data structures

```csharp
record CfRule(int Priority, CfRuleType Type, bool StopIfTrue, int? DxfId,
    IReadOnlyList<CellRange> Ranges,          // union of sqref, document order
    CfOperator? Operator, string? Text, TimePeriod? TimePeriod,
    int? Rank, bool Percent, bool Bottom, bool AboveAverage, bool EqualAverage, int? StdDev,
    IReadOnlyList<CfOperand> Operands,        // parsed <formula> children (cellIs only)
    ColorScaleSpec? ColorScale, DataBarSpec? DataBar, IconSetSpec? IconSet,
    string? TwinId);                          // extLst/ext{B025F937-…}/x14:id — §1's twin key

record CfOperand(CfOperandKind Kind, double? Number, string? Str, bool? Bool,
    CellRef? Ref,                             // an address on the rule's own sheet (§5.1)
    bool ColAbsolute, bool RowAbsolute);      // its two `$` markers — §5.1 shifts the parts without one
record Cfvo(CfvoType Type, double? Val, bool Gte);   // Val=null for min/max/autoMin/autoMax
record ColorScaleSpec(IReadOnlyList<Cfvo> Cfvos, IReadOnlyList<Rgba> Colors);
record DataBarSpec(Cfvo Min, Cfvo Max, Rgba Fill, int MinLength, int MaxLength, bool ShowValue,
    bool Gradient, bool Border, Rgba? BorderColor, Rgba? NegativeFill, Rgba? NegativeBorderColor,
    Rgba? AxisColor, DataBarDirection Direction, DataBarAxisPosition AxisPosition,
    bool NegativeSameAsPositive, bool NegativeBorderSameAsPositive);
record IconSetSpec(string SetName, IReadOnlyList<Cfvo> Cfvos, bool ShowValue, bool Reverse);
```

**`CfOperand`'s two absoluteness flags, and the FS-01 reconciliation they cost.** They are `false` on every kind but `Reference`, where they are the `$` markers of the operand's `cellref` production as the file wrote them: `ColAbsolute` for the `$` before the column letters, `RowAbsolute` for the one before the row digits. §5.1 shifts the parts *without* a marker and holds the parts *with* one fixed, so absoluteness is exactly what decides whether an operand reference moves — and a record that cannot hold it makes §5.1 unimplementable rather than merely under-specified. This is the same genus as Open 10 and is settled the same way: not an Excel-behaviour question, so no probe, because §5.1 already states the semantics. **FS-01 §4.2 was amended in the same change**, because its "`$` markers are accepted and discarded (absoluteness is irrelevant to cached rendering)" was a live normative sentence this one falsifies. Its replacement states the discriminator rather than an exception: a reference that names a *fixed area* — a cell address, a merge, a hyperlink target, a CF `@sqref` range — discards the markers because a fixed area does not move, and a reference that is *shifted* keeps them. At M1 §5.1's operand is the only shifted reference in the engine. Filed as an FS-00-governed reconciliation across two modules, not a unilateral FS-04 edit.

Cached cell values (from FS-01 parse of `<c>/<v>`): `CellValue = Number(double) | Text(string) | Boolean(bool) | Error(kind) | Blank`. Error kinds: `#DIV/0!`, `#N/A`, `#NAME?`, `#NULL!`, `#NUM!`, `#REF!`, `#VALUE!`, `#SPILL!`, `#CALC!`. Dates are Numbers (serials, FS-02 date system).

## 3. Rule collection, priority, stopIfTrue

1. Collect every `cfRule` from all `conditionalFormatting` blocks of the sheet into one list; attach each rule's range union.
2. Sort ascending by `Priority` (LOWER number wins), ties by document order.
3. For a cell C, the candidate list is the sorted rules whose range union contains C.
4. Evaluate candidates in order. When a rule matches and has `stopIfTrue=1`, evaluation for C stops after that rule (no later rule may match or claim facets). `stopIfTrue` on colorScale/dataBar/iconSet rules is ignored (ECMA-376 forbids it there).
5. At most one dataBar, one iconSet and one colour-scale fill render per cell: the first matching rule of each kind in priority order wins; later rules of the same kind are ignored for C.
6. `dxfId` referencing a missing dxf → rule still evaluated for stopIfTrue purposes but applies no formatting; W2504, **once per rule**. An index that addresses no `dxfs/dxf` record does so before any cell is looked at and cannot start addressing one at a cell, so a rule whose range covers ten thousand cells owes the report a single entry — the same cadence §5.7 gives W2503 ("every timePeriod rule"). The rule is resolved once, when the sheet's rules are collected.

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
cellref  := ['$'] col ['$'] row                  the rule's own sheet only — see below
```

**W2501's cadence on this branch: once per rule, naming the first operand in document order that fails the grammar.** "Rule not applied" is a statement about the rule, and it is settled before any cell is looked at — so a rule covering ten thousand cells owes the report one entry, the same cadence §3 step 6 gives W2504 and §5 gives W2502. A rule stating two refused operands is one refusal with one cause to quote, not two; the second is not a second thing that happened to the file. The occurrence count of `F-CF-cellis-expr` is therefore the number of `cellIs` rules that did not run. (This paragraph binds the `cellIs` branch only. §4's `cfvo` branch of W2501 is that section's.)

Cell-reference operands: anchor = top-left cell of the FIRST range in sqref. For evaluated cell C, `Δr = C.row − anchor.row`, `Δc = C.col − anchor.col`. Relative row/column parts shift by Δ; absolute (`$`) parts do not. Shifted parts wrap modulo sheet bounds: `row' = ((row−1+Δr) mod 1048576) + 1`, `col' = ((col−1+Δc) mod 16384) + 1` (mod result non-negative). The operand value is the referenced cell's cached value; Blank → Number 0; Error → rule does not match C.

Sheet-qualified operands are out of scope at M1 (resolved, Open 10 (b)). ECMA-376 admits a sheet part on a `cfRule/formula` reference and Excel writes one (`Sheet2!A1`, `'Na me'!$A$1`), but §2's `CfOperand.Ref` is a sheet-less `CellRef` and this section states no cross-sheet resolution rule — neither whether the Δ shift above applies to a reference aimed at another sheet, nor how that sheet is resolved when the workbook holds none of that name. Rather than answer either by inference, the shape is recognised and the whole rule refused: FS-01's parse front (`Rendlio.Ooxml`) classifies such a `formula` child as `CfOperandKind.Expression` and keeps its text verbatim, and this module raises W2501 from that kind — the same path a function or arithmetic operand takes. Dropping the sheet name to make the reference fit `CellRef` would instead retarget it at the evaluated sheet's own cell: a wrong answer in place of a reported refusal. Giving `CfOperand` a sheet and stating the resolution rule is M4's, with the recalc front that already owns a workbook-wide reference closure (FS-11).

Comparison rules (`cmp(a,b)` where a = cell value, b = operand value):
- Number vs Number: IEEE-754 comparison, no epsilon.
- Text vs Text: ordinal comparison of the two strings after Unicode simple case folding (culture-invariant).
- Boolean vs Boolean: FALSE(0) < TRUE(1).
- Blank cell: coerces to Number 0 when b is Number; to "" when b is Text; to FALSE when b is Boolean.
- Error in cell: never matches (all operators false).
- Mixed classes after coercion (e.g. Number vs Text): `equal`→false, `notEqual`→true, all ordering operators→false; `between`→false, `notBetween`→true.
- `between`: matches when `a ≥ op1 AND a ≤ op2` (no operand swap — see Open 2). `notBetween` is its negation. Each of the two legs is its own `cmp(a, b)`, so the blank-coercion and mixed-class rows above are read per operand — which is what makes `between "a" AND 5` over a blank cell answerable at all, and is what produces the table's own `between`→false / `notBetween`→true for a mixed pair. **The two no-match rules above are not legs and are not negated**: "Error in cell" and a cell-reference operand's "Error → rule does not match C" both refuse the rule for C outright, so `notBetween` over an error-valued bound is **false**, not true. Both operands are therefore resolved before either is compared.

A `cellIs` rule whose `@operator` and operand *count* do not pair is **not applied**: it matches no cell, claims no facet and truncates nobody's candidate list, and `F-CF-cellis` records one `unsupported` occurrence at the rule's location. **"Do not pair" is read symmetrically** — no `@operator` at all, *fewer* `<formula>` children than the operator above takes, or *more*. The surplus direction gets the same answer as the missing one because the same thing is true of both: §5.1 states an operator's arity and nothing else about the count, so "the operator reads the first N and the rest are ignored" would be an inference, and §5's own "any `<formula>` children … are IGNORED" is no authority for it — that sentence is scoped **"For types other than `cellIs` and `expression`"** and therefore excludes this one. Between painting on an unmeasured reading and refusing with a report entry, this front refuses. No warning code: this is not W2501's subject (no operand of it need fail the grammar; a `between` stating one perfectly good literal has nothing to quote), and FS-04's table has no row for it. See **Open 16** — §1 makes `@operator` an attribute a rule may omit and `<formula>` a child it may state 0–3 times, and ties neither to the other, so the shape is *within* the source model and reachable rather than malformed. What Excel does with one has to be measured, not assumed.

The operand **grammar** is not bounded by the arity, and the two refusals stack. §5.1's grammar sentence above is stated over a `cellIs` rule's operands, not over the subset its operator reads, so a `<formula>` holding a function or a sheet-qualified reference is W2501's subject wherever it sits in the rule — and a rule that states one *and* miscounts is refused once, quoting that operand, because the computed formula is the more specific and more actionable of the two facts and is the one M4's recalc front will have to answer for. There is no shape in which a `<formula>` is both ignored and fatal: under the paragraph above nothing surplus is ignored.

### 5.2 Text rules (containsText, notContainsText, beginsWith, endsWith)

Needle T = `@text` (may be empty; empty T: contains/beginsWith/endsWith match every cell including Blank; notContainsText matches none). Cell text S: Text → the string; Number → the cached value formatted with the General format, invariant locale, via the FS-02 engine (see Open 3); Boolean → `TRUE`/`FALSE`; Error → its literal; Blank → "". Both S and T are Unicode-simple-case-folded; `containsText` = S contains T (ordinal), `beginsWith`/`endsWith` analogous, `notContainsText` = negation.

### 5.3 containsBlanks / notContainsBlanks / containsErrors / notContainsErrors

Blank test: cell is Blank, or is Text consisting solely of U+0020 characters (including ""). Error test: cell value is any Error kind. `not…` variants are exact negations (an Error cell IS matched by notContainsBlanks).

### 5.4 duplicateValues / uniqueValues

Scope: the rule's own range union. Key per cell: Text → `"T:" + caseFold(s)`; Number → `"N:" + v.ToString("G15", invariant)` (15-significant-digit equality); Boolean → `"B:TRUE"/"B:FALSE"`. **The text key is a sketch of "group case-insensitively", not an instruction to materialise a folded string** — group through the shared comparer instead (`Rendlio.Layout.CfTextFold.Comparer`). Open 12 records the measurement: the only candidate fold-to-string primitive, `ToUpperInvariant`, answers differently under ICU and under globalization-invariant mode, so a materialised key would make duplicate detection depend on how the host runtime was built and break FS-00 §3 R4. The comparison itself answers the same in both. Blank and Error cells are never counted and never match. duplicateValues matches cells whose key occurs ≥2 times; uniqueValues matches key count == 1. Number never equals Text ("1" ≠ 1 — see Open 4).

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

Resolve barMin, barMax per §4 (classic defaults: cfvo min/max; x14 autoMin/autoMax as defined). Guard: if barMax ≤ barMin → barMax = barMin + 1. Let `usable` = cell interior width (inside grid borders), `u(v) = (clamp(v,barMin,barMax) − barMin)/(barMax − barMin)`, `p(v) = (MinLength + u(v)×(MaxLength − MinLength))/100 × usable` (`MinLength`/`MaxLength` are §2's members as §1's twin merge left them: the classic 10/90 unless the twin states its own — an attribute the x14 element omits overrides nothing, so x14's own 0/100 are never defaults here). Bar band vertically: cell interior height inset 0.75 pt top and bottom.

Every bullet below reads §2's `DataBarSpec` as §1's twin merge left it; none of them branches on whether an x14 twin existed. There is **no** separate classic-only case, because that merge leaves every member with a value: a bar with no twin takes §1's *classic* default column for the members no classic attribute supplies (`Gradient` true, `Border` false, `Direction` context, `AxisPosition` **none**, `NegativeSameAsPositive` **true**, plus `NegativeBorderSameAsPositive` true and the four colours null from that section's x14 defaults), so it renders through the `none` branch — bar `[0, p(v)]` from the leading edge, negatives in the positive `Fill`, no axis line. Those are measured values (Open 9, resolved), and stating them here as a second, classic-only rule would contradict §1: they are what `none` already produces.

Two things follow from them rather than from this section. **A twinless bar's width** is the `none` branch's `[0, p(v)]`, so the classic 10/90 gives the *minimum* value a bar a tenth of `usable` wide rather than a zero-width one — the probe fitted the five observed widths to `p(u) = 13.224 + 106.08u` on `usable = 132.6 pt`, a 0.036 pt residual. **The `p(barMin)` anchoring below is `automatic`'s alone**: there a bar starts `0.10 × usable` in from the leading edge, the minimum value *is* zero-width, and data spanning zero anchors at `p(0)` with width `|p(v) − p(0)|`. Banding is reported under either (W2506, status approximated); the probe's two incidental mismatches against this section's gradient-tip and bar-band constants are recorded in its §6 and filed, not resolved here.

- `AxisPosition = automatic`: if barMin ≥ 0 → bar = [p(barMin), p(v)]; if barMax ≤ 0 → bar = [p(v), p(barMax)]; else bar spans [min(p(0),p(v)), max(p(0),p(v))] and a vertical axis Line is drawn at x = p(0) (colour = `AxisColor`, null → sRGB(0,0,0), width 0.75 pt, dash [1.5,1.5]).
- `AxisPosition = middle`: axisX = 0.5×usable; `M = max(barMax, −barMin)`; positive v → [axisX, axisX + v/M × 0.5×usable]; negative v → [axisX − |v|/M × 0.5×usable, axisX]; axis Line at axisX as above.
- `AxisPosition = none`: bar = [0, p(v)] from leading edge; v < 0 uses the negative fill colour; no axis line.
- Negative fill colour: `NegativeFill` when it is not null, else the positive `Fill` when `NegativeSameAsPositive` is set, else sRGB(255,0,0).
- `Direction = rightToLeft` → mirror all x within the cell (`x → usable − x`); `context` → LTR at M1 (RTL M5).
- Gradient (`Gradient` set): IR has no gradient op; render 16 equal vertical strips along the bar length, strip i (0 at the axis/leading end) colour `= lerp(fill, tip, i/15)` per channel where `tip.ch = fill.ch + (255 − fill.ch) × 0.85`; occurrence status approximated, W2506. Solid (`Gradient` clear): one FillRect.
- Border (`Border`): StrokePath rectangle on the bar outline, 0.75 pt, in `BorderColor` — null → the bar's own fill colour. A negative bar's outline is that same `BorderColor` when `NegativeBorderSameAsPositive` is set (its default, §1); otherwise it is `NegativeBorderColor`, and null there → the negative bar's own fill colour from the bullet above — this rule's own "null → the fill colour", applied to the fill a negative bar actually uses, because §1 states no default for `x14:negativeBorderColor` (Open 11). §1's twin merge supplies all four members.
- `ShowValue` clear: suppress the cell's TextRun ops.

### 5.10 iconSet

Built-in sets and glyph order (lowest → highest). Glyph geometry is normative in the bundled asset `spec/icons/cf-icons.json` (per icon id: 1×1 viewBox, list of {fillRgba, path} rendered as IR FillPath ops). That asset also carries this table in machine form — its `sets` array is the two columns below — and `spec/icons/README.md` documents its shape, its palette and its clean-room provenance. The artwork is original: it is *a* rendering of each id, not Excel's, and the calibration of shape and colour against the oracle rig is **Open 15**. Two rows below name their ids by reference — `4ArrowsGray` and `5ArrowsGray` are "same shapes, gray", meaning the `-red`/`-yellow`/`-green` suffix replaced by `-gray` exactly as `3ArrowsGray` spells out against `3Arrows`, over the identical geometry:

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
| W2501 | warn | CF rule operand '{formula}' is not a literal or a single-cell reference on the rule's own sheet; rule not applied | cellIs/cfvo formula fails §5.1's grammar, a sheet-qualified reference included |
| W2502 | warn | Expression CF rule requires recalculation; rule not applied | type=expression before M4/recalc off — once per rule, raised when the sheet's rules are collected, so a rule covering no rendered cell is still reported |
| W2503 | info | timePeriod rule evaluated against reference date {date}; result is date-dependent | every timePeriod rule |
| W2504 | error | CF rule references missing dxfId {id}; formatting skipped | dxfId out of range — once per rule (§3 step 6), not once per cell it matches |
| W2505 | warn | Malformed cfvo ({detail}); rule not applied | missing/non-numeric @val |
| W2506 | info | Gradient data bar rendered as 16-band approximation | `DataBarSpec.Gradient` set — x14 `@gradient=1`, or Open 9's fallback on a bar with no twin |
| W2507 | warn | Custom icon entries not supported; built-in set {name} used | x14:cfIcon present |
| W2508 | warn | Unknown icon set '{name}'; rule not applied | unknown ST_IconSetType |
| W2509 | info | Whole-column CF range evaluated over rendered cells only | sqref covers full rows/columns |
| W2510 | info | dxf facet '{facet}' not applicable in CF; ignored | §6 non-facet content |
| W2511 | info | dxf gradient fill approximated as solid (first stop) | gradientFill in dxf |
| W2512 | error | CF limit exceeded ({what}); remaining rules skipped | §8 caps |
| W2513 | warn | Pivot-table CF not supported; rule skipped | conditionalFormatting @pivot=1 — once per skipped rule, as the template's singular says, so the `F-CF-pivot` occurrence count is the number of rules that did not run. A pivot block stating no `cfRule` formats nothing and reports nothing |
| W2514 | warn | x14 CF twin '{id}' matches no single classic rule ({detail}); classic attributes used | §1's twin key selects zero classic rules or several |

## Fixtures

| fixture id | exercises | key assertions |
|---|---|---|
| CF/cellis-operators | all 8 operators, numeric/string/bool literals | matched cell set; dxf fill FillRects in golden IR |
| CF/cellis-cellref | relative/absolute operand refs incl. edge wrap | per-cell operand resolution; wrap rows/cols |
| CF/cellis-mixed-types | number vs text vs bool vs blank comparisons | §5.1 mixed-class and blank-coercion table |
| CF/text-rules | 4 text types, case folding, numeric cells | fold-insensitive match; General-format serialization |
| CF/blanks-errors | 4 blank/error types incl. space-only text; every value class, all nine §2 error kinds, and the space-like characters that are **not** U+0020 (U+00A0, tab) | blank test incl. U+0020-only strings; the `not…` variants as exact negations over every cell — including §5.3's own worked case, an Error matched by `notContainsBlanks`. Whether desktop Excel loads all nine literals from a cached `t="e"` cell is recorded in the fixture's README §"Excel verdict" and pinned to the bytes in `spec/excel-verdicts.json` |
| CF/dup-unique | duplicates across ranges, text vs number keys | G15 keying; blanks/errors excluded |
| CF/top10-variants | rank/percent/bottom, ties, k>n, k=0 | threshold and tie inclusion per §5.5 |
| CF/above-average | 6 variants + stdDev 1–3, n<2 | mean/sample-stddev maths |
| CF/color-scale | 2- and 3-colour, all cfvo types | exact interpolated sRGB per cell |
| CF/data-bar-classic | classic 10/90 bars, negatives, the minimum value's own bar | bar **start and end** x ±0.05 pt — twinless, so the `none` branch's `[0, p(v)]` measured from the leading edge: the minimum value's bar is a tenth of `usable` wide rather than zero-width, and no bar is inset `0.10 × usable` in (that is `automatic`'s anchoring, see `CF/data-bar-x14`); §5.9 has no classic-only branch, so these bars are also banded (W2506), a negative bar takes the positive colour, and data spanning zero draws no axis line |
| CF/data-bar-classic-defaults | §1's classic default column: 4 classic-only bars, **no extLst anywhere** | the five defaults on `DataBarSpec`; 10/90 kept; oracle-probe input (OPEN-9) |
| CF/data-bar-x14 | automatic/middle/none axis, gradient, border, RTL direction, §1's twin key incl. an `xm:sqref` spelt in two pieces | axis x, bar rects, 16-band colours; twin merged only when `x14:id` and `xm:sqref` both agree, the sqref as a cell set (`A1:A2 A3:A4` merges against a block's `A1:A4`); an unmatchable twin → W2514 and classic attributes; negative border from `NegativeBorderSameAsPositive`/`NegativeBorderColor` |
| CF/icon-sets-all | all 17 classic sets, gte, reverse, showValue | idx selection; glyph ids; text suppression |
| CF/time-period | all 10 periods, pinned --reference-date | match windows; W2503 + approximated status |
| CF/priority-stop | interleaved priorities across blocks incl. a tie, stopIfTrue on a matching and on a non-matching rule, two dataBars / two iconSets / two colorScales over one cell, a stopIfTrue on each visual kind, an unresolvable `@dxfId`, a merged region | §3 step 2's sort and its document-order tie-break; truncation and facet claiming order; step 5's one-per-kind and §3.4's ignored stopIfTrue; step 6's W2504 once per rule with no facet claimed; the anchor cell's value for a merged region |
| CF/dxf-merge | multi-rule facet composition, numFmt, gradient dxf | facet-by-facet winner; W2510/W2511 |
| CF/expression-detect | expression rule present, at a priority that would claim everything if it matched | status=unsupported, W2502, feature counted; the ordinary rule below it still claims |
| CF/pivot-detect | a `conditionalFormatting @pivot="1"` block beside an ordinary one | status=unsupported, W2513 once per skipped rule, feature counted; the neighbouring block untouched |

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
| 9 | ~~A classic-only `dataBar` has no stated value for the five members section 2's `DataBarSpec` takes from x14: section 1 gave `@gradient`, `@direction`, `@negativeBarColorSameAsPositive` and `@axisPosition` defaults **only on the `x14:dataBar` element**, and `@border` none even there.~~ **Resolved** (Excel 16.0.20326.20100): §1 now carries a *classic* default column — `@gradient` **1**, `@border` **0**, `@axisPosition` **none**, `@negativeBarColorSameAsPositive` **1**, `@direction` **context**; the four x14 colours stay unset. Two of these **reversed** what was implemented from the x14 defaults: `@axisPosition` was `automatic` and `@negativeBarColorSameAsPositive` was `0`, which between them would have drawn an axis line and painted negative bars sRGB(255,0,0) on data Excel renders as plain leading-edge bars in the positive colour. `ReadDataBar` corrected; `@gradient`, `@border` and `@direction` confirmed as written. This also closes a latent **contradiction between §1 and §5.9**: §5.9's classic bullet already said "positive colour, no axis", which §1's x14-derived values denied — §5.9 now notes it is what the general path produces under §1's classic defaults. `MinLength`/`MaxLength`/`ShowValue` are untouched: they have a classic source (10/90/1) and x14's 0/100/1 never apply to a twinless element. | Done — one hand-authored workbook (Excel writes the x14 twin by default, so the case is unreachable otherwise), four classic-only `dataBar` rules with **no `extLst` anywhere**: positive-only, spanning zero, a 60 pt row and a 9 pt row. **Two** independent read-out paths agree on all five: the exported PDF's content stream (14 axial shading patterns, zero stroke and zero flat-fill operators, no axis line, negative bars at the positive `C0`), which carries all five on its own, and Excel's resolved object model, which corroborates every one. A third path — a raster of Excel's screen render — was attempted and dropped as undependable (probe record §3.5); nothing rests on it. Enum constants were calibrated by round-tripping each object-model value through Excel's own XML writer rather than trusted — that table also independently confirms §1's x14 default column. The "Excel injected a twin" confounder is killed by the 10/90 tripwire: this file resolves `PercentMin/Max` 10/90 while an Excel-authored `AddDatabar` in the same session gives 0/100. Evidence `docs/internal/oracle-probes/FS-04-open-9.md`; input `spec/fixtures/CF/data-bar-classic-defaults`; driver `tools/oracle-probe/fs04-open-9.ps1` (committed, re-runnable). Pinned by `CfBlocksFixtureTests` + `DataBarClassicDefaultsFixtureTests`. **Residual:** observed at one unpinned Current-Channel build; re-run on the FS-13 §2.4 pinned rig (RE-44) to confirm build-stability. Two incidental findings are recorded in the probe §6 and filed separately, not acted on here: §5.9's gradient tip constant 0.85 predicts sRGB(217,217,255) where Excel gives (216,216,255), and §5.9's 0.75 pt bar-band inset does not match the measured ~2 pt per side. |
| ~~10~~ | ~~**Three facts §1/§5 name that §2's records cannot hold.**~~ **Resolved 2026-10-07 — three members and one refusal.** Not an Excel-behaviour question, so no oracle probe was needed: each part is settled in the section that names it. **(a)** §2's `DataBarSpec` gains `bool NegativeBorderSameAsPositive`, and §1's new twin-merge bullet states which side supplies it — the twin's `@negativeBarBorderColorSameAsPositive` where there is a twin, that attribute's own default 1 where there is not. That is the no-classic-source class Open 9 settled: §1 now gives the five attributes its probe measured a *classic* default column, and this member keeps the x14 default 1 — which that probe corroborated in passing rather than assumed, reading `NegBorderColorType=1` off the resolved object model on the same twinless bars (probe record §5). It is not in §1's classic column because one read-out path is not the two that column's five rest on. **Found in the same §5.9 sentence and settled with it:** `DataBarSpec` had no `Rgba? NegativeBorderColor` either, so the flag alone would still have left a negative outline uncolourable. §2 gains both and §5.9 now reads all four border members off the merged spec instead of naming raw x14 attributes; the colour's own unstated-default case is **Open 11**. **(b)** A sheet-qualified operand is **out of scope at M1** rather than modelled: §5.1's `cellref` production drops the `[sheet '!']` part it never resolved, and a new paragraph states that the shape is recognised, refused whole-rule and reported — the parse front classifies it `CfOperandKind.Expression` and this module raises W2501 from that kind, the same path a function operand takes. `CfOperand` gains no `Sheet`, because giving it one obliges §5.1 to say whether the Δ shift crosses sheets and what an absent sheet name resolves to, and neither is inferable from the FS — that is M4's, with the recalc closure. W2501's wording is fixed: "not a literal or single cell reference" was a false sentence about `'CF'!$A$1`. **(c)** The twin match keys on **both** halves of the GUID — §1's read list now names `cfRule/extLst/ext[@uri="{B025F937-C7B1-47D3-B67F-A62EFF666E3E}"]/x14:id` and §2's `CfRule` gains `string? TwinId`, because `xm:sqref` alone cannot choose between rules that all share their block's `@sqref`. Zero matches or several → no merge, new **W2514**, classic attributes render. | **Settled in the spec and landed in the parse front on RE-151.** Nothing had been coerced while it was open, so the code half cost the fixture no new markup — it already held the classic-side ext, a twin whose `@id`/`xm:sqref` both match on `C1:C10`, and an unmatchable twin on `E1:E5`. (a)'s flag and colour are now `DataBarSpec.NegativeBorderSameAsPositive`/`.NegativeBorderColor`, taking this section's x14 defaults where there is no twin (Open 9's class again — its probe read the flag and found 1, and did not measure the colour at all) and still carried unmerged on `CfDataBarExtension` for the merge to read; (b)'s operand comes back `Expression` with its text verbatim, unchanged (`CfBlocksFixtureTests.The_operand_grammar_classifies_every_shape_FS_04_5_1_admits`); (c)'s ext reaches `CfRule.TwinId` (`The_classic_rule_keeps_its_half_of_FS_04_1s_twin_key_on_TwinId`, `A_rule_stating_no_twin_ext_carries_no_TwinId`), matched ordinal-case-insensitively on the uri like the x14 one. The twin *match*, the merge and W2514 landed on **RE-623** (`Rendlio.Layout.CfTwinKey`, `CfTwinMerge`), and the same fixture's two twins are what they are asserted against — the id compared ASCII-case-insensitively as this section says, and the `xm:sqref` as a cell set. That child also widened five of `CfDataBarExtension`'s flags to nullable: the parse had been materialising the x14 per-element defaults, which left an omitted attribute indistinguishable from a stated one and made this section's override rule unwritable for them. |
| 11 | **§1 states no default for `x14:negativeBorderColor`.** §5.9 draws a negative bar's outline from `NegativeBorderColor` whenever `NegativeBorderSameAsPositive` is 0, and that colour may simply be absent: `negativeBarBorderColorSameAsPositive="0"` with no `x14:negativeBorderColor` is a shape a producer can write. Documented fallback, stated in §5.9: the negative bar's own fill colour — that bullet's own "null → the fill colour" rule applied to the fill the negative bar actually uses, rather than a colour invented for the case. Raised by Open 10's resolution. `NegativeBorderColor` reaches `DataBarSpec` as of **RE-151**, so the parse front carries the null this row is about; the fallback itself is §5.9's and waits on the render front. | Oracle probe, one extra variant on Open 9's workbook: an x14 `dataBar` over data spanning zero with `border="1"`, `negativeBarBorderColorSameAsPositive="0"`, a positive `x14:borderColor` and **no** `x14:negativeBorderColor`. Export to PDF on the FS-13 rig and read the negative bar's outline off the rectangle — its own negative fill, the positive `borderColor`, or a third value. Encode it in §5.9 and delete this row. |
| 12 | **The primitive §5.1/§5.2/§5.4 fold through is not Unicode simple case folding on five BMP code points.** §5.1 asks for "ordinal comparison … after Unicode simple case folding (culture-invariant)", §5.2 folds needle and cell text, and §5.4 keys duplicate detection on `caseFold(s)`. The implementation (`Rendlio.Layout.CfTextFold`) compares through `StringComparison.OrdinalIgnoreCase`, which is ordinal comparison after invariant simple *uppercasing* — and five code points fold onto an ordinary letter whose uppercase they do not share, so folding calls the pair equal and this comparison does not: **U+212A** KELVIN SIGN vs `K`/`k`, **U+212B** ANGSTROM SIGN vs `Å`/`å`, **U+1E9E** LATIN CAPITAL LETTER SHARP S vs `ß`, **U+03F4** GREEK CAPITAL THETA SYMBOL vs `Θ`/`θ`, **U+2126** OHM SIGN vs `Ω`/`ω`. That is the complete BMP set, enumerated rather than sampled (`CfTextFoldTests.The_divergence_set_is_exactly_those_five_code_points`), and every case §5.1/§5.2/§5.4 name — the Turkish dotted and dotless i, `ß` against `ss`, Σ/σ/ς — agrees. Documented fallback: ship `OrdinalIgnoreCase` and pin the divergence, rather than a bespoke folding table nothing in this FS states. **Two facts settled while measuring it, and not open:** a materialised fold key is refused, because `ToUpperInvariant` answers differently under ICU and under `InvariantGlobalization` (`"ſ"` → U+0053 vs U+017F on .NET 10.0.11) and would make §5.4's duplicate detection depend on how the host runtime was built, against FS-00 §3 R4 — so §5.4 groups with a comparer; and `OrdinalIgnoreCase` itself is stable across both modes for that code point and every other measured. The set is also **the same on Linux**: the enumerating test runs on both legs, and `tools/linux-gate/linux-gate.ps1 engine` passes it in `mcr.microsoft.com/dotnet/sdk:10.0`, so the five are a property of the comparison rather than of one host's ICU build. | Excel-behaviour probe, not a code question: a workbook with `containsText "K"` (U+212A) over a cell holding `k`, and a `duplicateValues` rule over `ẞ`/`ß`, `Å`(U+212B)/`å`, `Ω`(U+2126)/`ω`. Observe which cells Excel highlights; encode the answer in §5.1 and delete this row. If Excel folds them together, §5.1 needs the CaseFolding.txt `C`+`S` mappings named explicitly and the implementation needs a table; if it does not, `OrdinalIgnoreCase` is the right primitive and §5.1's wording should say so rather than saying "Unicode simple case folding". |
| 13 | **§1's twin-merge bullet states no rule for the twin's `x14:cfvo` children.** It states the override for the x14 *attributes* and for the ten members with no classic source, and names neither the two `x14:cfvo` elements nor what they do to `DataBarSpec.Min`/`Max`. Two other sentences assume they arrive somewhere: §1's read list reads "cfvo types `autoMin`/`autoMax`", and §5.9 resolves barMin/barMax "(classic defaults: cfvo min/max; x14 `autoMin`/`autoMax` as defined)" — and the merge is the only path from the carrier to the spec §5.9 reads. So either the twin's pair replaces the classic pair, or §4's `autoMin`/`autoMax` rows are unreachable and §1's read list means only "not content to refuse". Documented fallback, implemented: **the classic cfvos stand**, and the twin's are carried unread on `CfDataBarExtension.Cfvos`. That is the conservative half — it is what "an attribute the x14 element omits overrides nothing" generalises to for an element §1 never mentions — and it is wrong for any file whose twin states `autoMin`/`autoMax`, which is what Excel writes. Not reported: §1 states no rule here, so this is a gap in the spec rather than a deviation from it, and no W25xx code covers "a child the merge did not read". | Oracle probe, one variant on Open 9's workbook: a classic `dataBar` with `cfvo type="min"`/`type="max"` over data spanning zero, twinned to an `x14:dataBar` stating `autoMin`/`autoMax`. §4 makes the two readings differ whenever min(V) > 0 or max(V) < 0 — `autoMin` is `min(0, min(V))` — so export to PDF on the FS-13 rig and read the bar's zero anchor off the content stream. Encode the answer in §1's twin-merge bullet, extend the override in `CfTwinMerge.Override`, and delete this row. |
| 14 | **§1 routes unread x14 content to W2507/W2501, and neither the carrier nor those two templates can carry the case.** §1 sends "any other x14-only rule content" to W2507/W2501 and §2's `CfRuleExtension` records it as one boolean, `CarriesUnreadContent`. Two problems follow. (a) The boolean cannot separate §5.10's `x14:cfIcon` (W2507, **approximated**, the rule still renders from its built-in set) from §4's non-literal formula cfvo (W2501, **unsupported**, rule not applied), which are the two shapes §1 names and which have opposite outcomes; the implementation routes on the *matched classic rule* instead — an `iconSet` takes W2507, everything else W2501 — which is right for every shape a producer writes and is still an inference where the twin is an `x14:iconSet` holding an `xm:f` cfvo. (b) W2501's template names an operand ("CF rule operand '{formula}' is not a literal or a single-cell reference…"), and the merge has no operand to name: it passes the fixed subject `x14:cfRule content`, with the actionable text in the feature entry's `detail`. An unmatchable twin takes W2501 and never W2507 for the same reason — W2507 promises "built-in set {name} used" and an unmatchable twin selects no rule that renders. | Two steps, in order. Enumerate the x14-only shapes real producers write into `x14:cfRule` (Excel, LibreOffice, and the three OOXML writer libraries in `docs/adr/`), by count, over the corpus — the answer decides whether (a) is a real ambiguity or a shape nothing emits. Then either widen `CfRuleExtension` to name the unread element (an enum, not the subtree — FS-01 §3 owns the read list and this must not become a second parse of x14) and give W2501 a subject worth printing, or give FS-04 a row of its own for x14 content it does not read, worded for the case, and reroute §1's sentence at it. Either way delete this row and pin the choice in `CfTwinMergeTests`. |
| 15 | **§5.10's glyph shapes and colours are the asset's own, not Excel's.** The section makes `spec/icons/cf-icons.json` normative for geometry but states no shape for any of the 51 ids and no colour anywhere — not the red of `arrow-down-red`, not the tone that separates `bars-1` from `bars-2`, not whether a `light-*` is rimmed in gray or in black. The committed asset is therefore original artwork authored from each id's plain meaning (clean room, `spec/icons/README.md`), held to one small palette, and judged by eye at §5.10's own 12 pt icon size. It is *a* faithful reading of the table; it is not claimed to be pixel-faithful to Excel, and nothing in the engine should be written as though it were. Documented fallback, in force now: the asset is the spec, and every glyph reports the same way any other rendered CF construct does — this raises no warning of its own, because §5.10 states no fidelity requirement to fall short of. Raised by RE-617, which authored the asset. | Joins Open 7 on the FS-13 oracle rig, one pass for both: the same overlay that measures size and placement also captures each glyph's shape and its sampled sRGB fill, for all 20 sets at one row height. Encode the outcome as either (a) a revised `cf-icons.json` with a `docs/internal/oracle-probes/` record, or (b) an explicit statement here that the artwork is deliberately our own, at which point this row is deleted rather than resolved. Do **not** close it by reading a competitor's glyphs — that is the clean-room rule, and it applies to colours as much as to outlines. |
| 16 | **§5.1 does not say what a `cellIs` rule whose operator and operand count do not pair evaluates to.** The section pairs each operator with an arity ("(1 operand)", "(2 operands)") and stops there, and both halves of the pair can be absent from a file this engine has to read: §1 lists `@operator` among `cfRule`'s attributes without calling it required — as it does call `@priority` — and states `<formula>` as a child appearing `0–3` times, tying neither to the other. `PARSE/cf-blocks-parse` block 3 already carries a `cellIs` rule with an `@operator` and **no** operand, so the branch is reachable in the tree today, not hypothetical. Neither the grammar (which is about one operand's *text*) nor W2501 (which quotes the operand that failed it) reaches the case: a `between` stating one well-formed literal has nothing to quote and no operand that failed anything. Documented fallback, stated in §5.1: **the rule is not applied** — no match, no claim, no `stopIfTrue` truncation — and `F-CF-cellis` records one `unsupported` occurrence per such rule. No warning code is invented for it; FS-04's table is extended by docs/FS PR or not at all. **The fallback is symmetric**: a rule stating *more* operands than its operator takes is refused on the same terms as one stating fewer. It would be cheap to read the first N and ignore the rest, and §5 even has an "are IGNORED" sentence for surplus `<formula>` children — but that sentence is scoped "For types other than `cellIs` and `expression`" and so says nothing here, which leaves "first N" an inference on a shape this row exists to say has not been measured. | Oracle probe. Hand-author the bytes: a `cellIs @operator="between"` with one `<formula>`, one with three (the surplus direction, which this row's fallback refuses and which a "first N" reading would paint), a `cellIs` with `@operator="equal"` and no `<formula>`, and a `cellIs` with no `@operator` at all — each over a column of 1…5 with an unmistakable dxf, and each in its own block so one refusal cannot mask another. Observe whether Excel loads the package at all, and for each rule it does load, which cells it highlights: no highlight (the rule is dropped), every cell (a missing operand read as an empty/zero operand), or a repair prompt. Encode the answer in §5.1 and delete this row. Until then the fixture set deliberately carries none of these shapes — a fixture pinning an unmeasured fallback would read as evidence for it. |

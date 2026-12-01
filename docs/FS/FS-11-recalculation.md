# FS-11 — Recalculation

**Purpose.** This module specifies how Rendlio Sheets produces cell values for rendering: the default cached-value mode (`--recalculate=off`, M1) and the gated all-or-nothing recalculation mode (`--recalculate=strict-v1`, M4). Rendlio Sheets never implements its own formula engine (permanent URS exclusion); strict-v1 is an adapter over an external permissive-licence engine — Formualizer (primary candidate) or IronCalc (fallback), both MIT/Apache-2.0 Rust — consumed as native libraries behind a C ABI.

## Scope

| Milestone | In scope | Out of scope |
|---|---|---|
| M1 | `--recalculate=off` (default and only mode): cached-value decoding, empty rendering for formula cells with no cached result (W6001), staleness detection (W6002), detection-only lexical scan for volatile/external functions, `formulas` block of the compat report | Any cell-value evaluation |
| M1 (RE-1153) | **Formatting evaluation** (`--recalculate=off`, always on when the native engine is available): CF expression rules, computed `cellIs` operands, formula cfvo, x14 rule content and the defined names they reference, evaluated per cell against cached values through `IRecalcEngine` (§2.7); cell values are never recalculated | Recalculation of any cell value; evaluation of anything outside the formatting scope of `spec/recalc-profile-v1.yaml` (§6) |
| M4 | `--recalculate=strict-v1`, released only if the 10-day sub-gate passes: the same `IRecalcEngine` adapter, print-closure dependency analysis, supported-profile preflight, all-or-nothing evaluation with a frozen timezone/RNG and the reference-date clock binding (§3.5) | Partial recalculation; mixing fresh and cached values (banned in all modes, forever) |
| M5–M6 | Supported Profile v1.x growth: additional functions added only after per-function certification against the Excel oracle | — |
| OUT (permanent) | An engine-authored formula engine; external data refresh; evaluation of external references; iterative calculation and circular references; evaluation of excluded-by-design volatile functions; dynamic-array recalculation in profile v1 (profile v2 candidate) | — |

## 1. Design constraints

1. **No own engine.** All parsing and evaluation of formula semantics — in strict-v1 and in formatting evaluation alike — is delegated to the external engine. Rendlio code may tokenise formula text for *detection* only (§2.4); it never computes a **cell** value, and it never computes an expression result either. CF and defined-name expressions are evaluated **only** by the external engine (§2.7). A bounded in-house expression evaluator is not a narrower version of this rule but a breach of it: a parser plus an evaluator for that grammar is the engine ADR-002 forbids, at whatever scope it is scoped.
2. **All-or-nothing is strict-v1's, and only strict-v1's.** If any cell in the print closure cannot be recalculated within the published Supported Profile, **recalculation** is refused for the whole workbook (exit 2), and fresh and cached values are never mixed in one output. **Formatting evaluation is per RULE** (§2.7): a rule the engine cannot evaluate is refused and reported, and the sheet's other rules still run. The two are not in tension, because they refuse different things — strict-v1 refuses to substitute cell values it cannot compute wholly, formatting evaluation refuses one rule's formatting and changes no cell value at all. FS-04 owns the cadence of that per-rule refusal and its warning code.
3. **Determinism.** Every evaluating mode evaluates with a frozen timezone and RNG seed regardless of the `--deterministic` flag, and with the clock **bound to the run's reference date R** — FS-04 §5.7's three-branch precedence, one of whose branches is `--deterministic`'s own — rather than to a constant this module picks (§2.7 (d), §3.5). Identical input bytes and identical options give identical results; R is resolved once, from those options and the host's date, before engine code is entered (FS-10 §7.1, FS-00 §3 R4). Cached-value rendering — §2.1–§2.6 — is deterministic without any of that, because the values come from the file.
4. **Honest reporting.** Every refusal lists the offending functions/features and their locations in the compat report. Rendering an empty cell for a missing cached value is always reported (never silent).
5. **Licensing.** Engine candidates and the shim crate must satisfy the dependency licence policy (MIT/Apache-2.0/BSD/OFL, plus `CC0-1.0` for public-domain dedications and `Unicode-3.0` for Unicode Character Database data — FS-00 §5). Both candidates qualify on licence, and **`docs/adr/019-external-formula-engine-formatting-evaluation.md` chose Formualizer** (on capability, not licence — §5.1). The chosen tree is 103 crates across the four release RIDs with **zero** outside the allow-list, and that count holds only with four cargo features disabled by name: ADR-019 §The transitive crate tree records every crate, its declared SPDX expression and the branch Rendlio relies on, and §The pin records the tag, the commit and which half of the upstream's `MIT OR Apache-2.0` is elected. This is not prose a reviewer has to re-check: the crate tree is attested in `spec/dependency-policy.json`'s `nativeComponents` register and `tools/licence-gate` fails the build on a crate the committed `Cargo.lock` resolves and the register does not attest — and on a `Cargo.lock` no entry names at all, anywhere in the tree bar the spike probes' scratch under the unpublished discovery notes (ADR-019 decision 7), which is how the shim's first commit is held to the attestation (FS-12 §15.6, `tools/licence-gate/README.md` §11).

## 2. Mode `--recalculate=off` (M1, default)

Off mode renders the values Excel last saved into the file. Rendlio does not evaluate any cell: §2.1–§2.6 below read cached values and never produce one, and the one thing off mode *does* evaluate — conditional-formatting and defined-name expressions, through the external engine and against those same cached values — is §2.7's, which substitutes no cell value anywhere.

### 2.1 Cached-value decoding

A *formula cell* is any `c` element in `xl/worksheets/sheetN.xml` that contains an `f` child element. For every cell in the used range:

1. Increment `formulas.cellsTotal` for each formula cell encountered.
2. Decode the cached value from the `v` child (or `is` child for `t="inlineStr"`) according to the cell's `@t` attribute:
   - absent or `n` — decimal number, invariant-culture parse of the `v` text (IEEE 754 double);
   - `s` — zero-based index into `xl/sharedStrings.xml` `sst/si`;
   - `str` — the cached string result of a formula, taken verbatim from `v`;
   - `b` — boolean, `v` text `0` = FALSE, `1` = TRUE;
   - `e` — error literal, exactly the FS-01 §4.3 list: `#NULL!`, `#DIV/0!`, `#VALUE!`, `#REF!`, `#NAME?`, `#NUM!`, `#N/A`, `#GETTING_DATA`, `#SPILL!`, `#CALC!`, `#FIELD!`, `#CONNECT!`, `#BLOCKED!`, `#PYTHON!` (anything else → kind `Unknown`, rendered as the literal source text per FS-01 §4.3);
   - `d` — ISO 8601 date-time in `v`, converted to its serial-number equivalent before formatting;
   - `inlineStr` — rich text from the `is` child.
3. The decoded, typed value is passed to the number-format pipeline (FS-02) and layout (FS-03) exactly as if it were a literal cell. Display-text rules for booleans and error literals are defined in FS-02; FS-11 passes the typed value through unchanged.
4. The `f` element's *text content* is treated as opaque in off mode. Only its attributes (`@t`, `@ref`, `@si`) are read, plus the detection-only scan of §2.4.

Shared formulas (`f/@t="shared"`): the master cell and every member cell carry their own cached `v`; each is decoded independently per steps 1–3. The `@si` group structure is ignored for rendering.

### 2.2 Missing cached results

A formula cell with no `v` child and no `is` child has no renderable value.

1. Render the cell EMPTY (no `TextRun` op; fills/borders still render normally).
2. Increment `formulas.cachedMissing`.
3. Record one occurrence of feature `F-REC-missing-cache` with status `skipped` and location `{sheet, ref}` (first 20 locations retained per the compat-report contract).
4. Emit one warning **W6001** per sheet that has at least one such cell (the per-sheet count goes into the message template; per-cell locations live in the feature occurrence list, not in the warnings array).

This condition alone never raises the exit code above 1 (rendered-with-warnings): it is an input-data deficiency, not an engine capability gap, so it is not classified `unsupported`.

### 2.3 Staleness detection

Emit a single informational **W6002** ("values may be stale") when either condition holds:

1. `xl/workbook.xml` contains `calcPr` with `@fullCalcOnLoad="1"`.
2. `xl/calcChain.xml` exists and is inconsistent with the parsed sheets. Consistency check: build set A = every `(sheetId, ref)` from `calcChain.xml` `c` elements (`@r` plus the inherited/explicit `@i` sheet id); build set B = every formula cell `(sheetId, ref)` encountered during sheet parsing. Inconsistent means: any member of B absent from A, or any member of A that names a nonexistent sheet or a cell that is not a formula cell. Both sets are bounded by the used-range cell cap (FS-12), so the check is memory-safe; if `calcChain.xml` is absent the check is skipped (absence alone is not an inconsistency — Excel omits the part for workbooks with no formulas and rebuilds it freely).

W6002 changes no rendering and no feature status: nothing on the page moves, and the detection is recorded `rendered` (FS-09 §3 — "faithful per the FS rule for this feature", the feature being the detection, the workbook's own cached values rendered exactly as saved). It does **not** exempt the run from **FS-09 §4**, which is the engine's one status-and-exit-code statement; what §4 now says is that its second disjunct has a floor at `warn`, and W6002 is `info` in this module's own table — so a workbook whose only entry is staleness is `success` and **exits 0**. That is a consequence of the ladder and not a carve-out from it: this module does not get to say which of its codes gate, only which are `info`, and the row above is where that is settled. **OPEN-8** records the adjudication, taken when §4 had no floor and re-read when RE-1148 gave it one. There is no dedicated report field: the warning entry is the surface.

Worth stating plainly, because it is the change a consumer will notice: a run whose cached values may be stale is a run whose *rendering is faithful* — the file's own numbers are on the page exactly as the file stored them, which is what §4's `info` means. What the workbook would show after a recalculation is a different question, and one this milestone does not answer at all; the entry is how a consumer asks it.

### 2.4 Detection-only lexical scan

The shared contract requires OUT features to be *detected* at parse time. Off mode therefore runs a lightweight lexer over each formula cell's `f` text — identifier tokenisation only, skipping double-quoted string literals and single-quote-bracketed sheet names; strictly linear, no grammar, no evaluation — to detect:

1. Excluded-by-design volatile/environment functions — **§3.4's list together with the clock functions `NOW` and `TODAY`**: each match records an occurrence of `F-REC-volatile` with status `skipped` (the value is faithfully cached — no fidelity gap; only evaluation is skipped) and detail "volatile function; cached value as saved". The cached value is still rendered normally. The clock functions are named here explicitly because §3.4 no longer refuses them (§3.5 binds them to the reference date instead), and this scan is **not** about refusal: it records that a *cell* rendered from cache rather than from evaluation, which in off mode is true of `=TODAY()` exactly as it is true of `=RAND()`, since off mode computes no cell value at all. §2.7 evaluates no cell and so records nothing here.
2. External references: workbook-level detection is primary — presence of `externalReferences` in `xl/workbook.xml` and `xl/externalLinks/externalLinkN.xml` parts records `F-REC-external-ref` occurrences (objectId = external link part name), status `skipped` (value faithfully cached; refresh is what is skipped), detail "cached value as saved; external data is never refreshed". The lexer additionally flags `[n]` bracket tokens in formula text so per-cell locations can be reported.

The scan is bounded by the single-string length cap (FS-12) per `f` element and adds O(total formula characters) work.

### 2.5 Array formula classification

1. `f/@t="array"` with a `@cm` attribute on the owning `c` element that resolves through `xl/metadata.xml` to a `futureMetadata` block named `XLDAPR` — **dynamic array formula**. Record `F-REC-dynamic-array-cached`. Every cell in the spill range carries its own cached `v` in the file; each renders from cache per §2.1.
2. `f/@t="array"` without such metadata — **legacy CSE array formula**. Record `F-REC-cse-array-cached`. The anchor cell holds the formula for the `@ref` range; every cell in `@ref` renders its own cached `v` per §2.1.
3. In both cases a member cell missing its cached `v` follows §2.2.

### 2.6 Compat report feed

Off mode fills the report's `formulas` object as: `{ cellsTotal: <count §2.1>, cachedMissing: <count §2.2>, recalcMode: "off" }`. `closureSize` is **`null`** in off mode: the key is written and its value carries the state, which is what `CompatibilityReportSerializer.WriteFormulas` emits, what `SchemaConformanceTests` pins for a minimal report, and what FS-09 §2's own example shows. The schema is looser than all three — `formulas.required` does not name the key, so a report omitting it still validates — and tightening it is a narrowing rather than an addition, which **OPEN-13** holds for the next major. Nothing may cite `closureSize` as a *schema-level* guarantee of presence in the meantime. §2.7's `expressionEvaluator` object is the one addition, and it is present only when the engine was asked for something.

### 2.7 Formatting evaluation

Off mode evaluates one class of formula and one only: the expressions that decide **formatting**. Conditional-formatting `expression` rules, computed `cellIs` operands, formula cfvo, x14 rule content, and the defined names any of them reference are evaluated through `IRecalcEngine` (§4) against the workbook's own cached values. No cell value is recalculated, substituted or re-cached by this section — what it produces is a boolean or a scalar that FS-04 consumes to decide whether a rule matches a cell and what threshold it draws at. It runs in the default mode, with no flag, whenever the native engine is available; it is not gated on the M4 sub-gate, whose subject is cell recalculation (§7).

The scope is FS-04's and FS-01's: **FS-04 owns what a rule does with the value** (matching, `stopIfTrue`, composition, the refusal's warning code and cadence), **FS-01 owns the defined-name model**, and this section owns only how the value is obtained and on what terms it is refused.

**(a) Inputs are cached values, and nothing else.** The engine is handed the workbook model as §2.1 decoded it. A formula cell contributes its **cached value only** — never its `f` text, which stays opaque here exactly as §2.1 step 4 leaves it, so a formula cell is indistinguishable to the engine from a literal cell holding the same value. A cell with **no cached value** (§2.2's case) contributes **Blank**, and **the rule is still evaluated** against that Blank: §2.2 already renders the cell empty and reports it, and refusing the rule as well would charge one input deficiency twice and leave a page with neither the value nor the formatting. What Blank coerces to inside a comparison is FS-04 §5.1's table, not this section's.

**(b) Loaded once, prepared per rule, evaluated per cell.** One engine instance and one `IWorkbookHandle` per conversion, loaded with values only (§5.4's isolation is unchanged: no file system, no clock, no RNG, no network). Then, per **rule**, one `PrepareExpression` call (§4) returning the functions used, the dependency flags and the names referenced — or a typed refusal. Then, per **cell** in the rule's applied range that is being rendered, one evaluation at a **re-anchored origin**. The re-anchoring rule is **FS-04 §5.1's, in full** — anchor = top-left cell of the first range in `sqref`, relative parts shifted by Δr/Δc, absolute parts fixed, and shifted parts **wrapped modulo sheet bounds**: `row' = ((row−1+Δr) mod 1048576) + 1`, `col' = ((col−1+Δc) mod 16384) + 1`, the mod result non-negative. It is applied **inside the shim**, by handing `EvaluateExpressions` the prepared expression and the list of target `CellRef`s: Rendlio computes the Δ, the engine applies it to the references it parsed. Rendlio rewriting the formula text per cell would be Rendlio parsing it, which §1 constraint 1 forbids. Evaluations are batched per rule so the adapter crosses the ABI once per batch rather than once per cell; results are positional against the cell list.

**The wrap clause is the half of §5.1 a third-party engine will not have, and this section rather than phase 2 decides what happens to it.** The mod is reachable rather than decorative: `sqref="D5:E6 A1:B2"` anchors the rule at `D5`, so evaluating it at `A1` carries Δ = (−4, −3) and a relative operand `C4` re-anchors to row 0, column 0 — §5.1 wraps that to `XFD1048576` and an engine doing its own re-anchoring will return `#REF!` instead. The two readings paint different cells, so the ruling is made here: **the shim applies §5.1's wrap** before the expression is evaluated, and in a build whose shim cannot be made to — which engine and at what cost is the phase-1a spike's (RE-1172) measurement, **OPEN-12** — the rule is refused by (c) row 9 rather than painted under the engine's reading. The refusal is **Rendlio's to decide, not the engine's**: `PreparedExpression.RelativeExtent` (§4) reports the smallest and largest offsets the expression's *relative* references take from the origin, and whether the rule's own `sqref` can push that extent outside the sheet follows from those four numbers and the range, with no formula text parsed on this side.

**(c) Preflight, per rule, against the formatting scope.** Before a rule is evaluated its `PrepareExpression` result is checked against the **`formatting` scope** of `spec/recalc-profile-v1.yaml` (§6). Any of the following refuses **that rule** — never the conversion, and never another rule:

1. any function outside the formatting scope;
2. any §3.4 excluded-by-design function **other than the clock row**, which (d) binds instead — so `RAND`, `RANDBETWEEN`, `RANDARRAY`, `INFO`, `CELL`, `INDIRECT`, `OFFSET`, `RTD`, `WEBSERVICE` and the pivot/cube row stay refused here exactly as they are refused there;
3. any external reference;
4. any array formula, dynamic or legacy CSE;
5. any structured table reference;
6. any defined name that cannot be resolved (FS-01's model is the resolver; an unresolvable name is a refusal of every rule that reads it);
7. any formula the engine's parser rejects;
8. any structural-limit breach — formula text > 8,192 characters, nesting depth > 64, arguments per function > 255 — the same three maxima §3.2 enforces, checked here per rule;
9. any re-anchoring that would leave the sheet, in a build whose shim cannot apply §5.1's wrap ((b), OPEN-12) — decided by Rendlio from `PreparedExpression.RelativeExtent` and the rule's `sqref`, never by the engine, and not raised at all where the wrap is applied.

The refusal **names the function or the cause**, so the report says which of the nine it was and which identifier triggered it. This is the deliberate contrast with §3.3: there, one violation anywhere in the closure refuses the whole workbook with exit 2 and writes no document, because substituting *some* cells would mix fresh and stale values. Here nothing is substituted, so a refused rule costs exactly its own formatting and the page is otherwise faithful — refusing the conversion would discard a correct rendering over one unsupported `cfRule`.

**(d) Clock binding — the one excluded-by-design row that is bound rather than refused.** `TODAY()` evaluates to **the run's reference date R**, and R is **FS-04 §5.7's**, quoted whole because a shorter reading of it is what this section has to avoid: "`--reference-date YYYY-MM-DD` if given; else in `--deterministic` mode 2000-01-01; else the conversion-time UTC date". Three branches, a precedence and not a set of cases — which is what `Rendlio.Layout.CfReferenceDate.Resolve` computes today, and what reaches evaluation as `CfEvaluationContext.ReferenceDate`, resolved before engine code is entered (FS-00 §3 R4 — engine code may not read a clock). The binding is to **R itself** rather than to any one of its branches, and that is the rule: a `timePeriod` rule and an `expression` rule on one sheet then cannot disagree about what today is, because both read the one date the run resolved.

**What (d) does not settle.** FS-04 **Open 22** files two live divergences around R and this section closes neither. **Open 22 (a):** FS-03 §11.2 pins the `&D` header field to 2000-01-01 under `--deterministic` with no exception for a stated date, while §5.7's first branch lets a stated date win — so `--deterministic --reference-date 2024-01-17` prints one date in the header and matches `timePeriod` against another, and now evaluates `TODAY()` against the second. **Open 22 (b):** FS-10 §7.1 has the host resolve `--reference-date`'s "default = today UTC" before the options form is built, so the single value that reaches the engine cannot tell §5.7's first branch from its third. Naming R rather than a fold of it is what keeps this section out of the way of both: it states no new rule about how R is resolved, so whatever FS-00 §3 and then FS-03 §11.2 and FS-04 §5.7 settle together under Open 22 moves this binding with them, and no third date is introduced in the meantime. Restating that outcome inside FS-04 is the reconciliation's own work (FS-00 §15 rule 3), and for the `expression` rules this section feeds it has nowhere in FS-04 to land today: FS-04 states no evaluation semantics for them at all — §5's disposition line makes them M4, `unsupported` + W2502 at M1, and §5 carries no subsection for the type. The FS-04 sibling of this change (phase 1d, RE-1174) is the first opportunity: whatever section it gives `expression` rules is where R has to be restated for them.

The value handed to the engine is R expressed as the workbook's **date serial** under FS-01 §4.4's date system, so a 1904 workbook and a 1900 workbook receive different numbers for the same day, which is what makes `=D$1=today` comparable against a serial in a cell. `NOW()` evaluates to **the same serial** — R at **midnight UTC**, with no fractional part — which is FS-10 OPEN-20's implemented reading of what a date-only flag denotes, and is what a `--deterministic` run's `&T` already prints. Binding rather than refusing is the whole point of the row: a template whose today-line rule is `=D$1=TODAY()` is refused into blankness by the §3.4 treatment and rendered correctly by this one, and the determinism §3.4 protects is preserved anyway, because R is resolved once from the run's options and the host's date, before evaluation, rather than read from a clock inside it.

**(e) Determinism.** Identical input bytes and identical options produce identical evaluation results, byte for byte in the report and pixel for pixel on the page (FS-00 §3 R4). Nothing in this path reads a clock, a locale or an RNG: (d)'s R arrives already resolved, as an input rather than a reading, (c) refuses every function that could observe the host, and §5.4 compiles those capabilities out of the engine. The engine's **name and version are part of the build** — pinned by the shim's `Cargo.lock` and the CI cross-build of §5.3 — so "identical options" includes them, and a build that changed engine version could legitimately change a result. That is why (h) puts the engine identity on the record: reproducing a run needs to know which engine produced it.

**(f) Budget and cancellation.** Every engine evaluation of a **(rule, cell)** pair spends **one unit** of FS-04 §8's `RENDLIO_MAX_CF_EVALUATIONS` — the sheet's existing per-sheet budget, metered where §8 already meters it. **No new FS-12 §5 row is registered**: an evaluation performed by the engine is the same work the same cap already bounds, and a second meter for it would be a second limits mechanism over one quantity. A breach behaves as §8 says — W2512, remaining rules skipped, the conversion continues — and that breach is what makes a **half-run rule** reachable in this scope, so this section says where one lands rather than leaving it to be discovered. The shape is FS-04's own and is not in doubt there: §8's Open 29 describes a rule cut *mid-sheet* as one that "ran for the cells before the breach and not for the cells after", keeping the formatting it already produced. What Open 29 leaves unsettled is the **report cadence** for it — §8 states none — and that is FS-04's to close, not this section's to pre-empt. The *count* is this section's, and a rule in that state is neither wholly evaluated nor wholly refused, so (h) rule 3 gives it a bucket of its own instead of rounding it into either. The rules the breach cuts **before any cell of theirs is formatted** are a third disposition, FS-04 §8's other half of the same pair: FS-04 reports them `skipped` under W2512 — a different code, a different status and a different word from a refusal — and this section counts them without refusing or re-reporting them. **Preparation is lazy**, which is what makes those two numbers well defined: a rule's `PrepareExpression` runs when the first cell it applies to is reached, not at load, so a rule the breach never reaches is never prepared, is charged no parse, and is absent from `prepared`. Every adapter call honours the FS-12 §8 watchdog and §9 cancellation through `CancellationToken` checkpoints **between batches**, which is the granularity §4's rule already requires of every `IRecalcEngine` call.

**(g) An unavailable engine is not a failed conversion — and it is two cases, not one.** Both end in refusals and a completed conversion. The line between them is **whether an engine identity exists to report** — the one thing (h) needs from them — and not how many rules the failure takes out, which cuts across both cases and is stated separately inside each.

1. **No engine instance — `EngineUnavailable`.** The native library is missing, fails to load, or `rendlio_recalc_v1_create` fails to initialise it: **no engine handle is ever produced**. `PrepareExpression` is never called for any rule, so the refusal cannot arrive from it: **the adapter constructs it** (§4 rule 4), one per rule that needed the engine, with the load failure as the cause. This is the **only** case with no `EngineInfo` to read, and that is a fact about where the record lives rather than a choice made here — `Info` is a property of `IRecalcEngine` (§4), so an identity exists from the moment a handle does, and here no handle ever did. (h) rule 2 says what the report carries in its place.
2. **An engine instance that faults — `EngineFault`.** A handle exists, so the identity **is** known and **is** reported (§5.2's `rendlio_recalc_v1_engine_info` reads it from the engine handle, needing no workbook); what varies is the fault's **scope**. A fault from `…_load_workbook` leaves no workbook handle to prepare against and therefore refuses **every** rule that needed the engine, with `prepared: 0`. A fault from `…_prepare_expression` or `…_evaluate_expressions` belongs to one call and refuses **that rule** only, after which the adapter goes on to the next. Either way the adapter constructs the refusal with the fault detail as the cause. **Routing a `load_workbook` fault here rather than to case 1 is the deliberate part**, because the two are easily confused and (h) rule 2 turns on the difference: `load_workbook` is handed an engine handle `create` already returned, so the engine is loaded, running and nameable, and emitting nulls for it would tell every consumer that the library never loaded — about a run whose engine is sitting right there. It would also defeat (e)'s reproducibility argument at exactly the point it is needed, withholding an identity the run holds. A rule's batches are a **unit**: its values are held until every batch has returned and applied only then, so a fault on the second batch of a three-batch rule refuses the whole rule and paints none of its cells. That is a ruling and not a detail — half a painted range reads as a rendering defect rather than as a refusal, and it keeps an engine fault out of (h) rule 3's `partial`, which (f)'s budget breach is then the only way to reach. A per-rule *refusal* is not a fault and never arrives this way — §5.2 returns it as a successful call whose payload carries an `ExpressionRefusal`.

Neither case is an exit 5, and that is a ruling rather than an omission: §3.7's exit 5 is right for strict-v1 because the run was asked to produce recalculated values and cannot, so it has nothing to deliver; here the run was asked to render a workbook, and the cached-value rendering of everything other than those rules is still faithful. FS-09 §4 then does the rest — the refusals are recorded `unsupported` per FS-09 §3, which is `unsupported-content` and exit 2 on the ladder, with the document written. A build shipped without the native library therefore behaves exactly as a build carrying it behaves on a workbook whose rules are all out of profile — on the page and on the exit-code ladder, which is the property that makes the library optional at all. The *report* still tells the two apart, and deliberately: (h) rule 2's nulls mark the missing library, where the out-of-profile run names its engine.

**(h) Report feed.** `formulas.recalcMode` stays `"off"` — nothing was recalculated, and a third enum token would tell every existing consumer that a mode it does not know about ran. The engine identity and the per-run counts go into an **optional** `formulas.expressionEvaluator` object instead:

```jsonc
"expressionEvaluator": {
  "name": "<engine name>",            // EngineInfo.Name — null only in (g) case 1, where no handle exists
  "version": "<engine semver>",       // EngineInfo.Version — part of the build (e); null with name
  "prepared": 13,                     // rules the engine was asked to prepare
  "evaluated": 9,                     // rules that produced formatting for every cell they cover
  "partial": 1,                       // rules the §8 budget cut mid-sheet (f)
  "refused": 3,                       // rules this section refused — (c)'s rows and (g)'s cases only
  "skipped": 1                        // rules the §8 budget cut before any cell of theirs (f)
}
```

**Three rules fix what those seven fields mean, because (g) case 1 and (f)'s breach are where a loose reading of them comes apart.**

1. **The object is present whenever the engine was *asked* for something**, and an ask that failed at load is still an ask. It is **absent** only when no rule needed it, so a workbook with no expression formatting produces the report it produces today, byte for byte. Absence therefore means "no rule needed the engine", never "no engine": (g) case 1 is present-with-nulls, not absent.
2. **`name` and `version` are `null` in exactly (g) case 1**, and strings everywhere else. They are `EngineInfo`'s two fields and `EngineInfo` is a property of the engine handle (§4), so the nulls mark the one state in which **no handle was ever produced** — not "the engine failed", which is a different and much larger set. Every other shape has an identity and reports it, **including a `load_workbook` fault that takes out every rule** ((g) case 2): a run may therefore report a name and a version beside `evaluated: 0`, and that pairing is meaningful rather than contradictory. The schema types both `["string", "null"]` and keeps them **required**, so the key is always present and its value carries the state; that shape is chosen here on its own terms, not by precedent from `closureSize`, whose presence is the serializer's doing and not the schema's (§2.6, **OPEN-13**).
3. **Each count is defined on its own over a stated disposition, and four of them partition the rules that needed the engine.** `prepared` stands apart: it counts the rules the engine was *asked* to prepare — those for which `PrepareExpression` returned, with or without a populated `Refusal`. The other four are dispositions of a rule, one each and none in two: **`evaluated`**, the rules that passed (c) and produced formatting **for every cell they cover**; **`partial`**, the rules the §8 budget cut **mid-sheet** — those that produced formatting for some of their cells and not the rest, a mid-sheet cut being the only way into this bucket once (g) case 2's batch rule has taken the engine fault out of it; **`refused`**, the rules this section **refused**, which is a **closed** list and not an open one — (c)'s nine preflight rows and (g)'s two cases, and nothing else; **`skipped`**, the rules the §8 budget cut **before any cell of theirs was formatted**, which FS-04 reports under W2512 with status `skipped` and which this section counts without ever calling refused. The last two are FS-04 §8's own pair and between them take every budget-cut rule, so a budget cut and a refusal are never the same event and no rule answers to both. So **`evaluated + partial + refused + skipped` = the rules that needed the engine**, exactly, and `evaluated + partial ≤ prepared`, because a rule must be prepared before it can format anything at all. **The subtraction is not a definition and does not hold in general:** `refused = prepared − evaluated` fails in (g) case 1, where nothing reaches `PrepareExpression` and a workbook with nine expression rules reports `prepared: 0, evaluated: 0, partial: 0, refused: 9, skipped: 0`. No further counter is minted beyond these: FS-04's per-rule entries name every rule with its cause, and these counts are the run's summary rather than its record.

**Decision, taken here under FS-09 §1's semver rule ("additive optional fields bump minor"): the object is added, and it is optional.** Reproducibility is the argument — (e) makes the engine's name and version part of what "identical options" means, so a report that omits them cannot serve as its own run's provenance record, which is the job FS-09 §1 gives it. The object is **absent** when the engine was never asked for anything (no workbook rule needed it), so a workbook with no expression formatting produces the report it produces today, byte for byte. The `schemaVersion` string emitted moves to `1.1` **in the build that first emits the object** — phase 2b's — and not before: a report declaring `1.1` while carrying nothing `1.1` added is a version claim with no content, and because the field is optional a `1.0` report validates unchanged against the `1.1` schema. FS-09 §2 and `schemas/compat-report.v1.schema.json` carry the field and the three rules above.

## 3. Mode `--recalculate=strict-v1` (M4, gated)

### 3.1 Pipeline position

Strict-v1 runs after the workbook model is built (Rendlio.Model) and before layout (Rendlio.Layout):

1. Build workbook model (cached values retained as loaded).
2. Compute print closure (§3.2) using the engine's parser.
3. Preflight the closure against the Supported Profile (§3.3). Refuse on any violation.
4. Evaluate the closure (§3.5) via `IRecalcEngine.EvaluateClosure`.
5. Substitute results (§3.6); proceed to layout and rendering. Rendered values come only from the engine's results — never from cache — for every closure cell.

### 3.2 Print closure

The closure is the transitive dependency set of everything that can influence printed output.

**Seed set S0:**

1. Every formula cell whose anchor lies in a printed, visible cell range. Printed ranges per sheet are taken from the FS-03 print model (print areas if defined, otherwise the used range), minus rows/columns hidden at render time. Formula cells in hidden rows/columns are not seeds but may enter the closure as dependencies.
2. Every conditional-formatting rule expression whose applied range intersects a printed visible cell. Expression-type CF rules (`cfRule/formula`) are parsed as anonymous formulas anchored at the top-left cell of the applied range and re-anchored per applicable printed cell using relative-reference semantics; their functions count toward the profile check and their references seed dependencies.
3. Every chart series data reference of charts whose drawing anchor intersects the printed area: `c:ser/c:val/c:numRef/c:f`, `c:cat` (numRef or strRef), `c:xVal`, `c:yVal`, `c:bubbleSize`, and series titles `c:tx/c:strRef/c:f`.

**Transitive expansion (worklist algorithm):**

1. `Closure := {}`; `Work :=` all formula cells in S0 plus formula cells inside ranges referenced by S0 expressions.
2. Pop cell `c` from `Work`. Call `ParseFormula`, then `GetDependencies`. During parsing collect: every function identifier used; flags for external references, array formulas, structured table references, unresolvable tokens.
3. Defined names in dependencies are resolved via `xl/workbook.xml` `definedNames` (sheet-scoped names shadow workbook-scoped names for references made from that sheet). A name that cannot be statically resolved to concrete ranges triggers refusal (W6104).
4. Range dependencies expand to the formula cells they contain, clipped to the sheet's used range (whole-column/whole-row references such as `A:A` or `3:3` clip the same way). Non-formula cells are leaves (their literal values are already in the model).
5. Each dependency formula cell not yet in `Closure` is pushed onto `Work`. Add `c` to `Closure`. Repeat until `Work` is empty.
6. Abort with exit 4 and **W6108** if `|Closure|` exceeds `RENDLIO_MAX_RECALC_CELLS` (default 10,000,000).
7. Cycle check: run Kahn's algorithm over the closure dependency graph; any remaining node after peeling (an SCC of size > 1 or a self-loop) means a circular reference — refuse with W6102.

Structural parser limits during step 2 (they mirror the file format's own maxima): formula text length ≤ 8,192 characters, function nesting depth ≤ 64, arguments per function ≤ 255. Exceeding any of these → **W6109**, exit 3 (invalid input). Off mode never enforces these because it never parses formula text.

### 3.3 Supported-profile preflight and refusal

1. Compute `Used :=` the union of all function identifiers and feature flags collected in §3.2 across the whole closure (including CF expressions and chart reference formulas).
2. Load `spec/recalc-profile-v1.yaml` (§6). `Violations := Used \ Profile`, plus these unconditional violations:
   - any external reference (`[n]Sheet!A1` form or `externalLinks` dependency) — **W6101**;
   - `calcPr/@iterate="1"` or any dependency cycle — **W6102**;
   - any array formula in the closure, dynamic or legacy CSE — **W6103** (outside profile v1);
   - any unresolvable defined name — **W6104**;
   - any formula the engine's parser rejects — **W6105**.
3. If `Violations` is non-empty: REFUSE recalculation entirely. No output document is produced. Exit code 2 (`unsupported-content`) — this is the documented exception to FS-10 §4's "output written" contract for exit 2: scripts using strict-v1 must check `result.status`, not just the exit code. The compat report gets `result.status = "unsupported-content"`, one `F-REC-profile-violation` feature entry with status `unsupported`, occurrence count, and up to 20 locations; one **W6100** warning per distinct offending function name (message carries the total use count and first location). All violations are collected and reported together — never just the first.
4. Otherwise proceed to evaluation. Never mix: there is no mode in which some cells are fresh and others stale.

### 3.4 Excluded-by-design list

These functions are outside strict-v1 *by definition*, not merely unimplemented. They can never be added to profile v1.x:

| Category | Functions | Reason |
|---|---|---|
| RNG | `RAND`, `RANDBETWEEN`, `RANDARRAY` | Non-deterministic by intent |
| Environment | `INFO`, `CELL` (all info_type arguments) | Result depends on host machine/application state |
| Dynamic reference | `INDIRECT`, `OFFSET` | Defeat static dependency-closure analysis (references are only known at evaluation time) |
| External data | `RTD`, `WEBSERVICE` | Require live data sources; Rendlio never performs network or external refresh |
| Pivot/cube | `GETPIVOTDATA`, `CUBEVALUE`, `CUBEMEMBER`, `CUBEMEMBERPROPERTY`, `CUBERANKEDMEMBER`, `CUBESET`, `CUBESETCOUNT`, `CUBEKPIMEMBER` | Depend on pivot caches / OLAP connections Rendlio does not evaluate |

Any of these appearing in the closure is a profile violation (W6100 path, exit 2). Appearing *outside* the closure is irrelevant to strict-v1 (fixture `REC-strict-outside-print` asserts this) but is still detected and reported per §2.4.

**The clock row is no longer one of them, in either evaluating mode.** `NOW` and `TODAY` used to sit at the head of this table with the reason "strict-v1 freezes the clock, so evaluating them would silently disagree with any live Excel session". They are now **bound to the run's reference date** — §3.5 for strict-v1, §2.7 (d) for formatting evaluation — and are evaluated rather than refused. Three things decided it, and the first is that the conflict was already in the specification: **FS-14 §4.1's `ReferenceDate` row** has always read "value of volatile date functions under `StrictV1` recalc (TODAY() = this date, NOW() = this date at 00:00:00)", which is the opposite of what this row said, and FS-00 §15 rule 3 requires such a pair to be closed in **both** modules in one change — this paragraph and FS-14 §4.1 are that change, and FS-14's reading is the one kept. Second, the reason the row gave does not survive the binding: a value taken from a stated option is not a reading of the wall clock, so nothing about determinism is lost, and §3.5's parameters stop being defence-in-depth for this row and become the value it evaluates to. Third, refusing the row costs real fidelity for no gain — a template whose only excluded function is `TODAY()` is refused whole under the old reading, and the rule that reads it renders nothing. What a *live* Excel session would compute is not the comparison this engine makes in any mode: a `--reference-date` run is reproducible by construction and a run without one uses the host's date, which is what an unattended conversion of a dated template means.

### 3.5 Evaluation determinism

`EvaluateClosure` is always called with fixed parameters, independent of `--deterministic`:

- `FrozenNow` = **the run's reference date R at midnight UTC** — R is FS-04 §5.7's precedence in full ("`--reference-date YYYY-MM-DD` if given; else in `--deterministic` mode 2000-01-01; else the conversion-time UTC date"), as §2.7 (d) states it and `CfReferenceDate.Resolve` computes it, taken at `00:00:00Z`. It is not a constant this section picks: the previous value, 2000-01-01T00:00:00Z, was chosen when the §3.4 clock row made it unobservable, and with that row bound (§3.4) it is now the value `TODAY()` and `NOW()` evaluate to. Expressed to the engine as the workbook's date serial under FS-01 §4.4's date system, exactly as §2.7 (d) does. `--deterministic` needs no override here, because §5.7's precedence already carries a `--deterministic` branch of its own: a deterministic run that states no date evaluates against 2000-01-01, which is the date its `&D` header prints and the date its `timePeriod` rules match against. What pinning a second constant *in this section* would do is add a third date to the page. That a deterministic run which **does** state a date still prints 2000-01-01 in `&D` while evaluating against the stated date is FS-04 **Open 22** (a)'s divergence — filed there, between FS-03 §11.2 and FS-04 §5.7, and not settled by this module (§2.7 (d));
- `TimeZoneId` = `"UTC"`;
- `RandSeed` = 0;
- culture-invariant evaluation semantics.

`TimeZoneId` and `RandSeed` remain defence-in-depth — the §3.4 list still excludes the RNG and environment rows, so no profile-v1 function can observe either. `FrozenNow` is not: it is an input with an observable result, which is why R is resolved once before the engine is called rather than invented here. What the report echoes is FS-10 §7.1's `options.referenceDate` — the stated date, or the host's default — which carries §5.7's first branch and its third but cannot express its second; that gap is Open 22 (b)'s, and until it closes it is a second reason a run that must be reproducible states the date instead of relying on the echo. Two runs over identical input bytes and options must produce bit-identical values; two runs on different days **without** `--reference-date` are two different option sets, and a run that must be reproducible states the date.

### 3.6 Substitution of results

1. For every closure cell, replace the model's cached value with the engine's result (typed: number, text, boolean, error, empty).
2. CF rule evaluation (FS-04) and chart data (FS-05) consume the fresh values; chart-internal caches (`c:numCache`, `c:strCache`) are ignored for closure-covered references in strict-v1.
3. Fresh values flow through the same number-format pipeline as cached values. `formulas` report block: `{ cellsTotal, cachedMissing (as parsed, informational), recalcMode: "strict-v1", closureSize: |Closure| }`, plus one **W6106** info summary warning.

### 3.7 Failure handling

| Condition | Behaviour |
|---|---|
| Native engine library missing or fails to load/initialise | **W6107**, exit 5 (internal error), no output |
| Engine returns an evaluation fault (not a cell-level error value) | Exit 5, no output; cell-level error values (`#DIV/0!` and the §2.1 list) are ordinary results and render as error literals |
| Closure size cap exceeded | **W6108**, exit 4, no output |
| Timeout/memory/cancellation during evaluation | FS-12 rules apply (exit 4, partial output deleted) |

### 3.8 Option validation

`--recalculate` accepts exactly `off` and `strict-v1`; any other value is a usage error, exit 3. Environment override: `RENDLIO_RECALCULATE` (same values; CLI flag wins). Under `RENDLIO_SANDBOX=1`, `--recalculate=strict-v1` is hard-disabled (FS-12 §16, W8112, exit 3). Before the M4 sub-gate ships the mode, `strict-v1` is rejected with exit 3 and a message naming the milestone.

## 4. `IRecalcEngine` adapter contract (Rendlio.Recalc)

```csharp
public interface IRecalcEngine : IDisposable
{
    EngineInfo Info { get; }                       // name, semver, abiVersion
    RecalcProfile SupportedFunctions();            // queried once at startup, cached; must match spec/recalc-profile-v1.yaml
    IWorkbookHandle LoadWorkbook(WorkbookModel model, CancellationToken ct);
    ParsedFormula ParseFormula(IWorkbookHandle wb, CellRef cell, string formulaText);
    IReadOnlyList<DependencyRef> GetDependencies(IWorkbookHandle wb, ParsedFormula formula);
    EvaluationResult EvaluateClosure(IWorkbookHandle wb, IReadOnlySet<CellRef> closure,
                                     EvalOptions options, CancellationToken ct);

    // §2.7 formatting evaluation. One Prepare per RULE, one Evaluate per BATCH of target cells.
    PreparedExpression PrepareExpression(IWorkbookHandle wb, int sheetIndex, CellRef origin,
                                         string formulaText);
    IReadOnlyList<EngineValue> EvaluateExpressions(IWorkbookHandle wb, PreparedExpression expr,
                                                   IReadOnlyList<CellRef> cells,
                                                   EvalOptions options, CancellationToken ct);
}

public sealed record EngineInfo(string Name, string Version, int AbiVersion);
public sealed record EvalOptions(DateTimeOffset FrozenNow, string TimeZoneId, int RandSeed,
                                 int MaxEvalMs, long MaxEvalCells,
                                 DateOnly ReferenceDate, DateSystem DateSystem);
public sealed record CellRef(int SheetIndex, int Row, int Col);       // zero-based
public sealed record DependencyRef(int SheetIndex, int Row1, int Col1, int Row2, int Col2,
                                   bool IsExternal, string? DefinedName);
public sealed record ParsedFormula(IReadOnlyList<string> Functions, bool HasExternalRef,
                                   bool IsArrayFormula, bool HasStructuredRef, object EngineAst);
public sealed record PreparedExpression(IReadOnlyList<string> Functions,
                                        IReadOnlyList<string> NamesReferenced,
                                        RelativeExtent RelativeExtent,
                                        bool HasExternalRef, bool IsArrayFormula,
                                        bool HasStructuredRef,
                                        ExpressionRefusal? Refusal, object EngineAst);
// Smallest and largest offsets the expression's RELATIVE references take from the prepared
// origin; absolute parts are excluded because they do not shift. All zero when it has none.
public sealed record RelativeExtent(int MinRowOffset, int MaxRowOffset,
                                    int MinColOffset, int MaxColOffset);
public sealed record ExpressionRefusal(ExpressionRefusalKind Kind, string Subject, string Detail);
public enum ExpressionRefusalKind
{
    // Reported by the engine (rule 1): §2.7 (c) rows 7, 6, 3, 4, 5, 8.
    ParserRejected, UnresolvableName, ExternalReference, ArrayFormula,
    StructuredReference, StructuralLimit,
    // Constructed by Rendlio (rule 4): §2.7 (c) rows 1, 2, 9 and (g)'s two cases.
    OutsideProfile, ExcludedByDesign, OutOfSheetReanchor,
    EngineUnavailable, EngineFault,
}
public sealed record EvaluationResult(IReadOnlyDictionary<CellRef, EngineValue> Values);
public sealed record EngineValue(EngineValueKind Kind, double Number, string? Text,
                                 bool Boolean, CellErrorKind Error);
public enum EngineValueKind { Empty, Number, Text, Boolean, Error }
```

Rules: `SupportedFunctions()` is the runtime source of truth and CI asserts it is a superset of `spec/recalc-profile-v1.yaml` (the YAML is the *published* promise; the engine may support more, Rendlio still refuses anything outside the YAML). All adapter calls honour `CancellationToken` and the FS-12 resource governor checkpoints between batches.

Rules for the two §2.7 members:

1. **`PrepareExpression` never throws on unsupported content.** Everything §2.7 (c) rows 3–8 lists arrives as a **populated `Refusal`** with the offending identifier in `Subject`, because a per-rule refusal is an ordinary outcome of this call rather than a fault: a rule the engine cannot prepare still has to be reported by FS-04 and still leaves the other rules running. A non-null `Refusal` means the other members of the record are unspecified, except `RelativeExtent`, which is `(0, 0, 0, 0)`. Rows 1, 2 and 9 are **Rendlio's** rather than the engine's: rows 1 and 2 — the profile check and the excluded-by-design check — are decided against `spec/recalc-profile-v1.yaml` from the returned `Functions` list, and row 9 from `RelativeExtent` and the rule's `sqref` (§2.7 (b)). The engine reports what a formula uses and where its relative references reach; the published promise and the sheet's own bounds decide what is allowed.
2. **`EvaluateExpressions` results are positional.** The returned list has exactly `cells.Count` entries and `result[i]` is the value at `cells[i]`; there is no dictionary, because the same prepared expression is evaluated at many origins and a `CellRef` key would lose the re-anchoring that distinguishes them. An `origin` was fixed at `PrepareExpression`; each `cells[i]` is where the expression is re-anchored to, and the Δ is applied by the engine to the references it parsed (§2.7 (b)).
3. **`EvalOptions.ReferenceDate` and `DateSystem` are the clock binding** (§2.7 (d), §3.5). `ReferenceDate` is **R** — FS-04 §5.7's three-branch precedence, resolved before the engine is called — and the adapter passes it on rather than re-deriving it from any option. `FrozenNow` is **derived** from `ReferenceDate` — that date at `00:00:00Z` — and the adapter constructs the record so the two can never disagree; `DateSystem` is what turns the date into the serial the expression compares against. Both members are read by `EvaluateClosure` and `EvaluateExpressions` alike: one clock, one binding, both modes.
4. **Five of the eleven kinds are Rendlio's to construct**, and the other six are rule 1's. `OutsideProfile` and `ExcludedByDesign` carry §2.7 (c) rows 1 and 2, decided from the returned `Functions` list against `spec/recalc-profile-v1.yaml`; `OutOfSheetReanchor` carries row 9, decided from `RelativeExtent` and the rule's `sqref`; `EngineUnavailable` and `EngineFault` carry (g)'s two cases, which `PrepareExpression` cannot report because in the first it is never called and in the second either the call itself failed or there was no workbook handle to make it against. `Rendlio.Recalc` builds all five — one `EngineUnavailable` per rule that needed an engine instance that was never created, one `EngineFault` per rule the fault takes out (the one rule whose own call returned nonzero, or every rule that needed the engine when it was `load_workbook` that faulted), one of the other three per rule it refuses — and hands them to FS-04 through the same path a populated `Refusal` takes, so a refused rule reads the same downstream whichever side decided it. Each of §2.7 (c)'s nine rows therefore has exactly one kind, and no kind is left without a producer. A fault reaches the driver the way FS-14 §6 already routes an engine defect — as a `RendlioException` out of the member that faulted — and it is the driver, not the member, that decides what to do with it: the formatting scope constructs the `EngineFault` refusal and goes on to the next rule, while strict-v1 lets the same exception become §3.7's exit 5. Nothing in this contract throws for unsupported content, which is FS-14 §6 rule 1 unchanged.
5. Every member above is required of any engine behind the shim. An engine that cannot answer `PrepareExpression` cannot serve formatting evaluation, and a build without a loadable library takes §2.7 (g) case 1's path rather than substituting a partial implementation.

## 5. Native engine integration

1. **Shim crate.** A thin Rust crate `rendlio-recalc-shim`, authored by Rendlio, wraps the chosen engine and exports a stable C ABI. Swapping engines is a shim rebuild; C# code does not change. **The engine is Formualizer, pinned at `v0.9.3`** — `docs/adr/019-external-formula-engine-formatting-evaluation.md`, which measured both candidates and chose on capability: IronCalc's only public evaluation route writes the expression into a cell and recalculates the whole model, which is the fresh/stale mixing §1 constraint 2 bans in every mode, forever. **IronCalc is not the fallback for the conditional-formatting scope** — it is disqualified on evidence, not deferred; ADR-002's naming of it as the fallback stands for the M4 `--recalculate=strict-v1` programme, which ADR-019 does not touch. The shim additionally owns four things the engine does not do, or does differently from this FS: §5.1 re-anchoring as an AST walk (FS-04 §5.1's wrap, which the engine's own offset path answers with `#REF!`), all three of §3.2's structural limits, the `Int`→`f64` normalisation §4's `EngineValue` needs, and pre-evaluating a formula-valued defined name once against the frozen clock.
2. **C ABI sketch** (wire format resolved — OPEN-1: a columnar buffer, ADR-019 decision 5):

```c
int32_t rendlio_recalc_v1_create(const uint8_t* opts, size_t len, void** out_engine);
int32_t rendlio_recalc_v1_engine_info(void* engine, RBuf* out);
int32_t rendlio_recalc_v1_supported_functions(void* engine, RBuf* out);
int32_t rendlio_recalc_v1_load_workbook(void* engine, const uint8_t* blob, size_t len, void** out_wb);
int32_t rendlio_recalc_v1_parse(void* wb, const uint8_t* req, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_dependencies(void* wb, const uint8_t* req, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_evaluate(void* wb, const uint8_t* closure, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_prepare_expression(void* wb, const uint8_t* req, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_evaluate_expressions(void* wb, const uint8_t* req, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_last_error(void* engine, RBuf* out);
void    rendlio_recalc_v1_free(RBuf*);
void    rendlio_recalc_v1_destroy_wb(void* wb);
void    rendlio_recalc_v1_destroy(void* engine);
```

Return 0 = success; nonzero = fault. A fault from `rendlio_recalc_v1_evaluate` maps to §3.7's exit 5; a fault from the two `*_expression(s)` exports maps to §2.7 (g) **case 2**'s per-rule refusal (`EngineFault`) and never to an exit code, which is the one place the two scopes read the same return value differently. A fault from `rendlio_recalc_v1_create` is case **1** instead (`EngineUnavailable`), because no engine handle was produced: `rendlio_recalc_v1_engine_info` has nothing to read, and (h) rule 2's nulls are then the only honest answer. A fault from `…_load_workbook` is case **2** (`EngineFault`) and **not** case 1, even though it refuses every rule rather than one — it is handed an engine handle `create` has already returned, so the identity is readable and is reported, and what records the failure is `prepared: 0` rather than a withheld name. That is why `rendlio_recalc_v1_engine_info` is an **engine**-level export rather than a workbook-level one: the identity has to survive a workbook that never loaded, or the split between the two cases is not implementable. A **per-rule refusal is not a fault**: it is returned as a successful call whose payload carries the `ExpressionRefusal` of §4. All buffers are engine-allocated and freed via `rendlio_recalc_v1_free`.
3. **Packaging.** Native libraries are built by Rendlio CI from a pinned upstream tag with a checked-in `Cargo.lock` (supply-chain rules in FS-12 §15) and shipped in `runtimes/<rid>/native/` for **win-x64, linux-x64, linux-arm64 and osx-arm64** inside the `Rendlio` package family — the **same four RIDs `release.yml`'s publish matrix already builds the CLI for**, cross-built in the same workflow, so the shim can never ship for a platform the product does not, or miss one it does. `osx-x64` was listed here and is **dropped**: `release.yml` builds no `osx-x64` archive, so the entry promised a native asset with no host to carry it. `Rendlio.Recalc` is the only project permitted to P/Invoke the shim. A build for which no asset resolves is §2.7 (g) case 1 in the formatting scope and §3.7's exit 5 in strict-v1, which is what makes the library optional rather than required.
4. **Isolation.** The engine receives only the workbook model data (cell values, formulas, names); it has no file-system, clock, RNG, or network access paths — the shim compiles the engines with any such features disabled. **Measured for the chosen engine rather than assumed**, in ADR-019 §Isolation: the `system-clock` feature is off so the injected `DeterministicMode` is the only clock there is; `rand` is taken with `small_rng` only and `getrandom` is not reachable from it, so `RAND()`, `RANDBETWEEN()` and `RANDARRAY()` return the same values on every call and on every RID; no network crate is in the linked tree; and the one filesystem path in a linked crate is reachable only from a topology strategy whose mode defaults to off, with zero files created over a whole probe run. One residual is named there rather than waved at — `formualizer-workbook` links `tempfile` outside any feature gate, unreachable from every path the shim calls — and the remedy, dropping that crate for `formualizer-eval`'s resolver traits, is carried as ADR-019's `OPEN-B`.

## 6. Supported Profile document

`spec/recalc-profile-v1.yaml` is the published, versioned promise of what the engine evaluates, **per scope**. There are two scopes and one function list can belong to both: `formatting` is §2.7's, reached in the default mode; `strict-v1` is §3's, reached only under the flag. Format:

```yaml
schema: rendlio-recalc-profile/v1
profileVersion: "1.0"
engine: formualizer
engineVersion: "<pinned semver>"
clockBinding: reference-date          # NOW/TODAY evaluate to the run's reference date (§2.7 d, §3.5)
scopes:
  formatting:                         # §2.7 — certified against Excel-saved cached values
    - name: SUM
      argForms: ["number|range, ... (1..255)"]
      certifiedBy: REC/format-eval-certify-math#row3
      notes: ""
    - name: WEEKDAY
      argForms: ["serial, number?"]
      certifiedBy: REC/format-eval-certify-date#row12
      notes: "return types 1, 2 and 3 certified; other return types not certified"
  strict-v1:                          # §3 — certified against the FS-13 Excel oracle rig
    - name: VLOOKUP
      argForms: ["any, range, number, logical?"]
      certifiedBy: REC/vlookup-approx
      notes: "approximate-match parity certified by fixture REC-vlookup-approx"
excludedByDesign:
  rng: [RAND, RANDBETWEEN, RANDARRAY]
  environment: [INFO, CELL]
  dynamicReference: [INDIRECT, OFFSET]
  externalData: [RTD, WEBSERVICE]
  pivotCube: [GETPIVOTDATA, CUBEVALUE, CUBEMEMBER, CUBEMEMBERPROPERTY,
              CUBERANKEDMEMBER, CUBESET, CUBESETCOUNT, CUBEKPIMEMBER]
structuralExclusions: [external-references, iterative-calculation, circular-references,
                       dynamic-arrays, cse-arrays]
```

Rules:

1. **A function enters a scope only with at least one certification fixture, and the oracle differs per scope.** The `strict-v1` scope keeps this section's original rule: parity against the **Excel oracle rig** (FS-13), because what it certifies is a recalculated *cell value* and only the rig can produce Excel's. The `formatting` scope is certified against **Excel-saved cached values**: a `REC/format-eval-certify-*` fixture carries the same expression twice — once as the CF rule and once as a helper cell whose result Excel computed and saved — and the function is certified when the engine reproduces the saved value. That is a weaker oracle than the rig and deliberately so: it settles the *value* an expression evaluates to, which is the whole of what §2.7 consumes, and it is available today where the rig is commissioned and not yet delivered. `certifiedBy` names the fixture row, so a scope entry with no fixture is visible as a missing key rather than as an absent argument.
2. `excludedByDesign` and `structuralExclusions` apply to **both** scopes. The `clock` list is **gone** — `NOW` and `TODAY` are no longer excluded by design in either mode (§3.4) — and `clockBinding: reference-date` states in its place what they do evaluate to. A file still carrying a `clock` list is stale.
3. The file is published on rendlio.com next to the fidelity scoreboard; profile versions only ever add (1.0 → 1.1); removals would be a new major profile. Adding a **scope** is additive in the same sense; a function moving between scopes is not a removal as long as it is certified in the scope it lands in.
4. Until the certification child (phase 3e, RE-1185) populates it, `scopes.formatting` is **empty**, and §2.7 (c) row 1 therefore refuses every rule with the function named. That is the honest state, not a defect: an empty published promise promises nothing and refuses everything, which is the failure mode this document prefers to a silent approximation.

## 7. Sub-gate protocol (summary; normative source is the URS)

**This protocol is strict-v1's, and nothing else's.** Every step below is about recalculated *cell values* — a corpus of formula-dense workbooks, closure value comparison against Excel, closure performance at 100k and 1M cells — and none of it is a precondition for §2.7, which recalculates no cell and whose function set is a fraction of a percent of this one's. Formatting evaluation ships on its own three-part gate, stated here so neither is read as the other's:

- **the spike memo** — phase 1a (RE-1172): C ABI shim feasibility for each candidate engine, function coverage measured against the template expressions, and clock injection, whose outcome the engine-choice ADR records;
- **the certification fixtures** — phase 3e (RE-1185): `scopes.formatting` of `spec/recalc-profile-v1.yaml` populated function by function from `REC/format-eval-certify-*` parity against Excel-saved cached values (§6 rule 1), with everything the engine gets wrong left out and recorded;
- **the template acceptance** — phase 3f (RE-1186): the Vertex42 Simple Gantt and the three companion templates rendered end to end at a stated `--reference-date`, their expression rules producing the highlight set their Excel-saved helper values predict.

A pass on those three ships §2.7. It ships no part of §3, and a fail on the 10-day protocol below does not withdraw §2.7 — the two share an adapter and a shim, not a verdict.

The M4 strict-v1 sub-gate is a 10-day evaluation. Strict-v1 ships only on a pass.

1. **Days 1–2 — corpus assembly.** At least 10 buyers' authorised workbooks (under NDA, redacted where needed) plus 25 formula-dense harness workbooks.
2. **Days 3–4 — preflight accuracy.** Run the §3.3 preflight over the corpus; manually verify every refusal. Target: zero false-accepts (a workbook accepted whose closure contains semantics the profile does not cover); the false-reject rate is recorded and drives profile scope.
3. **Days 5–7 — dependency-closure value comparison vs Excel.** Recalculate each accepted workbook in Excel (harness automation) and in the engine; compare closure cells one by one: text/boolean/error results must match exactly; numeric tolerance is OPEN-2. Target ≥ 99.9% parity with zero unexplained mismatches.
4. **Days 8–9 — performance on large books.** Closures of 100k and 1M formula cells: targets 100k < 10 s and 1M < 120 s, additional resident memory < 1 GB, on the M5 reference machine (4 vCPU).
5. **Day 10 — decision memo (ADR).** Pass → integrate Formualizer. Conditional fail → run a compressed 5-day repeat on IronCalc. Fail → strict-v1 is deferred; off mode remains the only mode and the roadmap is re-planned.

## 8. CLI surface

```
rendlio sheets convert book.xlsx -o out.pdf --recalculate=off        # default; flag optional
rendlio sheets convert book.xlsx -o out.pdf --recalculate=strict-v1  # M4, gated
```

Exit codes follow the shared contract: refusal = 2; missing-cache/stale warnings alone = 1; closure cap = 4; engine load/evaluation fault = 5.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-REC-cached-values | Formula results rendered from cached values | M1 |
| F-REC-missing-cache | Formula cell without cached result rendered empty (status `skipped`) | M1 |
| F-REC-stale-detect | Staleness detection (fullCalcOnLoad / calcChain inconsistency) | M1 |
| F-REC-shared-formula | Shared formula groups rendered from per-cell caches | M1 |
| F-REC-cse-array-cached | Legacy CSE array formulas rendered from cached values | M1 |
| F-REC-dynamic-array-cached | Dynamic-array spill ranges rendered from cached values | M1 |
| F-REC-format-eval | CF/defined-name expressions evaluated through the external engine against cached values | M1 |
| F-REC-strict-v1 | All-or-nothing recalculation via external engine | M4 |
| F-REC-closure | Print-closure dependency analysis | M4 |
| F-REC-profile-preflight | Supported-profile preflight and collected refusal | M4 |
| F-REC-profile-violation | Closure content outside Supported Profile (status `unsupported`) | M4 |
| F-REC-external-ref | External workbook references — evaluation (detection is M1 via §2.4) | OUT |
| F-REC-iterative | Iterative calculation / circular references — evaluation | OUT |
| F-REC-volatile | Excluded-by-design volatile/environment functions — evaluation (detection M1) | OUT |
| F-REC-dynamic-array-recalc | Dynamic-array recalculation (profile v2 candidate) | OUT |

## Warning codes

| Code | Severity | Message template | When |
|---|---|---|---|
| W6001 | warn | "Sheet '{sheet}': {n} formula cell(s) have no cached result and were rendered empty" | Off mode, once per affected sheet (§2.2) |
| W6002 | info | "Workbook requests full recalculation on load or has an inconsistent calc chain; cached values may be stale" | Staleness detection (§2.3), once per workbook |
| W6100 | error | "Recalculation refused: function {name} is outside Supported Profile v1 ({count} use(s), first at {location})" | Strict-v1 preflight, once per distinct function |
| W6101 | error | "Recalculation refused: external reference at {location}" | External reference in closure |
| W6102 | error | "Recalculation refused: iterative calculation enabled or circular reference involving {location}" | `calcPr/@iterate="1"` or dependency cycle |
| W6103 | error | "Recalculation refused: array formula at {location} (dynamic and CSE arrays are outside profile v1)" | Array formula in closure |
| W6104 | error | "Recalculation refused: defined name '{name}' cannot be resolved statically" | Unresolvable defined name in closure |
| W6105 | error | "Recalculation refused: formula at {location} could not be parsed" | Engine parser rejection |
| W6106 | info | "Recalculated {n} cell(s) in the print closure using {m} distinct function(s)" | Strict-v1 success summary |
| W6107 | error | "Recalculation engine unavailable: {detail}" | Native library load/init failure (exit 5). In formatting evaluation the same failure is reported through FS-04's refusal path and the run continues — §2.7 (g) case 1, no exit 5, no W6107 |
| W6108 | error | "Recalculation closure exceeds limit ({n} > {max} cells)" | Closure cap breach (exit 4) |
| W6109 | error | "Formula at {location} exceeds structural limits (length ≤ 8192, depth ≤ 64, args ≤ 255)" | Strict-v1 parse-time structural cap (exit 3) |

**No W6xxx row is minted for §2.7's per-rule refusal, and that is deliberate.** The refusal is a statement about a *conditional-formatting rule that did not run*, which is FS-04's subject and already has FS-04's code and FS-04's cadence — one entry per rule, raised when the sheet's rules are collected. A second code in this range would report the same event twice under two owners, and FS-00 §8 partitions the ranges precisely so one event has one code. What this section owes FS-04 is the **cause**, named per §2.7 (c), which FS-04's message carries; the sibling FS-04 child (phase 1d, RE-1174) amends that row's wording to hold it. The one row here that formatting evaluation touches is W6107's, which it narrows rather than reuses.

## Fixtures

All under `spec/fixtures/REC/<name>/` (input.xlsx + expected.ir.json and/or expected assertions + README.md), where `<name>` is the fixture id below with its `REC-` prefix dropped — the directory already carries the area (`spec/fixtures/REC/stale-fullcalc`, not `…/REC/REC-stale-fullcalc`), and `tools/gen-features`'s I8 fixture-path shape is `AREA/kebab-name`.

| Fixture id | Exercises | Key assertions |
|---|---|---|
| REC-cached-basic | Off mode over numeric/string/bool/error cached results | IR text identical to literal-cell rendering; `formulas.cellsTotal` correct; exit 0 |
| REC-missing-cache | 3 formula cells without `v` | Cells empty in IR; `cachedMissing=3`; W6001 once; F-REC-missing-cache 3 occurrences `skipped`; exit 1 |
| REC-stale-fullcalc | `calcPr/@fullCalcOnLoad="1"` | W6002 info, once, the run's only warning; **exit 0** per FS-09 §4's floor (OPEN-8, re-read by RE-1148) |
| REC-stale-calcchain | calcChain missing one formula cell | W6002 info emitted exactly once; **exit 0** per FS-09 §4's floor, and **exit 1** for `input-bad-sheet-id.xlsx`, whose W2010 is a `warn` (OPEN-8, re-read by RE-1148) |
| REC-shared-formula | Shared formula group with per-cell caches | Every member renders its own cached value |
| REC-cse-array-cached | Legacy CSE array (`f/@t="array"`, no XLDAPR metadata) | All `@ref` cells render from cache; F-REC-cse-array-cached recorded |
| REC-dynamic-array-cached | Spill range with XLDAPR metadata | Spill cells render from cache; classified dynamic, not CSE |
| REC-error-cached | All cached error literals per FS-01 §4.3 | Exact literal strings in IR text runs |
| REC-volatile-detect | `NOW()`/`RAND()` with cached values, off mode | F-REC-volatile occurrences for **both** — §2.4's list keeps the clock functions though §3.4 no longer refuses them; values still rendered from cache; exit ≤ 1 |
| REC-strict-basic | Strict-v1 over SUM/IF chain whose cached values are deliberately wrong | Rendered values equal engine results, differ from cache (proves no cache leakage); W6106; `recalcMode="strict-v1"`, `closureSize` set |
| REC-strict-refuse-function | One out-of-profile function inside closure | Exit 2; W6100 names it with location; no output file |
| REC-strict-refuse-external | `[1]Sheet1!A1` in closure | Exit 2; W6101 |
| REC-strict-refuse-volatile | `RAND()` in closure | Exit 2; W6100 (excluded-by-design). **`NOW()` is no longer this fixture's input**: §3.4's clock row is bound rather than refused, so a `NOW()` closure now *evaluates*, and an input that stopped refusing would leave the row asserting nothing |
| REC-strict-refuse-circular | A1→B1→A1 cycle | Exit 2; W6102 |
| REC-strict-refuse-array | CSE array in closure | Exit 2; W6103 |
| REC-strict-cf-closure | CF expression pulling an off-page dependency chain | Dependency cells in closure; CF colours computed from fresh values |
| REC-strict-chart-closure | Chart series referencing formula cells | Series data equals engine results, ignoring `c:numCache` |
| REC-strict-outside-print | Out-of-profile function on a sheet excluded from print area | Strict-v1 succeeds (exit ≤ 1); function still detected per §2.4 |
| REC-strict-closure-cap | Closure larger than a test-lowered `RENDLIO_MAX_RECALC_CELLS` | Exit 4; W6108; no output file |
| REC-strict-clock-bound | `=TODAY()` and `=NOW()` cells in the closure, run twice at two different `--reference-date` values | Both runs succeed (exit ≤ 1) rather than refusing; each cell's value is that run's date as the workbook's serial, `NOW()` with no fractional part; the two runs differ only in those cells (§3.4, §3.5) |

**The formatting-evaluation fixtures live outside `REC/`, and they are named here rather than listed in `spec/features.yaml`.** `F-REC-format-eval`'s acceptance-critical pair is **`spec/fixtures/CF/expression-gantt`** and **`spec/fixtures/CF/defined-name-today`** (phase 3a, RE-1178) — they sit under `CF/` because the construct they exercise is a conditional-formatting rule, and FS-04's Fixtures table is where their assertions are stated. The certification family is **`spec/fixtures/REC/format-eval-certify-*`** (phase 3e, RE-1185), one workbook per function family, and those *are* `REC/` fixtures; they are not rows of the table above because what each certifies is a §6 scope entry rather than a rule of this document.

The entry in `spec/features.yaml` carries **no `fixtures:` list today**, and the child that creates each directory adds it in the same commit. That is forced by the tooling rather than chosen: `gen-features`' **REG003** is ungated — "a listed path must never dangle", checked at every gate including `none` — so listing a directory before it exists reddens `validate` for every branch in the tree until the fixture lands. REG002, the check that would *require* a list, is the one `spec/gate.current: none` switches off. Naming the directories in prose here and listing them in the yaml when they exist satisfies both.

## Traceability

URS identifiers follow the signed URS numbering; the exact ID binding is verified in OPEN-6.

| URS ref | Requirement (abbreviated) | Covered by |
|---|---|---|
| URS-REC-01 | Cached-value rendering is the default; no own formula engine, ever | §1, §2 |
| URS-REC-02 | Optional recalculation via an embedded permissive engine, strict all-or-nothing mode (M4) | §3 |
| URS-REC-03 | Recalculation ships only through the 10-day sub-gate | §7 |
| URS-REC-04 | Honest compat reporting of missing/stale/unsupported formula content | §2.2–2.4, §2.7 (c)(g)(h), §3.3, warning table |
| URS-DET-01 | Deterministic output mode | §2.7 (e), §3.5 |
| URS-LIC-02 | Dependency licence policy (MIT/Apache-2.0/BSD/OFL, plus CC0-1.0 for public-domain dedications) | §1.5, §5 |

## Open decisions

| # | Decision | Discovery task |
|---|---|---|
| ~~OPEN-1~~ **RESOLVED** (RE-1172 measured, RE-1175 accepted) | ~~C ABI wire format for bulk data (UTF-8 JSON vs FlatBuffers columnar buffers)~~ **The columnar buffer**, recorded in `docs/adr/019-external-formula-engine-formatting-evaluation.md` decision 5. Three planes — a kind byte, an `f64` little-endian word, a pooled UTF-8 string plane with `u32` offsets — plus a sparse address plane. Measured on this scope's own payload rather than an abstract one, a 200,000-cell values snapshot of a 500 × 400 used range: **2,755,507 bytes against UTF-8 JSON's 3,893,657** (1.41× smaller) and a **9–17 ms round trip against 623–742 ms** (36–82× faster, ~2,100× on the read alone, because a number is read in place and a string is a slice of the pool while JSON's cost is `serde_json` building a `Value` tree). The format is implemented and exercised end-to-end through the C ABI by the prototype beside the memo, so the numbers are the format that ran. **FlatBuffers was deliberately not measured**: it would add a dependency and a schema compiler to answer a question a 200-line hand-rolled codec already answers, and the numbers above are the argument for not adding it. This item is the shim's own marshalling, outside the engine and byte-identical whichever engine is behind it, which is why it was measured once rather than once per candidate. | Done — §5.2's sketch carries the resolution, the codec is `RE-1153-shim-prototype/src/wire.rs` and the measurement is the memo's item 9. What remains is not this row's: the entry point the format is carried over is ADR-019's `OPEN-E`, closed there in favour of an eighth `rendlio_recalc_v1_evaluate_formatting` signature. |
| OPEN-2 | Numeric comparison tolerance for the sub-gate oracle | Build fixture summing 10,000 × 0.1 plus long division chains in Excel; capture Excel's stored binary doubles; compare engine bit patterns; encode exact/ULP/relative rule |
| OPEN-3 | Structured table references (`Table1[Col]`) in profile v1 | Verify Formualizer parse+dependency support with a table fixture; if solid, add to profile v1.0 with certification fixture, else document as W6100 refusal |
| OPEN-4 | Legacy CSE arrays as a profile v1.1 candidate | Build 5 CSE fixtures in Excel across SUM/INDEX/MMULT patterns; run engine parity; decide include/exclude |
| OPEN-5 | Sheet-scoped defined-name shadowing edge cases. **Now reached by §2.7 as well as §3.2**, and reached there first: a CF expression naming `today` on a sheet that declares its own `today` is the shape `spec/fixtures/CF/defined-name-today` is built around, so the formatting scope meets this question before strict-v1 ever ships. No second row is minted — it is one question about one resolution rule, and FS-01 owns the model both scopes read. Documented fallback until it is measured, unchanged in substance and now stated for both: the name is resolved by §3.2 step 3's rule (sheet-scoped shadows workbook-scoped for references made from that sheet), and a resolution this document cannot justify refuses the rule per §2.7 (c) row 6 rather than guessing a binding. | Build fixture with identical workbook- and sheet-scoped names referenced from both scopes in Excel; observe resolution; encode in §3.2 step 3 and cite it from §2.7 (c) row 6. The fixture exists as a deliverable already — `spec/fixtures/CF/defined-name-today` (phase 3a, RE-1178) carries a sheet-scoped `today` on Sheet2 shadowing the workbook-scoped one — so the discovery task is the probe over that workbook rather than a new one |
| OPEN-6 | Binding of the traceability table to final URS requirement IDs | Cross-check against the signed URS index; update table |
| OPEN-7 | **Which workbook identifier `calcChain/c/@i` names.** §2.3 calls it "the inherited/explicit `@i` sheet id" and ECMA-376 Part 1 §18.6.2 calls it "the index of the sheet with which the cell is associated" — which reads equally as `sheet/@sheetId` and as a position in the `sheets` list, and the two coincide in most files Excel writes. Implemented: matched against **`sheet/@sheetId`**, the reading §2.3's own wording supports; the model member it needs is FS-01 **OPEN-31**. A wrong reading here can only add or drop the informational W6002 — no rendering and no feature status move with it (§2.3) — so the blast radius is one warning, and since RE-1148 gave FS-09 §4 a floor at `warn` it is one warning and no exit code: an `info` entry does not reach the verdict, so a workbook with no other deviation exits 0 either way. The blast radius is therefore what a consumer reads, not what a script branches on. See **OPEN-8**. | Scan the acquisition corpus for workbooks whose `sheet/@sheetId` values differ from their `sheets` positions (a workbook with a deleted and re-added sheet is the common shape) and compare each one's `calcChain/c/@i` against both readings; encode the winner in §2.3. Pinned by `spec/fixtures/REC/stale-calcchain`, whose sheet deliberately declares `sheetId="7"` at position 0 so the two readings disagree. |
| OPEN-8 | ~~**§2.3 and FS-09 §4 state different exit codes for the same run.**~~ **Resolved** (2026-10-08, FS-11 and FS-09 owners; not an Excel-behaviour question — two normative documents disagreed): **FS-09 §4's ladder wins, and §2.3 now states its consequence rather than an exemption from it.** §2.3 read "W6002 is informational only; it does not change rendering, statuses, or the exit code"; FS-09 §4 reads "elif any warning OR any approximated → warnings / 1" with no severity carve-out. Five reasons decided it. **(1) Ownership.** FS-09 §4 is titled "Result status & exit-code derivation (normative)" and both restatements of the exit set — FS-00 §8 and FS-10 §4 — cite it rather than qualify it; §2.3's sentence was a per-code restatement, which is the drift FS-01 OPEN-36 was filed for. **(2) §2.3 was the outlier among three surfaces, not one of two.** FS-01 §7's exit mapping ("Otherwise warnings present → exit 1, clean → exit 0") and FS-10 §4's exit-1 row ("report has warnings/approximated") both gate on presence with no mention of severity. **(3) The severity-filtered ladder was not available for free.** W6002 is not the only `info` code with a landed emitter — W1013, W1025, W1027, W1029, W2003, W2004, W2009 and FS-02's W2104/W2107/W2108/W2110 all reach `ReportBuilder` — and two suites that predate this adjudication already pin info-only → exit 1 for codes that are not W6002: three rows of `DetectOnlyPartsTests.Each_row_of_the_part_table_warns_and_records_its_status` (`comments`, `threadedComment`, `vmlDrawing`: `Info` + `skipped`), and — cleanest of all — `DetectOnlyContentTests.Sheet_protection_is_an_info_warning_and_no_occurrence`, where W1027 is the report's *only* content, no feature occurrence beside it, and the exit code is 1. FS-01 §7's status policy ("never escalate the exit code beyond 1") and its `PARSE/detect-only-parts` fixture's explicit **exit 1** say the same in prose. This was measured rather than argued: mutating `ReportBuilder`'s `_warnings.Count > 0` to skip `info` reddens all of them. **(4) What exit 0 means.** FS-10 §4 defines 0 as "No warnings" — literally, not "no warnings worth acting on". Severity is a *presentation* key (FS-09 §6 sorts by it, FS-10 §6 prints by it); a consumer who wants to ignore `info` reads the warnings array, which is why the ladder asks whether a deviation was recorded at all. **(5) §2.2, one paragraph up, already had the right phrasing.** "This condition alone never raises the exit code above 1 (rendered-with-warnings)" — the same module, the same page, stating the ladder as a bound rather than as an exemption. That §2.3 then wrote "does not change … the exit code" reads as a slip in wording, not as a product decision that info-severity never gates — the reading an internal review reached independently, whose suggested restatement is what this row carries out. No engine code changed: `ReportBuilder` passes `_warnings.Count > 0` and always did, which is why this was filed as a document conflict and not as a defect. **Re-read 2026-11-27 (RE-1148), and the adjudication stands where it was aimed.** What this row settled was *ownership* — FS-09 §4 is the one status-and-exit-code statement and no module exempts its own code from it — and that is untouched. What has moved is §4's content: it now carries a **floor**, stated once for every code in every module, under which an `info` entry does not reach the verdict. So W6002-only runs exit 0, by the ladder rather than by the exemption this row refused, and §2.3 says so in those terms. Reason (3) above is the one that reads differently now: the two suites it cited as already pinning info-only → exit 1 (`DetectOnlyPartsTests`' three `info` part rows, `DetectOnlyContentTests.Sheet_protection_is_an_info_warning_and_no_occurrence`) were re-aimed to exit 0 in the same change, and the mutation it describes — skipping `info` in `ReportBuilder` — is now the implementation rather than the defect. Reason (4) moved with it: FS-10 §4's exit-0 row no longer reads "No warnings" literally. Reasons (1), (2) and (5) are unaffected, and (1) is why this is a re-read and not a reopening. | Done — §2.3 states the exit-0 consequence and points at FS-09 §4, FS-09 §4 states its floor in prose, the two REC fixture rows and both fixture READMEs say exit 0, and OPEN-7's blast-radius sentence is corrected twice over (a dropped W6002 moves neither rendering nor the exit code). Pinned by `Fs11ExitContractTests`, which reads §2.3 for the withdrawn claim, reads this row, and asserts the behaviour from both directions — the eight REC staleness inputs carry W6002 or not by §2.3's conditions, and exit 1 only where a `warn` accompanies it (`input-bad-sheet-id.xlsx`'s W2010), and a report holding one `info` warning and nothing else resolves to `success` / 0 (`ReportStatusLadderTests.An_info_warning_alone_is_exit_zero`) while one `warn` among any number of `info` entries is still 1 (`…An_info_warning_beside_a_blocking_one_does_not_lower_the_verdict`). This cell said `rendered-with-warnings` until the same 2026-11-27 re-read, which is precisely the drift OPEN-36 named: the description column above was re-read and dated while the disposition column went on quoting the verdict the ladder had just stopped giving, and cited as its evidence the class that had been re-aimed to assert the opposite. The gate refuses the *vocabulary* of an exit-code exemption in §2.3 rather than only the withdrawn sentence, for OPEN-36's reason: a faithful restatement today is a stale one after the next edit to FS-09 §4. |
| OPEN-9 | **Numeric parity tolerance for the `formatting` scope — OPEN-2's twin, and not answerable by it.** §6 rule 1 certifies a formatting-scope function by comparing the engine's result with the value Excel *saved*, and this document does not say what "equals" means for a `double` there. OPEN-2 asks the same question of the sub-gate oracle, whose comparand is a value Excel computed live on the rig; the two comparands are produced by different paths through Excel and a tolerance measured on one is not evidence about the other, so the rows stay separate until one measurement covers both. The stakes here are narrower and that is what makes an exact rule affordable: a formatting-scope result is consumed by a *comparison* (`≥`, `=`, a cfvo threshold), so a last-bit difference changes a cell's colour only when a value sits exactly on a threshold — rare, and visible when it happens. **Documented fallback, and what phase 3e implements until this is settled: bit-identical** (`BitConverter.DoubleToInt64Bits`), with any function needing a tolerance left OUT of `scopes.formatting` and recorded with its measured mismatch. That is the strict reading, so it can only under-certify. | Take the function families phase 3e (RE-1185) reports as needing a tolerance — it is required to record each one with Excel's value and the engine's — and classify the mismatches: a systematic last-bit difference in one accumulation order is a different finding from a divergent algorithm. Encode the rule in §6 rule 1 and, if it is the same rule, resolve OPEN-2 with it in the same change (FS-00 §15 rule 3) |
| OPEN-10 | **Whether a cached ERROR value is a legitimate input to an evaluated expression.** §2.7 (a) says a formula cell contributes its cached value and a cell with none contributes Blank; it does not say what an `e`-typed cell contributes. Two readings, and the `#GETTING_DATA` class is what separates them: read as a value, `#N/A` flows into the expression and the engine returns an error result, which is ordinary and is what a live sheet shows; read as an absent input, the rule is refused. `#GETTING_DATA` is the hard case because it is not a *result* at all but a placeholder Excel writes while an external query is outstanding — the cell has no settled value, and §2.1 already decodes it as an error literal for rendering, where being faithful means printing exactly what was saved. Feeding it to an expression is a different act from printing it. **Documented fallback, implemented: every cached error, `#GETTING_DATA` included, is passed to the engine as an error value**, because that is what §2.1 decoded and what the cell renders, and because refusing the rule would be this document inventing an input class §2.1 does not have. What the rule then *does* with an error result is FS-04's, and today only half of that is written: §5.1 states "Error in cell: never matches" for the `cellIs` branch, while FS-04 states no evaluation semantics for `expression` rules at all — §5's disposition line makes them M4 (`unsupported` + W2502 at M1) — so the sentence that settles it for this branch has to be carried by whatever section FS-04 eventually gives the type (the phase-1d sibling, RE-1174, is the first opportunity). | Author a workbook whose CF expression reads a cell holding each of the FS-01 §4.3 literals in turn, plus one `#GETTING_DATA` written by a real external query, and record what Excel paints for each; the probe belongs with phase 3a's fixtures (RE-1178) since it is the same authoring session and the same COM driver. Encode the answer in §2.7 (a), and — if the two readings differ for `expression` rules — in FS-04's own `expression` subsection in the same change, which means this row cannot close before RE-1174 has written that subsection |
| OPEN-11 | **Report cadence for one unresolvable defined name read by several rules.** §2.7 (c) row 6 refuses every rule that reads an unresolvable name, and FS-04's cadence is one entry per rule that did not run — so a workbook with one broken name and eight rules reading it produces eight entries naming the same name. The alternative is one entry for the name plus eight silent refusals, which reads better and reports less: a consumer diffing two reports would see the eight rules stop being mentioned. Neither is obviously right, and the choice is a reporting-cadence question spanning two modules rather than a question about Excel. **Documented fallback, implemented: FS-04's cadence, unchanged — one entry per refused rule, each naming the name as its cause.** It is the conservative reading (nothing is under-reported), it needs no new rule, and it keeps "a rule did not run" reported wherever a rule did not run, which is what FS-09 §1 asks of every deviation. | Not a rig question. Decide it with the first real report that carries the shape — phase 3f's template acceptance (RE-1186) is where a human first reads one — and if the duplication is judged noise, state the de-duplication in FS-09 §6 where the report is assembled rather than in either owning module, so one rule covers every code with the same shape. Resolve this row and FS-04's cadence sentence together (FS-00 §15 rule 3) |
| OPEN-12 | **Whether a re-anchoring that leaves the sheet can be made to wrap in the formatting scope.** The *rule* is not in doubt: FS-04 §5.1 states the wrap — `row' = ((row−1+Δr) mod 1048576) + 1`, `col' = ((col−1+Δc) mod 16384) + 1`, mod result non-negative — and §2.7 (b) adopts §5.1 whole. What is in doubt is whether the chosen engine can be driven to apply it, because an engine re-anchoring for its own purposes answers `#REF!` for the same shift. The shape is reachable rather than theoretical: a multi-range `sqref` whose first range is not its top-left one gives a negative Δ at the cells of the later range — `sqref="D5:E6 A1:B2"` evaluated at `A1` is Δ = (−4, −3), and a relative operand `C4` lands at row 0, column 0 — which is the case §5.1's "mod result non-negative" exists for. **Documented fallback, and what phase 2 builds until the spike reports: the shim applies §5.1's wrap; in a build whose shim cannot, the rule is refused by §2.7 (c) row 9** with `OutOfSheetReanchor` as the cause, decided by Rendlio from `PreparedExpression.RelativeExtent` and the `sqref`. Refusing costs one rule's formatting and reports it; painting under the engine's `#REF!` reading costs the same rule's fidelity and reports nothing, which is the asymmetry FS-00 §15 rule 2 settles on. | Two measurements, both phase 1a's (RE-1172) and neither needing Excel: evaluate a prepared expression at an origin whose relative reference goes out of bounds in each candidate engine and record whether it wraps, errors or refuses; then measure what forcing the wrap costs — whether the shim can pre-wrap the parsed reference set through the engine's own API, or has to re-prepare per Δ band. What **Excel** paints for an `expression` rule in this shape is a separate probe and belongs with phase 3a's authoring session (RE-1178), which is already at a COM driver: author the `sqref="D5:E6 A1:B2"` case with a relative operand at the sheet edge and record the result. Encode the outcome in §2.7 (b); if Excel turns out to disagree with §5.1's wrap for `expression` rules, that is FS-04's rule to change and not this module's to restate |
| OPEN-13 | **`formulas.closureSize` — the schema permits an omission the emitter never produces.** Three surfaces, and until this change they gave three answers. `CompatibilityReportSerializer.WriteFormulas` always writes the key, the number or `WriteNull`, and `SchemaConformanceTests.A_minimal_report_conforms` pins `"closureSize": null` for a report in off mode; FS-09 §2's example shows `null` beside `recalcMode: "off"`; §2.6 said the key was **omitted** in off mode, which was true of none of them and is corrected in this change to `null`. What remains is the schema: `formulas.required` names `cellsTotal`, `cachedMissing` and `recalcMode` only, so a report omitting `closureSize` validates even though nothing in this tree emits one. **Not closed here, and the reason is the version rather than the effort:** adding the key to `required` is a *narrowing* — a document that conforms today would stop conforming — and FS-09 §1's semver rule makes that a major, where this change is the minor that adds `expressionEvaluator`. **Documented state until it is closed: the key is always present because the serializer writes it, not because the schema demands it.** No document may cite it as a schema-level guarantee of presence; §2.7 (h) rule 2 states `expressionEvaluator`'s required-with-null shape on its own terms for exactly this reason, having cited the precedent once and had it come back false. | Not an Excel question and not a measurement — two normative surfaces disagree about one key. Decide it with the next major of `compat-report`, where narrowing is free: either add `closureSize` to `formulas.required`, or state in FS-09 §2 that the key is optional and have `WriteFormulas` omit it in off mode rather than write `null`. Whichever is taken, move the schema, FS-09 §2 and §2.6 in the same change (FS-00 §15 rule 3) and delete this row |

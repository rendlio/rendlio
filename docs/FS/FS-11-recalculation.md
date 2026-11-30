# FS-11 — Recalculation

**Purpose.** This module specifies how Rendlio Sheets produces cell values for rendering: the default cached-value mode (`--recalculate=off`, M1) and the gated all-or-nothing recalculation mode (`--recalculate=strict-v1`, M4). Rendlio Sheets never implements its own formula engine (permanent URS exclusion); strict-v1 is an adapter over an external permissive-licence engine — Formualizer (primary candidate) or IronCalc (fallback), both MIT/Apache-2.0 Rust — consumed as native libraries behind a C ABI.

## Scope

| Milestone | In scope | Out of scope |
|---|---|---|
| M1 | `--recalculate=off` (default and only mode): cached-value decoding, empty rendering for formula cells with no cached result (W6001), staleness detection (W6002), detection-only lexical scan for volatile/external functions, `formulas` block of the compat report | Any formula evaluation |
| M4 | `--recalculate=strict-v1`, released only if the 10-day sub-gate passes: `IRecalcEngine` adapter, print-closure dependency analysis, supported-profile preflight, all-or-nothing evaluation with frozen clock/timezone/RNG | Partial recalculation; mixing fresh and cached values (banned in all modes, forever) |
| M5–M6 | Supported Profile v1.x growth: additional functions added only after per-function certification against the Excel oracle | — |
| OUT (permanent) | An engine-authored formula engine; external data refresh; evaluation of external references; iterative calculation and circular references; evaluation of excluded-by-design volatile functions; dynamic-array recalculation in profile v1 (profile v2 candidate) | — |

## 1. Design constraints

1. **No own engine.** All parsing and evaluation of formula semantics in strict-v1 is delegated to the external engine. Rendlio code may tokenise formula text for *detection* only (§2.4); it never computes a formula result.
2. **All-or-nothing.** If any cell in the print closure cannot be recalculated within the published Supported Profile, recalculation is refused for the whole workbook (exit 2). Fresh and cached values are never mixed in one output.
3. **Determinism.** Strict-v1 evaluates with a frozen clock, timezone and RNG seed regardless of the `--deterministic` flag (§3.5). Off mode is trivially deterministic (values come from the file).
4. **Honest reporting.** Every refusal lists the offending functions/features and their locations in the compat report. Rendering an empty cell for a missing cached value is always reported (never silent).
5. **Licensing.** Engine candidates and the shim crate must satisfy the dependency licence policy (MIT/Apache-2.0/BSD/OFL, plus `CC0-1.0` for public-domain dedications and `Unicode-3.0` for Unicode Character Database data — FS-00 §5). Both candidates qualify on licence, and **`docs/adr/019-external-formula-engine-formatting-evaluation.md` chose Formualizer** (on capability, not licence — §5.1). The chosen tree is 103 crates across the four release RIDs with **zero** outside the allow-list, and that count holds only with four cargo features disabled by name: ADR-019 §The transitive crate tree records every crate, its declared SPDX expression and the branch Rendlio relies on, and §The pin records the tag, the commit and which half of the upstream's `MIT OR Apache-2.0` is elected. This is not prose a reviewer has to re-check: the crate tree is attested in `spec/dependency-policy.json`'s `nativeComponents` register and `tools/licence-gate` fails the build on a crate the committed `Cargo.lock` resolves and the register does not attest — and on a `Cargo.lock` no entry names at all, anywhere in the tree bar the spike probes' scratch under the unpublished discovery notes (ADR-019 decision 7), which is how the shim's first commit is held to the attestation (FS-12 §15.6, `tools/licence-gate/README.md` §11).

## 2. Mode `--recalculate=off` (M1, default)

Off mode renders the values Excel last saved into the file. Rendlio does not evaluate anything.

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

1. Excluded-by-design volatile/environment functions (the §3.4 list): each match records an occurrence of `F-REC-volatile` with status `skipped` (the value is faithfully cached — no fidelity gap; only evaluation is skipped) and detail "volatile function; cached value as saved". The cached value is still rendered normally.
2. External references: workbook-level detection is primary — presence of `externalReferences` in `xl/workbook.xml` and `xl/externalLinks/externalLinkN.xml` parts records `F-REC-external-ref` occurrences (objectId = external link part name), status `skipped` (value faithfully cached; refresh is what is skipped), detail "cached value as saved; external data is never refreshed". The lexer additionally flags `[n]` bracket tokens in formula text so per-cell locations can be reported.

The scan is bounded by the single-string length cap (FS-12) per `f` element and adds O(total formula characters) work.

### 2.5 Array formula classification

1. `f/@t="array"` with a `@cm` attribute on the owning `c` element that resolves through `xl/metadata.xml` to a `futureMetadata` block named `XLDAPR` — **dynamic array formula**. Record `F-REC-dynamic-array-cached`. Every cell in the spill range carries its own cached `v` in the file; each renders from cache per §2.1.
2. `f/@t="array"` without such metadata — **legacy CSE array formula**. Record `F-REC-cse-array-cached`. The anchor cell holds the formula for the `@ref` range; every cell in `@ref` renders its own cached `v` per §2.1.
3. In both cases a member cell missing its cached `v` follows §2.2.

### 2.6 Compat report feed

Off mode fills the report's `formulas` object as: `{ cellsTotal: <count §2.1>, cachedMissing: <count §2.2>, recalcMode: "off" }`. `closureSize` is omitted in off mode.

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
| Clock | `NOW`, `TODAY` | Result depends on wall clock; strict-v1 freezes the clock, so evaluating them would silently disagree with any live Excel session |
| RNG | `RAND`, `RANDBETWEEN`, `RANDARRAY` | Non-deterministic by intent |
| Environment | `INFO`, `CELL` (all info_type arguments) | Result depends on host machine/application state |
| Dynamic reference | `INDIRECT`, `OFFSET` | Defeat static dependency-closure analysis (references are only known at evaluation time) |
| External data | `RTD`, `WEBSERVICE` | Require live data sources; Rendlio never performs network or external refresh |
| Pivot/cube | `GETPIVOTDATA`, `CUBEVALUE`, `CUBEMEMBER`, `CUBEMEMBERPROPERTY`, `CUBERANKEDMEMBER`, `CUBESET`, `CUBESETCOUNT`, `CUBEKPIMEMBER` | Depend on pivot caches / OLAP connections Rendlio does not evaluate |

Any of these appearing in the closure is a profile violation (W6100 path, exit 2). Appearing *outside* the closure is irrelevant to strict-v1 (fixture `REC-strict-outside-print` asserts this) but is still detected and reported per §2.4.

### 3.5 Evaluation determinism

`EvaluateClosure` is always called with frozen parameters, independent of `--deterministic`:

- `FrozenNow` = 2000-01-01T00:00:00Z (matches the deterministic-mode PDF timestamp);
- `TimeZoneId` = `"UTC"`;
- `RandSeed` = 0;
- culture-invariant evaluation semantics.

Because the §3.4 list is excluded, these parameters are defence-in-depth: no profile-v1 function can observe them. Two runs over identical input bytes and options must produce bit-identical values.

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
}

public sealed record EngineInfo(string Name, string Version, int AbiVersion);
public sealed record EvalOptions(DateTimeOffset FrozenNow, string TimeZoneId, int RandSeed,
                                 int MaxEvalMs, long MaxEvalCells);
public sealed record CellRef(int SheetIndex, int Row, int Col);       // zero-based
public sealed record DependencyRef(int SheetIndex, int Row1, int Col1, int Row2, int Col2,
                                   bool IsExternal, string? DefinedName);
public sealed record ParsedFormula(IReadOnlyList<string> Functions, bool HasExternalRef,
                                   bool IsArrayFormula, bool HasStructuredRef, object EngineAst);
public sealed record EvaluationResult(IReadOnlyDictionary<CellRef, EngineValue> Values);
public sealed record EngineValue(EngineValueKind Kind, double Number, string? Text,
                                 bool Boolean, CellErrorKind Error);
public enum EngineValueKind { Empty, Number, Text, Boolean, Error }
```

Rules: `SupportedFunctions()` is the runtime source of truth and CI asserts it is a superset of `spec/recalc-profile-v1.yaml` (the YAML is the *published* promise; the engine may support more, Rendlio still refuses anything outside the YAML). All adapter calls honour `CancellationToken` and the FS-12 resource governor checkpoints between batches.

## 5. Native engine integration

1. **Shim crate.** A thin Rust crate `rendlio-recalc-shim`, authored by Rendlio, wraps the chosen engine and exports a stable C ABI. Swapping engines is a shim rebuild; C# code does not change. **The engine is Formualizer, pinned at `v0.9.3`** — `docs/adr/019-external-formula-engine-formatting-evaluation.md`, which measured both candidates and chose on capability: IronCalc's only public evaluation route writes the expression into a cell and recalculates the whole model, which is the fresh/stale mixing §1 constraint 2 bans in every mode, forever. **IronCalc is not the fallback for the conditional-formatting scope** — it is disqualified on evidence, not deferred; ADR-002's naming of it as the fallback stands for the M4 `--recalculate=strict-v1` programme, which ADR-019 does not touch. The shim additionally owns four things the engine does not do, or does differently from this FS: §5.1 re-anchoring as an AST walk (FS-04 §5.1's wrap, which the engine's own offset path answers with `#REF!`), all three of §3.2's structural limits, the `Int`→`f64` normalisation §4's `EngineValue` needs, and pre-evaluating a formula-valued defined name once against the frozen clock.
2. **C ABI sketch** (wire format resolved — OPEN-1: a columnar buffer, ADR-019 decision 5):

```c
int32_t rendlio_recalc_v1_create(const uint8_t* opts, size_t len, void** out_engine);
int32_t rendlio_recalc_v1_supported_functions(void* engine, RBuf* out);
int32_t rendlio_recalc_v1_load_workbook(void* engine, const uint8_t* blob, size_t len, void** out_wb);
int32_t rendlio_recalc_v1_parse(void* wb, const uint8_t* req, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_dependencies(void* wb, const uint8_t* req, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_evaluate(void* wb, const uint8_t* closure, size_t len, RBuf* out);
int32_t rendlio_recalc_v1_last_error(void* engine, RBuf* out);
void    rendlio_recalc_v1_free(RBuf*);
void    rendlio_recalc_v1_destroy_wb(void* wb);
void    rendlio_recalc_v1_destroy(void* engine);
```

Return 0 = success; nonzero = fault (maps to §3.7 exit 5). All buffers are engine-allocated and freed via `rendlio_recalc_v1_free`.
3. **Packaging.** Native libraries are built by Rendlio CI from a pinned upstream tag with a checked-in `Cargo.lock` (supply-chain rules in FS-12 §15) and shipped in `runtimes/<rid>/native/` for win-x64, linux-x64, linux-arm64, osx-x64, osx-arm64 inside the `Rendlio` package family. `Rendlio.Recalc` is the only project permitted to P/Invoke the shim.
4. **Isolation.** The engine receives only the workbook model data (cell values, formulas, names); it has no file-system, clock, RNG, or network access paths — the shim compiles the engines with any such features disabled. **Measured for the chosen engine rather than assumed**, in ADR-019 §Isolation: the `system-clock` feature is off so the injected `DeterministicMode` is the only clock there is; `rand` is taken with `small_rng` only and `getrandom` is not reachable from it, so `RAND()`, `RANDBETWEEN()` and `RANDARRAY()` return the same values on every call and on every RID; no network crate is in the linked tree; and the one filesystem path in a linked crate is reachable only from a topology strategy whose mode defaults to off, with zero files created over a whole probe run. One residual is named there rather than waved at — `formualizer-workbook` links `tempfile` outside any feature gate, unreachable from every path the shim calls — and the remedy, dropping that crate for `formualizer-eval`'s resolver traits, is carried as ADR-019's `OPEN-B`.

## 6. Supported Profile document

`spec/recalc-profile-v1.yaml` is the published, versioned promise of what strict-v1 evaluates. Format:

```yaml
schema: rendlio-recalc-profile/v1
profileVersion: "1.0"
engine: formualizer
engineVersion: "<pinned semver>"
functions:
  - name: SUM
    argForms: ["number|range, ... (1..255)"]
    notes: ""
  - name: IF
    argForms: ["logical, any, any?"]
    notes: ""
  - name: VLOOKUP
    argForms: ["any, range, number, logical?"]
    notes: "approximate-match parity certified by fixture REC-vlookup-approx"
excludedByDesign:
  clock: [NOW, TODAY]
  rng: [RAND, RANDBETWEEN, RANDARRAY]
  environment: [INFO, CELL]
  dynamicReference: [INDIRECT, OFFSET]
  externalData: [RTD, WEBSERVICE]
  pivotCube: [GETPIVOTDATA, CUBEVALUE, CUBEMEMBER, CUBEMEMBERPROPERTY,
              CUBERANKEDMEMBER, CUBESET, CUBESETCOUNT, CUBEKPIMEMBER]
structuralExclusions: [external-references, iterative-calculation, circular-references,
                       dynamic-arrays, cse-arrays]
```

Rules: a function enters `functions` only with at least one certification fixture proving value parity against the Excel oracle; the file is published on rendlio.com next to the fidelity scoreboard; profile versions only ever add (1.0 → 1.1); removals would be a new major profile.

## 7. Sub-gate protocol (summary; normative source is the URS)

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
| W6107 | error | "Recalculation engine unavailable: {detail}" | Native library load/init failure (exit 5) |
| W6108 | error | "Recalculation closure exceeds limit ({n} > {max} cells)" | Closure cap breach (exit 4) |
| W6109 | error | "Formula at {location} exceeds structural limits (length ≤ 8192, depth ≤ 64, args ≤ 255)" | Strict-v1 parse-time structural cap (exit 3) |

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
| REC-volatile-detect | `NOW()`/`RAND()` with cached values, off mode | F-REC-volatile occurrences; values still rendered from cache; exit ≤ 1 |
| REC-strict-basic | Strict-v1 over SUM/IF chain whose cached values are deliberately wrong | Rendered values equal engine results, differ from cache (proves no cache leakage); W6106; `recalcMode="strict-v1"`, `closureSize` set |
| REC-strict-refuse-function | One out-of-profile function inside closure | Exit 2; W6100 names it with location; no output file |
| REC-strict-refuse-external | `[1]Sheet1!A1` in closure | Exit 2; W6101 |
| REC-strict-refuse-volatile | `NOW()` in closure | Exit 2; W6100 (excluded-by-design) |
| REC-strict-refuse-circular | A1→B1→A1 cycle | Exit 2; W6102 |
| REC-strict-refuse-array | CSE array in closure | Exit 2; W6103 |
| REC-strict-cf-closure | CF expression pulling an off-page dependency chain | Dependency cells in closure; CF colours computed from fresh values |
| REC-strict-chart-closure | Chart series referencing formula cells | Series data equals engine results, ignoring `c:numCache` |
| REC-strict-outside-print | Out-of-profile function on a sheet excluded from print area | Strict-v1 succeeds (exit ≤ 1); function still detected per §2.4 |
| REC-strict-closure-cap | Closure larger than a test-lowered `RENDLIO_MAX_RECALC_CELLS` | Exit 4; W6108; no output file |

## Traceability

URS identifiers follow the signed URS numbering; the exact ID binding is verified in OPEN-6.

| URS ref | Requirement (abbreviated) | Covered by |
|---|---|---|
| URS-REC-01 | Cached-value rendering is the default; no own formula engine, ever | §1, §2 |
| URS-REC-02 | Optional recalculation via an embedded permissive engine, strict all-or-nothing mode (M4) | §3 |
| URS-REC-03 | Recalculation ships only through the 10-day sub-gate | §7 |
| URS-REC-04 | Honest compat reporting of missing/stale/unsupported formula content | §2.2–2.4, §3.3, warning table |
| URS-DET-01 | Deterministic output mode | §3.5 |
| URS-LIC-02 | Dependency licence policy (MIT/Apache-2.0/BSD/OFL, plus CC0-1.0 for public-domain dedications) | §1.5, §5 |

## Open decisions

| # | Decision | Discovery task |
|---|---|---|
| ~~OPEN-1~~ **RESOLVED** (RE-1172 measured, RE-1175 accepted) | ~~C ABI wire format for bulk data (UTF-8 JSON vs FlatBuffers columnar buffers)~~ **The columnar buffer**, recorded in `docs/adr/019-external-formula-engine-formatting-evaluation.md` decision 5. Three planes — a kind byte, an `f64` little-endian word, a pooled UTF-8 string plane with `u32` offsets — plus a sparse address plane. Measured on this scope's own payload rather than an abstract one, a 200,000-cell values snapshot of a 500 × 400 used range: **2,755,507 bytes against UTF-8 JSON's 3,893,657** (1.41× smaller) and a **9–17 ms round trip against 623–742 ms** (36–82× faster, ~2,100× on the read alone, because a number is read in place and a string is a slice of the pool while JSON's cost is `serde_json` building a `Value` tree). The format is implemented and exercised end-to-end through the C ABI by the prototype beside the memo, so the numbers are the format that ran. **FlatBuffers was deliberately not measured**: it would add a dependency and a schema compiler to answer a question a 200-line hand-rolled codec already answers, and the numbers above are the argument for not adding it. This item is the shim's own marshalling, outside the engine and byte-identical whichever engine is behind it, which is why it was measured once rather than once per candidate. | Done — §5.2's sketch carries the resolution, the codec is `RE-1153-shim-prototype/src/wire.rs` and the measurement is the memo's item 9. What remains is not this row's: the entry point the format is carried over is ADR-019's `OPEN-E`, closed there in favour of an eighth `rendlio_recalc_v1_evaluate_formatting` signature. |
| OPEN-2 | Numeric comparison tolerance for the sub-gate oracle | Build fixture summing 10,000 × 0.1 plus long division chains in Excel; capture Excel's stored binary doubles; compare engine bit patterns; encode exact/ULP/relative rule |
| OPEN-3 | Structured table references (`Table1[Col]`) in profile v1 | Verify Formualizer parse+dependency support with a table fixture; if solid, add to profile v1.0 with certification fixture, else document as W6100 refusal |
| OPEN-4 | Legacy CSE arrays as a profile v1.1 candidate | Build 5 CSE fixtures in Excel across SUM/INDEX/MMULT patterns; run engine parity; decide include/exclude |
| OPEN-5 | Sheet-scoped defined-name shadowing edge cases | Build fixture with identical workbook- and sheet-scoped names referenced from both scopes in Excel; observe resolution; encode in §3.2 step 3 |
| OPEN-6 | Binding of the traceability table to final URS requirement IDs | Cross-check against the signed URS index; update table |
| OPEN-7 | **Which workbook identifier `calcChain/c/@i` names.** §2.3 calls it "the inherited/explicit `@i` sheet id" and ECMA-376 Part 1 §18.6.2 calls it "the index of the sheet with which the cell is associated" — which reads equally as `sheet/@sheetId` and as a position in the `sheets` list, and the two coincide in most files Excel writes. Implemented: matched against **`sheet/@sheetId`**, the reading §2.3's own wording supports; the model member it needs is FS-01 **OPEN-31**. A wrong reading here can only add or drop the informational W6002 — no rendering and no feature status move with it (§2.3) — so the blast radius is one warning, and since RE-1148 gave FS-09 §4 a floor at `warn` it is one warning and no exit code: an `info` entry does not reach the verdict, so a workbook with no other deviation exits 0 either way. The blast radius is therefore what a consumer reads, not what a script branches on. See **OPEN-8**. | Scan the acquisition corpus for workbooks whose `sheet/@sheetId` values differ from their `sheets` positions (a workbook with a deleted and re-added sheet is the common shape) and compare each one's `calcChain/c/@i` against both readings; encode the winner in §2.3. Pinned by `spec/fixtures/REC/stale-calcchain`, whose sheet deliberately declares `sheetId="7"` at position 0 so the two readings disagree. |
| OPEN-8 | ~~**§2.3 and FS-09 §4 state different exit codes for the same run.**~~ **Resolved** (2026-10-08, FS-11 and FS-09 owners; not an Excel-behaviour question — two normative documents disagreed): **FS-09 §4's ladder wins, and §2.3 now states its consequence rather than an exemption from it.** §2.3 read "W6002 is informational only; it does not change rendering, statuses, or the exit code"; FS-09 §4 reads "elif any warning OR any approximated → warnings / 1" with no severity carve-out. Five reasons decided it. **(1) Ownership.** FS-09 §4 is titled "Result status & exit-code derivation (normative)" and both restatements of the exit set — FS-00 §8 and FS-10 §4 — cite it rather than qualify it; §2.3's sentence was a per-code restatement, which is the drift FS-01 OPEN-36 was filed for. **(2) §2.3 was the outlier among three surfaces, not one of two.** FS-01 §7's exit mapping ("Otherwise warnings present → exit 1, clean → exit 0") and FS-10 §4's exit-1 row ("report has warnings/approximated") both gate on presence with no mention of severity. **(3) The severity-filtered ladder was not available for free.** W6002 is not the only `info` code with a landed emitter — W1013, W1025, W1027, W1029, W2003, W2004, W2009 and FS-02's W2104/W2107/W2108/W2110 all reach `ReportBuilder` — and two suites that predate this adjudication already pin info-only → exit 1 for codes that are not W6002: three rows of `DetectOnlyPartsTests.Each_row_of_the_part_table_warns_and_records_its_status` (`comments`, `threadedComment`, `vmlDrawing`: `Info` + `skipped`), and — cleanest of all — `DetectOnlyContentTests.Sheet_protection_is_an_info_warning_and_no_occurrence`, where W1027 is the report's *only* content, no feature occurrence beside it, and the exit code is 1. FS-01 §7's status policy ("never escalate the exit code beyond 1") and its `PARSE/detect-only-parts` fixture's explicit **exit 1** say the same in prose. This was measured rather than argued: mutating `ReportBuilder`'s `_warnings.Count > 0` to skip `info` reddens all of them. **(4) What exit 0 means.** FS-10 §4 defines 0 as "No warnings" — literally, not "no warnings worth acting on". Severity is a *presentation* key (FS-09 §6 sorts by it, FS-10 §6 prints by it); a consumer who wants to ignore `info` reads the warnings array, which is why the ladder asks whether a deviation was recorded at all. **(5) §2.2, one paragraph up, already had the right phrasing.** "This condition alone never raises the exit code above 1 (rendered-with-warnings)" — the same module, the same page, stating the ladder as a bound rather than as an exemption. That §2.3 then wrote "does not change … the exit code" reads as a slip in wording, not as a product decision that info-severity never gates — the reading an internal review reached independently, whose suggested restatement is what this row carries out. No engine code changed: `ReportBuilder` passes `_warnings.Count > 0` and always did, which is why this was filed as a document conflict and not as a defect. **Re-read 2026-11-27 (RE-1148), and the adjudication stands where it was aimed.** What this row settled was *ownership* — FS-09 §4 is the one status-and-exit-code statement and no module exempts its own code from it — and that is untouched. What has moved is §4's content: it now carries a **floor**, stated once for every code in every module, under which an `info` entry does not reach the verdict. So W6002-only runs exit 0, by the ladder rather than by the exemption this row refused, and §2.3 says so in those terms. Reason (3) above is the one that reads differently now: the two suites it cited as already pinning info-only → exit 1 (`DetectOnlyPartsTests`' three `info` part rows, `DetectOnlyContentTests.Sheet_protection_is_an_info_warning_and_no_occurrence`) were re-aimed to exit 0 in the same change, and the mutation it describes — skipping `info` in `ReportBuilder` — is now the implementation rather than the defect. Reason (4) moved with it: FS-10 §4's exit-0 row no longer reads "No warnings" literally. Reasons (1), (2) and (5) are unaffected, and (1) is why this is a re-read and not a reopening. | Done — §2.3 states the exit-0 consequence and points at FS-09 §4, FS-09 §4 states its floor in prose, the two REC fixture rows and both fixture READMEs say exit 0, and OPEN-7's blast-radius sentence is corrected twice over (a dropped W6002 moves neither rendering nor the exit code). Pinned by `Fs11ExitContractTests`, which reads §2.3 for the withdrawn claim, reads this row, and asserts the behaviour from both directions — the eight REC staleness inputs carry W6002 or not by §2.3's conditions, and exit 1 only where a `warn` accompanies it (`input-bad-sheet-id.xlsx`'s W2010), and a report holding one `info` warning and nothing else resolves to `success` / 0 (`ReportStatusLadderTests.An_info_warning_alone_is_exit_zero`) while one `warn` among any number of `info` entries is still 1 (`…An_info_warning_beside_a_blocking_one_does_not_lower_the_verdict`). This cell said `rendered-with-warnings` until the same 2026-11-27 re-read, which is precisely the drift OPEN-36 named: the description column above was re-read and dated while the disposition column went on quoting the verdict the ladder had just stopped giving, and cited as its evidence the class that had been re-aimed to assert the opposite. The gate refuses the *vocabulary* of an exit-code exemption in §2.3 rather than only the withdrawn sentence, for OPEN-36's reason: a faithful restatement today is a stale one after the next edit to FS-09 §4. |

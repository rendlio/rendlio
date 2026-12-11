# FS-09 — Compatibility Report

**Status:** normative contract. The report is the product's honesty organ (URS ENG-10..13), the playground's hook (PLAY-02), the support deflector (SUP-03), and the recalc-demand instrument (ENG-50). Its schema is a public, versioned API.
**Traceability:** URS ENG-10, ENG-11, ENG-12, ENG-13, PLAY-02, SUP-03, MKT-30.

## 1. Purpose

Every conversion (and every `diagnose`) emits one JSON report answering: *what was in this workbook, what did Rendlio Sheets do with each thing, and what should the user check?* The rule it enforces engine-wide: **nothing is ever silently approximated** — every deviation from faithful rendering is a report entry with a location.

## 2. Schema

Published at `https://rendlio.com/schemas/compat-report/v1.json`; the machine schema lives in-repo at `schemas/compat-report.v1.schema.json` and is the single source of truth (docs page is generated from it). `schemaVersion` is semver: additive optional fields bump minor; anything else bumps major (new $id URL). v1.0 frozen at M1; **v1.1** adds `sheets[].hidden` and `sheets[].output` (RE-1152) and is the first exercise of that rule — both are additive and optional, so a v1.0 consumer reading a v1.1 report loses nothing it knew about.

Top-level shape (all fields required unless marked `?`):

```jsonc
{
  "schemaVersion": "1.1",                  // 1.2 in a report carrying expressionEvaluator (3)
  "engine": { "name": "Rendlio Sheets", "version": "0.3.1", "releaseDate": "2026-10-01" },
  "input":  { "sha256": "…64 hex…", "sizeBytes": 183422, "fileName": "invoice.xlsx" }, // fileName? omitted for stdin
  "options": { /* canonicalized effective options — exact echo of FS-10 flag values incl. defaults */ },
  "mode": "convert",                       // "convert" | "diagnose"
  "result": {
    "status": "warnings",                  // success | warnings | unsupported-content | invalid-input | resource-limit | error
    "exitCode": 1
  },
  "pages": { "count": 7 },                 // 0 for diagnose / failures
  "sheets": [
    { "name": "Summary", "index": 0, "printed": true,  "hidden": false, "output": "book-00-Summary.pdf", "pages": 4 },  // pages? — absent when the run did not paginate
    { "name": "Data",    "index": 1, "printed": false, "hidden": true,  "output": null, "pages": 0 }   // outside print area / hidden
  ],
  "features": [
    {
      "id": "F-CHT-stacked",
      "status": "unsupported",             // rendered | approximated | unsupported | skipped
      "count": 2,
      "locations": [ { "sheet": "Summary", "objectId": "chart2" } ],   // ≤20, then truncated:true
      "locationsTruncated": false,
      "detail": "Stacked bar charts are not yet rendered (planned post-GA)."
    }
  ],
  "fonts": {
    "substitutions": [
      { "requested": "Calibri", "used": "Carlito", "reason": "metric-substitute" },
      { "requested": "Aptos Narrow", "used": "Carlito", "reason": "missing-default" }
    ],
    "missing": [ "Aptos Narrow" ]
  },
  "formulas": {
    "cellsTotal": 1420,
    "cachedMissing": 12,
    "recalcMode": "off",                   // off | strict-v1
    "closureSize": null,                   // integer when strict-v1 evaluated/refused
    "expressionEvaluator": {               // optional — present only when FS-11 §2.7 asked the engine for something
      "name": "<engine name>",             // the wrapped engine, not the shim (FS-11 §4 EngineInfo.Name)
      "version": "<engine semver>",        // EngineInfo.Version — part of the build; null with name (4)
      "prepared": 14,                      // rules the engine was asked to prepare (FS-11 §2.7 (f))
      "evaluated": 9,                      // rules evaluated at every cell they cover — not "painted" (5)
      "partial": 1,                        // rules the CF evaluation budget cut mid-sheet (5)
      "refused": 3,                        // rules FS-11 §2.7 refused — a closed list (5)
      "skipped": 1                         // rules the budget cut before any cell of theirs was evaluated (5)
    }
  },
  "warnings": [
    {
      "code": "W5001",
      "severity": "warn",                  // info | warn | error
      "message": "Default font 'Aptos Narrow' is not available; substituted 'Carlito'. Column widths and line breaks may shift.",
      "location": { "sheet": null, "ref": null, "objectId": null }   // location? — any subset
    }
  ],
  "timings": { "parseMs": 41, "layoutMs": 118, "renderMs": 96, "totalMs": 262 }
}
```

`sheets[]` carries one row per sheet the run **considered**, in workbook order, and three facts about each. `printed` is whether it contributed at least one page. `hidden` is whether the workbook hides it — `@state` of `hidden` or `veryHidden`, which the schema does not distinguish because nothing downstream of FS-10 §2 does. It is stated for every sheet and not only for the hidden ones, because the field exists to make FS-10 §2's ruling observable: a `--sheets` selection prints a sheet it names whatever its `@state`, so a row with `hidden: true` **and** `printed: true` is the shape a reader has to be able to see, and a field present only when true would read as a missing one. `output` names the document this sheet's pages were written as, **relative to the `-o` destination** and never as a path — a report is diffable between two runs into different directories, and FS-10 §7.1 class 1's reason for keeping the output out of the options echo reaches the report's payload for the same distance. It is `null` for every run that writes one document for the whole workbook, because the one document is not a per-sheet fact and `-o` already names it; it is `null` under `--format png` as well, whose files are named per *page* by FS-07 §10.4 rather than per sheet. So it is non-null exactly under `--split-sheets` with a PDF-family format, which is the mode it was added for.

Location object: `{ "sheet": string?, "ref": string?, "objectId": string? }` — `ref` is an A1 cell or range (`"B7"`, `"A1:C30"`); `objectId` is the drawing/chart part-relative id. At least one field non-null.

**Amended 2026-11-27 (RE-1145): `sheets[].pages`, and why the bump is a minor one.** The section
above already states the rule this move is made under — "additive optional fields bump minor;
anything else bumps major (new `$id` URL)" — so `schemaVersion` reads `1.1`, the `$id` is unchanged,
and a document this engine writes still validates against the same published schema. The field is
**optional**: it carries how many pages the sheet contributed, and a run that never paginated has no
such number. `rendlio sheets diagnose` is exactly that run — this section gives it `pages.count: 0`
for the same reason — so a diagnose report omits the member rather than writing `0`, which would
state that the sheet printed nothing, a measurement no diagnose makes. Where the member IS present,
`0` and `printed: false` mean the one thing and move together (FS-03 §13), and the members present
over the printed sheets sum to `pages.count`.

It is a **count and not a range** because the only reader that has been asked for is FS-13 §3 step
3's per-sheet comparison against the Excel oracle, whose other side is
`Worksheet.PageSetup.Pages.Count` — a count. A first/last pair here would be a field with nothing to
compare against, and the sum it feeds is a count as well.

**What the freeze sentence above ("v1.0 frozen at M1") does and does not forbid.** It fixes the
*shape* against removal and re-meaning, not against the minor bump the sentence before it provides
for; a freeze that also forbade additive optional fields would make that sentence unreachable. What
is unchanged here is every existing member, every `required` list, and the `$id`.

**`formulas.expressionEvaluator` is an additive optional field under the semver rule above, and rule 3 below names the minor it takes.** It carries the identity of the external engine that evaluated a run's conditional-formatting and defined-name expressions, plus that run's per-rule counts (FS-11 §2.7 (h), which states the decision and its argument). The example above uses placeholders for the two identity fields because the engine is not chosen yet — that is RE-1175's ADR, and this document must not read as having pre-empted it. Five consequences of the field being *optional* and of FS-11 §2.7 (g)'s unavailable-engine case, all normative:

1. **It is absent when the engine was never asked for anything** — a workbook with no expression formatting emits the `formulas` object it emits today, unchanged byte for byte. A consumer must therefore treat absence as "not applicable", never as "no engine".
2. **`recalcMode` stays `"off"` while it is present.** Nothing was recalculated; the enum keeps its two tokens, and a third would tell every existing consumer that a mode it does not know about ran.
3. **The emitted `schemaVersion` moves to `1.2` in the build that first emits the object, and not before.** Adding the field to this schema is the additive change; declaring the minor before anything can carry it is a version claim with no content, and because the field is optional a `1.1` report validates against the `1.2` schema unchanged. **`1.2` and not `1.1`:** `1.1` is the minor this engine already emits (`CompatibilityReport.SchemaVersion`), and a build emitting it today cannot carry this member — writing this member under `1.1` as well would leave one version string standing for two shapes, and a consumer keying on the minor could not tell which of them it holds. The number is stated as a literal because the build that first emits the object needs one; it is the first minor this section's ledger leaves free, so a change that spends `1.2` before that build lands moves this member to the next free minor and this rule with it. The `$id` is untouched — a new URL is for a major.
4. **`name` and `version` are `null` in exactly one case: no engine instance was ever created** (FS-11 §2.7 (g) case 1 — the library is missing, fails to load, or fails to initialise), where the object is still emitted because rules *did* need an engine. Both are `EngineInfo`'s, and `EngineInfo` is a property of the engine handle, so the nulls mark the absence of a **handle** and not the presence of a failure. An engine that loaded and then faulted has an identity and reports it — including the case where the fault leaves no workbook to evaluate against and every rule is refused (case 2), which is why a report may legitimately carry a name and a version beside `evaluated: 0`. The schema types both `["string", "null"]` and keeps them **required**, so the key is always present and its value carries the state. Null is never a stand-in for "the engine is unnamed" and no placeholder string is emitted in its place.
5. **`refused` is not defined as `prepared − evaluated`, and the dispositions are four rather than two.** Each count is its own. `prepared` is the rules the engine was asked to prepare — those for which `PrepareExpression` returned. The other four partition the rules that needed the engine, one bucket each, and all four are measured over **evaluation coverage** rather than over what was painted: `evaluated`, the rules the engine answered at **every** cell they cover; `partial`, the rules it answered at some of their cells and not the rest, reachable only where `RENDLIO_MAX_CF_EVALUATIONS` cuts a rule **mid-sheet** (FS-04 §8); `refused`, the rules FS-11 §2.7 **refused** — its nine preflight rows and its two engine-failure cases, a closed list and nothing else; `skipped`, the rules the same budget cut **before the engine was asked for any cell of theirs**, which FS-04 reports under W2512 with status `skipped` and which are never counted as refusals — a different code, a different status and a different word. **Evaluation and not paint, deliberately:** a CF rule formats a cell only where its expression is true, so a rule that highlights two cells in seven — or none at all — is `evaluated`, and whether a value made a rule match is FS-04's question and moves nothing here (FS-11 §2.7 (h) rule 3). `partial` and `skipped` are FS-04 §8's own pair and divide every budget-cut rule between them, so a budget cut is never also a refusal. So `evaluated + partial + refused + skipped` is the number of rules that needed the engine, exactly. The subtraction is a consequence that holds only where every rule reached `PrepareExpression`, and case 1 above is where it does not — no rule reaches that call, so nine expression rules report `prepared: 0, evaluated: 0, partial: 0, refused: 9, skipped: 0`. What a consumer may rely on everywhere is `evaluated + partial ≤ prepared` and the four-way identity above (FS-11 §2.7 (h) rule 3).

### 2.1 Family scope of this contract

The fields `schemaVersion`, `engine`, `input`, `options`, `mode`, `result`, `warnings`, `timings` form the **family envelope core**, shared by every future Rendlio engine's report. The sections `pages`, `sheets`, `features`, `fonts`, `formulas` are **grid-engine payload sections**, specific to this schema. A future engine publishes a **sibling schema** (e.g. `compat-report-words.v1`) reusing the envelope core with its own payload sections; `compat-report.v1` is never extended to carry another format. The `engine` field identifies the product and version emitting the report.

**Finding-code namespace:** ranges `W0xxx–W8xxx` are scoped to this engine. `W9xxx` (cross-cutting) codes are family-shared: their meanings may never be redefined per product. Future engines receive their own documented ranges in their own FS-09 equivalent.

FS-00 §8 allocates ranges within this space — its table is the current allocation, not the boundary of the reservation.

## 3. Status semantics (normative definitions)

| Status | Meaning | Example |
|---|---|---|
| `rendered` | Faithful per the FS rule for this feature | merged cell drawn as specified |
| `approximated` | Rendered, but a documented deviation applies — the `detail` says which | timePeriod CF evaluated at conversion date; pie explosion ignored |
| `unsupported` | Present in the file, not rendered; space it would occupy follows the FS rule for that feature (usually rendered empty) | stacked chart at M1 |
| `skipped` | Present but intentionally outside conversion semantics (not a fidelity gap) | VBA project (never executed), data validation rules |

Reporting rule: `rendered` entries are recorded only in `diagnose` mode (convert-mode reports list only deviations, keeping reports small); `approximated`/`unsupported`/`skipped` always appear in both modes.

**Which grade a construct earns is the owning module's call, made inside these definitions.** This
section defines the four statuses; it deliberately does not enumerate what counts as a *deviation*,
because that is a fact about the construct and is known only where the construct is specified —
FS-06 §3.1 rules that a metric-compatible font substitution changes the outlines and none of the
geometry and is therefore `rendered`, while the rows of the same table whose substitute carries
different advances stay `approximated`; FS-02 §16.3 rules that a machine-composed built-in format id pinned to one code
is `approximated`. Two limits hold whatever the module decides. The argument must be about what the
conversion produced and never about the verdict §4 derives — §4 says why, and a re-grade reached
from the exit code is the exemption it refuses under another name. And a deviation must be
*documented*: an `approximated` or `unsupported` entry whose `detail` says nothing has recorded that
something is wrong without recording what, which is the outcome FS-00 §3's no-silent-approximation
rule exists to prevent.

A `detail` is permitted on any status and §6 fixes what it must say — the rule that fired, not the
occurrence. On `approximated` and `unsupported` it is the statement of the deviation and is how the
paragraph above is met. On `rendered` it is optional, and it is read in `diagnose` mode alone, since
the convert-mode filter above drops the entry it hangs on. A module states one when a reader asking
what the run actually did is owed an answer that the absence of a deviation does not give — which
FS-06 §3.1 is: a substitution happened, it cost nothing, and both halves are worth reading.

## 4. Result status & exit-code derivation (normative)

```
if internal bug                          → error / 5
elif resource limit hit                  → resource-limit / 4   (outputs deleted)
elif input invalid (not xlsx, encrypted) → invalid-input / 3
elif any feature status == unsupported   → unsupported-content / 2
elif any warn/error warning
     OR any approximated                 → warnings / 1
else                                     → success / 0
```

**Severity enters this ladder once, as a floor.** An entry in the `warnings` array whose `severity` is `warn` or `error` reaches the second disjunct; an **`info` entry never does**. `info` is defined in §2 as "no fidelity impact", and a report carrying nothing but `info` entries is therefore a report of a faithful conversion — the run has facts worth printing (a font substituted with metric-compatible metrics, a built-in number format resolved to its canonical code, a `mc:AlternateContent` element whose fallback was taken) and no deviation to charge. Those facts stay in the array, stay sorted by §6 and stay printed by FS-10 §6; what they stop doing is deciding the verdict. FS-10 §4's exit-0 row reads "no `warn`/`error` warnings, nothing `approximated`/`unsupported`" and is the same sentence.

**The floor is a property of the ladder, not a permission slip.** It is stated here, once, and it applies to every code in every module identically — no module exempts *its own* code, and "this warning should not gate the exit" is never an argument about the ladder: it is an argument that the code's severity should be `info`, settled in the module's own warning table where the rest of the severities live. FS-11 **OPEN-8** asked for a per-code exemption and is still refused; what changed is that its W6002 now has the ordinary route open to it, and whether staleness detection is a fidelity impact is FS-11 §2.3's question to answer.

**Why this reverses the earlier reading.** The ladder was previously blind to severity and "any warning" was literal. Measured against real files, that made exit 0 unreachable rather than strict: every workbook with a date takes **W2112** (`info` — FS-02 §16.3, a machine-composed built-in format id pinned to its canonical code) and every workbook set in Calibri takes **W5002** (`info` — FS-06, the metric substitute), so the two codes between them held every ordinary spreadsheet at exit 1 permanently, and a consumer's "did this convert cleanly?" could only ever be answered `no`. A verdict that is always the same answers nothing. The floor restores the question.

`diagnose` mode uses the same ladder but never writes documents; exit 2 means "this file contains content Rendlio Sheets would not fully render".

## 5. Diagnose mode & privacy

`rendlio sheets diagnose` (ENG-12) produces the same schema with `mode:"diagnose"`, `pages.count:0`, and **must not include cell contents**: `detail` strings and `message` templates are static text + counts + locations, plus the **markup tokens** a producer wrote — an attribute or element value quoted by the very code that exists to say it was not understood. `c/@t`'s token is the precedent already in the suite; the collection below adds a `cfRule`'s `@iconSet` token, its `@dxfId`, an x14 twin's `@id` and a computed `cellIs` operand's text. A **cell's value is never one of them** — no template reads `sheetData` — and that is the line the prohibition draws: a token is what the file claims about itself, a value is what the customer typed into a cell. A computed `cellIs` operand's own text is the **widest thing admitted**, and FS-04 §5.11 is where it is admitted: a cause belonging to one of a rule's formulas rather than to the rule "names that formula first and then the cause" — `operand '=INDIRECT("A1")': function INDIRECT is outside the formatting profile` — so W2502, the code that reports a rule it could not evaluate, quotes the operand it could not, including where the rule states just one, since the construct says *which* text was refused and not which of several. The two other constructs that reach that same code stop short of the characters they are about, and §5.11 is again why: a threshold FS-04 §4 will not resolve is named by its **position** — `cfvo 2 (formula)` — which §4 states as its own convention, "a statement about that position rather than about the characters in it"; and an `expression` rule's own condition, having nothing to disambiguate, is reported as the cause alone — as is any cause belonging to the rule as a whole, which is why a build carrying no formula engine names no operand anywhere. The line the prohibition draws holds at its widest point: an operand is text a producer wrote into a rule, and the value that rule compares it against is a cell's. The sparkline classification widens none of this and could not: §9.6 raises no code, its `detail` strings are fixed text naming the sentence that decided the status, and the cached values §9.3 reads decide whether a mark is drawn without one of them reaching a string — its only workbook-derived output is a sheet name and a host cell's address, two of the kinds §2's own shape requires. The drawing-frame grade widens none of it either, because a drawing part holds no cell: its `detail` strings are fixed text naming the rule that fired, its locations are a sheet name, an anchor's corner cell and the frame's `xdr:cNvPr/@name` — §2's `objectId`, which FS-03 §14's pre-render pass put in this report for every frame before layer 7 drew any — and what its W42xx templates quote is markup the drawing part states, each by the code that reports it: a preset's `@prst` (W4201), a pattern's or a dash's preset (W4203, W4206), an arrowhead's type (W4207) and the guide formula W4210 names when it could not evaluate it. The picture grade adds W3023, which quotes the frame's `xdr:cNvPr/@name` and the names of the constructs it carries — element names and a `@rot` turned into degrees — and nothing a cell holds. A text box's body is on the model and the grade never reads it. CI includes a leak test: run diagnose over fixtures with sentinel strings in cells; assert sentinels absent from output — **and assert a markup token is still quoted**, so that dropping every workbook-derived string cannot pass as compliance.

**Which stages a diagnose runs.** FS-00 §3 stages 1–2 (PARSE, MODEL), and two passes of stage 4: **FS-04 §3's conditional-formatting rule collection** — the enumeration, classification and `@dxfId` resolution that raise **every** FS-04 code, W2512 included, together with the `F-CF-*` occurrences those rules earn — and **FS-04 §9.6's sparkline classification**, the same pass a conversion runs, over every sparkline of every sheet. Beside them it takes the one decision of stage 5 that needs no page: **FS-19 §2–§6's grade for every drawing frame layer 7 draws** — `xdr:sp`, `xdr:cxnSp` and `xdr:grpSp` — the occurrences and W42xx rows FS-19 §11 states, made by layer 7's own painter over each frame of every sheet (RE-1434); and, since RE-1248 took `xdr:pic` out of FS-03 §14's pre-render pass, **FS-03 §14.1's grade for every anchored picture** — its `F-IMG-picture` occurrence and any W3023 — made by layer 7's picture arm from the frame and the media table FS-01 §2.1's images module filled at MODEL, which a diagnose runs as a conversion does. No code is held back for a walk: FS-04 §8 meters the rule count "at collection, before a cell is looked at", so a sheet stating more rules than FS-12 §5's `RENDLIO_MAX_CF_RULES` permits is cut here and raises W2512 here — the one of §8's three caps a diagnose spends, which the caps consequence below states from the other end. It runs **no evaluation and no paint**: no per-cell walk, no matching, no resolved facets, no `RenderedCells` — which cells a run renders is FS-03 §4's answer and a diagnose has no LAYOUT stage to ask. No LAYOUT stage runs at all — no grid metric, no pagination, no page; the frame grade is layer 7's decision asked for without its stage — so `pages.count` stays 0 and `timings.layoutMs` / `timings.renderMs` stay 0, and the three passes' cost is in no bucket.

All three passes are in scope for one argument, and it is §4's ladder: exit 2 is "this file contains content Rendlio Sheets would not fully render", so a workbook whose only unsupported construct is a CF rule, a sparkline or a drawing frame would otherwise diagnose at a lower rung than the same bytes converted — two verbs disagreeing about one file, which is the silence FS-00 §7 calls a defect. What lets each pass answer it is that its refusals are knowable without a page. Every refusal FS-04 §3 raises is a fact about a *rule*: which range it names, which `@dxfId` it claims, whether its condition needs an engine this build has not got. Every status §9.6 gives is a fact about a *sparkline*: whether its `xm:f` is inside §9.1's grammar and resolves to cells this workbook holds, and whether its group states an axis or direction family this milestone does not read. Neither reads a rectangle, a page or a sheet selection, so neither can have a reading that only one of the two verbs can take. Every grade FS-19 §2–§6 give is a fact about a *frame* — the preset's tier, its fill and line elements, its effect flags, a flip beside a rotation, a group's child space — with the one exception the drawing-frame paragraph below states.

**Sparklines are a second construct and not a second case of the first**, which is why they are named here rather than left to be read into "FS-04". They are not `cfRule`s: they ride in the worksheet's own `extLst`, reach the model by their own path, and the rule collection above does not touch them. Each consequence below is therefore cheaper for them than for the collection, and every one of the four is re-read against §9 where it stands rather than answered here.

**Drawing frames are a third construct, and the one whose decision reads a box.** FS-19 §11 moves a frame kind out of FS-03 §14's pre-render pass once layer 7 draws it, and that pass runs at stage 2 in both verbs while layer 7 runs in one — so from RE-1162 phase 4a, which drew `xdr:sp`, `xdr:cxnSp` and `xdr:grpSp`, until RE-1434 a diagnose said nothing about any of the three, and `LAY/shapes-basic`, whose only unsupported construct is a `cube` outside FS-19 §2.2's tier-1 table, converted at exit 2 and diagnosed at exit 0. A diagnose now grades each frame with layer 7's own painter and drops the ops, and three things separate its answer from a conversion's, each a narrowing of this mode that **OPEN-6** carries:

- **The box.** FS-19 §2.3 evaluates a geometry's guides against the frame box, which a conversion takes from FS-03 §14's `frameRect` — resolved through the column widths and row heights a diagnose never measures. A diagnose grades in the size the markup states: the anchor's `xdr:ext` for a one-cell or an absolute anchor, which *is* `frameRect`'s size; the frame's own `a:xfrm/a:ext` for a two-cell anchor, the extent it was authored at; and a one-point square for a frame that states neither. §2.3 rule 7's value refusals — a guide whose divisor, root or `at2` turns on the box's proportions — are the one rule of §2–§6 that reads a size, so a refusal, and the fill and line rows it stops that shape's walk short of, are the one thing the two verbs can disagree about here, and only for a two-cell frame whose authored extent — or, where it states none, the one-point square — disagrees with its grid in proportion.
- **The rectangle's own questions.** An anchor that states no rectangle, and one whose markup leaves it no area, are skipped exactly as layer 7 skips them; a two-cell span that only hidden or zero-size rows or columns collapse is graded here where a conversion skips it, because only the grid can see the collapse. FS-19 §10.1's **W4212**, **W4213** and **W4214** are never raised: they are facts about a pagination.
- **The sheets.** Every sheet, as for the other two passes — this command takes no `--sheets`.

The second and the third only ever make a diagnose say *more* than the conversion of the same bytes — a frame graded rather than skipped, a sheet's frames reported that the selection would not print. The first can go either way, so it is stated for what it is: a guide that refuses at the grid's proportions and not at the authored ones is a refusal only the conversion states, and the converse one only the diagnose states. Either needs a two-cell frame whose stated box and grid disagree in proportion and a geometry whose guides refuse at exactly one of them; no committed workbook carries one, and every one that carries a frame layer 7 draws gives both verbs the same frame rows (`WorkbookInspectionTests`). **A rendering child that takes another kind out of FS-03 §14's pass owes this pass the same decision** in the same change (FS-19 §11), or the kind falls silent here from that change on.

Four consequences, stated so they are not inferred. The first is the one a consumer's parser can see; the other three are the engine's own:

- **A diagnose report's `schemaVersion` now reads `1.2` whenever a rule asked the engine.** The optional `formulas.expressionEvaluator` object is present exactly when something was asked of FS-11 §2.7's evaluator and absent otherwise, and §2 rule 3 moves the minor with it — so a workbook stating **no conditional formatting at all** still produces the `1.1` report this mode produced before it collected anything, byte for byte. A workbook whose conditional formatting needs **no engine** keeps `1.1` too, and that is the whole of what it keeps: its report still gains the `F-CF-*` occurrences the collection earns and whatever FS-04 codes its rules raise, and with those it can move up §4's exit ladder. An unchanged minor is not an unchanged document, and only the first of these two workbooks is unchanged. Before this section no diagnose report could emit `1.2` at all, so a consumer that pinned the minor for `mode:"diagnose"` on that basis is the one thing this change can break; it is stated here rather than left to be inferred from §2. **The sparkline classification moves no minor**, in either direction: an `xm:f` reaches the model as a parsed *reference* (§9.1) and §9.3 reads cached values only, so nothing in that pass asks FS-11 §2.7's evaluator anything and a workbook stating sparklines and no conditional formatting produces the `1.1` report it produced before this pass ran — the occurrences it gains excepted, on which the paragraph above's "an unchanged minor is not an unchanged document" applies unchanged. **The frame grade moves no minor either**: a drawing part's geometry, fills and lines are markup FS-19 evaluates itself, and nothing in that pass asks FS-11 §2.7's evaluator anything.
- **Of FS-04 §8's three caps, a diagnose spends the rule count and only it.** §8 meters that one "at collection, before a cell is looked at", so it is inseparable from the pass that bounds this report and is enforced here exactly as a conversion enforces it. The statistics-domain cap is metered at a rule's first match and the evaluation cap counts `(rule, cell)` pairs; a diagnose reaches neither, so no rule is cut for a quantity this run never measures. The sparkline classification spends none of the three and adds no fourth: FS-04 §9.7 puts §8's caps outside that section outright, and the two bounds it names in their place — FS-12 §3's per-entry decompressed-byte limit on the worksheet part, and FS-12 §5's used-range cap on the cells an `xm:f` can name — are spent at PARSE and by the model, which a diagnose runs in full before either pass of stage 4 begins. The frame grade spends none either and adds none: FS-19 §12 states no FS-12 row of its own, because a drawing part is already bounded by FS-12 §4's hardened reader and §5's registry, both spent at PARSE.
- **FS-04 Open 29's cadence is untouched by this section.** It describes what a breach reports mid-sheet, against a walk; a diagnose has no walk, and the only breach it can take is the rule count, which cuts rules *before any cell* — the case Open 29 already states. The sparkline classification does not widen that either, and nor does the frame grade: by the bullet above neither spends a cap, so there is no breach for a cadence to describe, and Open 29 keeps the one subject it had.
- **The run's FS-04 §5.7 reference date is required of the host**, as it is for a conversion, and is resolved from the same option (FS-10 §7.1's `referenceDate`) with no flag of its own. The date a `timePeriod` rule is evaluated against is not in the file, so a default would silently pick one and W2503 would print it as though a run had established it. It is the rule collection's requirement alone — §9 states no date-sensitive reading and FS-19 none either, so the sparkline classification and the frame grade are run for a workbook whose host resolved one exactly as for any other, and would need none.

## 6. ReportBuilder (engine-internal contract)

- Thread-safe accumulator passed through all stages; `Add(featureId, status, location, detail?)` and `Warn(code, severity, messageArgs, location?)`.
- Feature IDs only via generated `Features.*` constants (RENDLIO003).
- Deduplication: same `(featureId, status)` aggregates `count` and appends locations up to 20 (`locationsTruncated`).
- Warning messages come from a message table (code → template) so wording is consistent and translatable later; templates live beside the code tables in each FS module.
- Ordering in output — **the engine's single ordering rule, not one module's**. Every FS module's warnings and locations come out in this order and no other module states one of its own (FS-01 OPEN-36). Features sorted by id, then by status in the §3 declaration order when one id carries several. Warnings by **severity descending** (`error`, then `warn`, then `info`), then **code** ordinal, then **location** ordinal by (sheet, ref, objectId). Locations within a feature entry ordinal-ordered by the same (sheet, ref, objectId) — see OPEN-3 for which 20 are retained. Each location component compares ordinal with an absent component first, and a warning with no location at all sorts before one that has one — but only within a (severity, code) tie, so a workbook-level `info` still follows a sheet-located `warn`. All ties break stably in recording order, so output is deterministic even when stages record concurrently.
- `detail` for an aggregated entry is the first non-null detail recorded for it: the detail describes the *rule* that fired, not the occurrence, so a stage must vary the location and not the wording.

## 7. Human rendering

The CLI prints a one-screen summary to stderr (FS-10 §6); the playground renders the full report visually (FS-16); both derive purely from this JSON — no side channels.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-PARSE-report-emit | report emitted for every run | M1 |
| F-PARSE-diagnose | structure-only diagnose mode | M1 |

## Warning codes

None owned here — all codes belong to their FS modules (ranges in FS-00 §8).

## Fixtures

Fixture directories live under one of the thirteen registry areas (FS-00 §7); `REPORT` is not
an area, and `gen-features validate` rejects a directory that is not one (REG013). These
fixtures therefore sit under `PARSE`, the area of the two features this module owns — see
OPEN-4.

| fixture | exercises | key assertions |
|---|---|---|
| PARSE/report-kitchen-sink | file tagged with ≥1 feature of each status | status ladder → exit 2; counts/locations exact; deterministic ordering |
| PARSE/cli-diagnose | `rendlio sheets diagnose` end to end | mode `diagnose`; `pages.count` 0; `rendered` entries present; ≥1 `unsupported` ⇒ exit 2; no document written anywhere; report file only under `--report` |
| PARSE/report-diagnose-privacy | sentinel cell strings | sentinels never appear in diagnose output |
| PARSE/report-locations-truncate | 25 occurrences of one feature | 20 locations + truncated flag + count 25 |

## Traceability

URS ENG-10..13, ENG-50, PLAY-02, SUP-03.

## Open decisions

| # | Question | Discovery task |
|---|---|---|
| OPEN-1 | Whether convert-mode should optionally include `rendered` entries (`--report-full`) | Decide from early-user feedback at M3 |
| OPEN-2 | Aggregated anonymous feature-status metrics from playground (consented) feeding §9.5 dashboard — exact aggregation grain | With FS-16 implementation; privacy review first |
| OPEN-3 | **Re-scoped by FS-01 OPEN-36 (2026-10-07) to the retention half only.** The *ordering* half is now closed: §6's ordinal (sheet, ref, objectId) is the engine's one rule, and FS-01 §7's rival `(row, column)` reading was withdrawn with the rest of its key. The ratified consequence is visible in `PARSE/report-locations-truncate`, whose 20 retained locations emit as `A1, A10…A19, A2, A20, A3…A9` — ordinal by `ref`, not numeric by row then column — and that is now a decision rather than an artefact. **Still open, and only this:** `ReportBuilder` retains the first 20 in recording order (matching §6's "appends locations up to 20"), so *which* 20 survive is a function of the order stages happened to run in. Should the retained 20 instead be chosen deterministically — the 20 ordinally-first locations rather than the first 20 recorded? | Decide when the first stage records a feature from more than one thread (FS-03 per-sheet layout is the likely first case); until then no run can observe the difference, because every stage that records today does so from one thread in a fixed order. Fixture: extend `PARSE/report-locations-truncate` with a concurrent-recording assertion once a stage does this. The ordering half needs no discovery task — it is pinned by `Fs01OrderingContractTests` and `LocationsTruncateFixtureTests`. |
| OPEN-4 | (FS-08 OPEN-3 resolved the sibling question for `IR/` by making it a recognised fixture *kind* with its own required files. That does not settle this one: `IR` earned a directory because FS-08 defines a fixture whose input is not a workbook, whereas a `REPORT/` fixture would be an ordinary workbook fixture under a non-area name — a naming question, not a kind question.) FS-09's fixture table originally named a `REPORT/` fixture area, which contradicts the thirteen areas fixed by FS-00 §7, `schemas/compat-report.v1.schema.json`'s id pattern, and GEN013/REG013. Resolved in favour of the area list: the fixtures live under `PARSE/report-*`. Open question: is a fourteenth area for cross-cutting engine behaviour (report, CLI, diagnose) worth having, or is `PARSE` the right long-term home? | Decide with the FS-00 owner before G1, when the two remaining fixtures in the table above are authored. Adding an area touches FS-00 §7, the compat-report schema's id pattern, and `RegistryAreas` in `tools/gen-features`. |
| OPEN-5 | ~~URS Addendum A2 lists compat-report `engine.name` among the surfaces taking the product display name **Rendlio Sheets**, while `schemas/compat-report.v1.schema.json` pins the field `const: "Rendlio"` and §2's example prints the same value — two committed texts the engine cannot both satisfy, so a ruling rather than an edit~~ **Resolved 2026-10-18: option A0**, the rename, applied before §2's "v1.0 frozen at M1" took effect. The `const`, §2's example, `EngineInfo.Name`, FS-00 §2's naming row (split there into an umbrella row and a product row), the stub's report literal and the CLI-conformance suite's own copy of the literal all read `Rendlio Sheets`, moved together in one change (RE-484). This also settles what the status quo cost — §2.1's identification sentence, `engine.name` being the report's only product discriminator, the instance carrying no `$schema` pointer and `schemaVersion` no product — which now holds for a sibling engine's report. | Nothing outstanding. The ruling turned on the one fact this repo cannot hold, measured by the operator on 2026-10-18: no consumer holds a `compat-report/v1` document — `rendlio.com` has no `A` record, so the published `$id` URL has never served, and every validator that reads the schema is in-tree. The `const` was therefore rewritten in place, same `$id`, no version bump; that a pre-rename report no longer validates was **taken knowingly**, and is recorded with its remedy (a v2, by a new RFC) in `docs/rfc/0002-a2-product-name-vs-pinned-strings.md` §6.1. `Rfc0002ProductNamePinTests` now pins the ruled value at each site, so they can only move together. |
| OPEN-6 | **What a diagnose run means by "would print", before there is a LAYOUT stage to ask.** Two fields turn on it. (a) `sheets[].printed`: §2 gives it two disqualifiers, "outside print area / hidden", and a run that paginates nothing can answer the second outright and only approach the first — whether a sheet's *print area* is empty is FS-03 §4.3's answer. (b) The print selection FS-01 §4.9 takes as an input, which decides whether a chartsheet, dialog sheet or macro sheet is `unsupported` (exit 2) or `skipped` (exit 1): `diagnose` has no `--sheets`, so nothing was excluded by the user, and §4 makes diagnose's exit 2 a statement about what the *file* contains rather than about what a particular render omitted | Settle both with the LAYOUT front, when FS-03 §4.3's selection exists and a diagnose could resolve one if it should. The question is whether diagnose reports what a *conversion of this file with these options* would do (then it must resolve the selection, and a diagnose costs a pagination) or what the file *contains* (then it must not). Fixture: `PARSE/cli-diagnose` pins the current answer for a workbook with all four sheet kinds, so changing it changes a stated expectation rather than a silent one. Implemented meanwhile: (a) `printed` is true for a visible worksheet carrying at least one row — the parse-level reading of FS-10 §2's "all sheets with print content" default — so a sheet whose print area excludes all of its content reads `true` in diagnose and would read `false` from a conversion; (b) the selection is every sheet in the workbook; (c) a drawing frame is graded over the size its markup states rather than over FS-03 §14's `frameRect`, which needs the grid this question is about — so a two-cell anchor whose span only hidden or zero-size rows or columns collapse is graded where a conversion skips it, and a guide whose refusal turns on the box's proportions is evaluated at the stated ones (§5, FS-19 §11, RE-1434) |
| OPEN-7 | **§6 gives an aggregated entry one `detail`, and several *different* rules can reach one `(featureId, status)` pair.** "The `detail` describes the rule that fired, not the occurrence, so a stage must vary the location and not the wording" is written for one rule per pair, and the pair is the module's choice of feature id, not this section's. `(F-CF-data-bar, approximated)` now carries three wordings from three stages — FS-04 §5.9's banded gradient, §1's Open-13 twin thresholds and §1's Open-45 two-carrier cfvo — recorded parse → twin-merge → visual pass, so on a workbook where two of them fire the `count` is the sum and the prose is the earliest one recorded. The gradient's deviation also has W2506 to carry it, but FS-04 declines to mint a warning code for either of the other two, so where those two meet, one deviation is in the count and nowhere in the text. `(F-CF-icon-set, unsupported)` already carried three wordings before this, so the shape is not new; what is new is that a *silent* one can now lose to another silent one. Documented fallback, implemented and unchanged: §6's first-non-null detail stands, and the deviation stays visible as the count. | Two questions, and the second only if the first says it is worth paying for. (a) Measure: over the corpus, how many reports carry a `(featureId, status)` pair reached by two or more distinct details, and how many of those pairs have no warning code covering the loser? (b) If it is not rare, decide where the second wording goes — §2's entry schema growing a per-rule list (a `compat-report.v1` break, so v2 and FS-14 §9), or the owning module splitting the ids so each rule has a pair of its own, or the module raising a warning code for every detail-only deviation. Encode the answer in §6's last bullet and delete this row. |

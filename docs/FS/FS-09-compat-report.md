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
      "id": "F-CHT-other",
      "status": "unsupported",             // rendered | approximated | unsupported | skipped
      "count": 2,
      "locations": [ { "sheet": "Summary", "objectId": "chart2" } ],   // ≤20, then truncated:true
      "locationsTruncated": false,
      "detail": "This chart type is not drawn at this milestone."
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
    "recalcMode": "off",                   // off | strict-v1: what was done, not what was asked for
    "closureSize": null,                   // how many cells were calculated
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

**A run that ended early says less.** Where the run was refused before its sheets were laid out (the workbook cannot be read, or `--sheets` names none of its sheets), and where `--pages` or `--png-pattern` does not fit the document that came out, `sheets[]` is empty and the four numbers of `timings` are 0: they are not known, and not measured as nothing. Where the sheets were laid out and none gave a page, each has its row, and `timings` are the run's own.

Location object: `{ "sheet": string?, "ref": string?, "objectId": string? }` — `ref` is an A1 cell or range (`"B7"`, `"A1:C30"`); `objectId` is the drawing/chart part-relative id. At least one field non-null.

**Amended 2026-11-27 (RE-1145): `sheets[].pages`, and why the bump is a minor one.** The section
above already states the rule this move is made under — "additive optional fields bump minor;
anything else bumps major (new `$id` URL)" — so `schemaVersion` reads `1.1`, the `$id` is unchanged,
and a document this engine writes still validates against the same published schema. The field is
**optional**: it carries how many pages of the document the sheet contributed, and a run that wrote no
document has no such number. `rendlio sheets diagnose` is exactly that run — this section gives it
`pages.count: 0` for the same reason — so a diagnose report omits the member rather than writing `0`,
which would state that the sheet prints nothing. Where the member IS present,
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
2. **It says nothing about `recalcMode`.** The object is about the formulas of rules, and `recalcMode` about those of cells: `"off"` where the saved results are printed, `"strict-v1"` where all of them were calculated or were to be; the enum keeps its two tokens, and a third would tell every existing consumer that a mode it does not know about ran.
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
different advances stay `approximated`; FS-02 §16.3 rules that a built-in format id Excel composes a
code for from the machine is not approximated when one of those codes is printed, while an id whose
code was substituted for want of data is. Two limits hold whatever the module decides. The argument
must be about what the conversion produced and never about the verdict §4 derives — §4 says why, and
a re-grade reached from the exit code is the exemption it refuses under another name. And a deviation
must be *documented*: an `approximated` or `unsupported` entry whose `detail` says nothing has recorded that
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

`diagnose` uses the same ladder and ends where `convert` ends (§5).

## 5. Diagnose mode & privacy

`rendlio sheets diagnose` (ENG-12) produces the same schema with `mode:"diagnose"`, `pages.count:0` and no document.

**A report, of either command, never holds what a person typed into the workbook.** Its sentences are fixed text, numbers and places. Neither `message` nor `detail` repeats:

- the value of a cell, its text or its formula, also where the cell is damaged and the sentence is about that value: W1018, W1019 and W1022 name the cell, and W2010 writes `(withheld)` in its place;
- a text that stands elsewhere: in a chart (the name of a series, a title, a category, a label), a comment, a text box, a header or a footer, the prompt or the list of a validation, a filter, the tooltip or the address of a link;
- the formula of a conditional format or of a defined name, and what the formula library says about it, because that may quote it. W2501, W2502 and W2505 name an operand or a threshold by its place in the rule, W3006 and W3012 say what is wrong with the print area or the titles and not what stands there, and W4001 names a series by its place in the chart.

**What it does hold of the file**, because nobody could find the place or the cause without it:

- names: of the file, of sheets, defined names, drawing objects, parts, fonts and functions;
- the addresses of cells and ranges;
- markup that was not understood, quoted by the code that says so: the value of an attribute (`c/@t`, a preset's `@prst`, a paper size), the code of a number format, the header field of a picture.

A name can say something too ("Salaries 2026" as the name of a sheet). Who passes a report on reads it first.

`ReportPrivacyTests` holds this for both commands: a word of its own stands in every place of a workbook where a person types, and no report and no line on the screen repeats one. It asserts as well that names and markup that was not understood are still named, so that a report that says nothing does not pass.

**A diagnose is a conversion that writes no document.** It runs the stages of `convert`, with that command's default options, over the sheets that `convert` prints, and what it draws goes nowhere (`ConversionDestination.Nowhere`). So it says what a conversion of the workbook says: the same entries, warnings, fonts and formulas, and the same exit code, also where nothing is there to print (exit 3, FS-10 §2) and where a limit ends the run (exit 4, FS-12 §5). Until 1 January 2027 it read the file and graded it by passes of its own, without a page. The two commands then ended with different exit codes over 90 of the 295 workbooks of `spec/fixtures` and over 96 of 360 public ones; since then over none of them.

All five passes before the links are in scope for one argument, and it is §4's ladder: exit 2 is "this file contains content Rendlio Sheets would not fully render", so a workbook whose only unsupported construct is a CF rule, a sparkline, a `&Z` in a footer, a CJK era modifier in a format code or a drawing frame would otherwise diagnose at a lower rung than the same bytes converted — two verbs disagreeing about one file, which is the silence FS-00 §7 calls a defect. What lets each pass answer it is that its refusals are knowable without a page. Every refusal FS-04 §3 raises is a fact about a *rule*: which range it names, which `@dxfId` it claims, whether its condition needs an engine this build has not got. Every status §9.6 gives is a fact about a *sparkline*: whether its `xm:f` is inside §9.1's grammar and resolves to cells this workbook holds, and whether the dates and the shared axis its group states can be had. Every refusal FS-03 §5's classification raises is something *a producer wrote into the file*: a note that its sheet prints and we print otherwise or not (FS-03 §16), a `&Z` or a `&G` among the header/footer strings §11.3's attributes make selectable. And every status-carrying FS-02 diagnostic the fourth pass reaches is a fact about a *format code* a cell names: a CJK era modifier, a Thai calendar modifier, a bracketed modifier the grammar does not recognise — each decided while the code is compiled, which is why FS-02 §5's cadence already counts codes rather than cells. None of the four reads a rectangle or a page. What separates their answers from a conversion's is therefore never geometry: it is the sheet selection — OPEN-6 (b) gives a diagnose every sheet, where a default conversion skips a hidden one — and, for the third and the fourth, what a conversion's pages read and a diagnose does not: the third reads a header/footer string a sheet's pages may never take, the fourth a code that only cells no page lays out may carry. The paragraph on where the two verbs part states each. Every grade FS-19 §2–§6 give is a fact about a *frame* — the preset's tier, its fill and line elements, its effect flags, a flip beside a rotation, a group's child space — and every grade §7 gives a text body is a fact about its *markup* — an `@algn`, a bullet element, an underline token, an overflow attribute beside the turn the frame gives it — with the exceptions the drawing-frame paragraph below states.

- `mode`, and the numbers of a document that was not written: `pages.count` is 0 and no `sheets[]` row carries `pages`.
- `rendered` entries are listed (§3), and `F-PARSE-diagnose` is the last of them when the run came to its end.
- The times are its own.

It takes `--culture` and `--reference-date` (FS-10 §3) and the fonts and limits of the environment. Where the environment asks for `strict-v1`, it treats the formulas as `auto` does: that mode refuses to write a document (FS-11 §3.3), and here is none. A conversion that is given other options, `--sheets` above all, is another run, and may say something else.

`DiagnoseConvertRungTests` runs both over every committed workbook and compares what they say.


## 6. ReportBuilder (engine-internal contract)

- Thread-safe accumulator passed through all stages; `Add(featureId, status, location, detail?)` and `Warn(code, severity, messageArgs, location?)`.
- Feature IDs only via generated `Features.*` constants (RENDLIO003).
- Deduplication: same `(featureId, status)` aggregates `count` and appends locations up to 20 (`locationsTruncated`).
- **A thousand warnings of a kind are enough.** Of one code and one severity the first 1,000 are listed, in recording order. If there were more, one entry with the same code and severity and no location says how often it was raised (`This warning was raised 5000000 times; the first 1000 are listed.`), so nothing is left out without a word, and a consumer that groups by code finds the number in the group. The verdict of §4 is unmoved. The schema is unmoved as well. Before 2026-12-30 every warning was kept: a workbook of 43 MB with five million unreadable cells took 12 GB and wrote a report of 980 MB. Of the 360 public test workbooks one comes near: PUB-0133, with 1,472 merged ranges over a page break (W3013, `info`).
- Warning messages come from a message table (code → template) so wording is consistent and translatable later; templates live beside the code tables in each FS module.
- Ordering in output — **the engine's single ordering rule, not one module's**. Every FS module's warnings and locations come out in this order and no other module states one of its own (FS-01 OPEN-36). Features sorted by id, then by status in the §3 declaration order when one id carries several. Warnings by **severity descending** (`error`, then `warn`, then `info`), then **code** ordinal, then **location** ordinal by (sheet, ref, objectId). Locations within a feature entry ordinal-ordered by the same (sheet, ref, objectId) — see OPEN-3 for which 20 are retained. Each location component compares ordinal with an absent component first, and a warning with no location at all sorts before one that has one — but only within a (severity, code) tie, so a workbook-level `info` still follows a sheet-located `warn`. All ties break stably in recording order, so output is deterministic even when stages record concurrently.
- `detail` for an aggregated entry is the first non-null detail recorded for it: the detail describes the *rule* that fired, not the occurrence, so a stage must vary the location and not the wording.

## 7. Human rendering

The CLI prints a one-screen summary to stderr (FS-10 §6); the playground renders the full report visually (FS-16); both derive purely from this JSON — no side channels.

## Feature registry entries

| id | title | milestone |
|---|---|---|
| F-PARSE-report-emit | report emitted for every run | M1 |
| F-PARSE-diagnose | diagnose mode: the report, no document | M1 |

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
| PARSE/cli-diagnose | `rendlio sheets diagnose` end to end | mode `diagnose`; `pages.count` 0; `rendered` entries present; no printable sheet ⇒ exit 3, as for `convert`; no document written anywhere; report file only under `--report` |
| (made in `ReportPrivacyTests`) | a word of its own in every place where a person types | none of them in the report or on the screen, of either command (§5) |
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
| OPEN-6 | ~~What a diagnose run means by "would print", before there is a LAYOUT stage to ask.~~ **Closed 1 January 2027:** it lays the workbook out (§5), so there is nothing left to guess. The answer of December 2026, a grade read off the markup, made the two commands disagree over every third workbook. | — |
| OPEN-7 | **§6 gives an aggregated entry one `detail`, and several *different* rules can reach one `(featureId, status)` pair.** "The `detail` describes the rule that fired, not the occurrence, so a stage must vary the location and not the wording" is written for one rule per pair, and the pair is the module's choice of feature id, not this section's. `(F-CF-data-bar, approximated)` now carries three wordings from three stages — FS-04 §5.9's banded gradient, §1's Open-13 twin thresholds and §1's Open-45 two-carrier cfvo — recorded parse → twin-merge → visual pass, so on a workbook where two of them fire the `count` is the sum and the prose is the earliest one recorded. The gradient's deviation also has W2506 to carry it, but FS-04 declines to mint a warning code for either of the other two, so where those two meet, one deviation is in the count and nowhere in the text. `(F-CF-icon-set, unsupported)` already carried three wordings before this, so the shape is not new; what is new is that a *silent* one can now lose to another silent one. Documented fallback, implemented and unchanged: §6's first-non-null detail stands, and the deviation stays visible as the count. | Two questions, and the second only if the first says it is worth paying for. (a) Measure: over the corpus, how many reports carry a `(featureId, status)` pair reached by two or more distinct details, and how many of those pairs have no warning code covering the loser? (b) If it is not rare, decide where the second wording goes — §2's entry schema growing a per-rule list (a `compat-report.v1` break, so v2 and FS-14 §9), or the owning module splitting the ids so each rule has a pair of its own, or the module raising a warning code for every detail-only deviation. Encode the answer in §6's last bullet and delete this row. |

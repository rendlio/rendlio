# CF/expression-refused

**Exercises:** FS-04 §5.11's Refusal paragraph — "a rule this front cannot evaluate is not applied,
counts one `unsupported` occurrence against `F-CF-expression`, and raises W2502 once", whose causes
are FS-11 §3.3's **per-rule preflight** and whose `{reason}` names the one that fired.

**Registered under:** `F-CF-expression`.

**Expected outcome:** one W2502 per refused rule, at that rule's own location; `F-CF-expression`
`unsupported` once per refused rule; the `notContainsBlanks` control still claiming every cell.

## Intent

**The subject is that the refusal is per rule.** FS-11 §3.3 step 3 refuses a *workbook* whose
closure holds one violation — "REFUSE recalculation entirely" — and FS-04 §5.11 refuses a *rule*.
Those are different verdicts on the same input, and the only way to tell which one a build
implements is to hand it a sheet where most rules are refusable and some are not.

So: **twelve `expression` rules, one per cause on §3.3's list, each over its own single cell**, under
two rules that cover every one of those cells.

| row / `@priority` | cause | `cfRule/formula` |
|---|---|---|
| 1 | a real function outside the formatting profile | `BAHTTEXT($A1)="x"` |
| 2 | excluded by design — RNG | `RAND()>0.5` |
| 3 | excluded by design — `INDIRECT` | `INDIRECT("A"&ROW())>0` |
| 4 | excluded by design — `OFFSET` | `OFFSET($A$1,0,0)>0` |
| 5 | external-workbook reference | `[1]Sheet1!$A$1>0` |
| 6 | array-shaped formula | `SUM($A$1:$A$3*$B$1:$B$3)>0` |
| 7 | structured reference | `Table1[@Col]>0` |
| 8 | unresolvable name | `$A1>nosuchname` |
| 9 | structural — formula length | `$A1` + 4,094 × `+0` + `>0` — 8,193 characters |
| 10 | structural — nesting depth | 65 nested `IF(`s |
| 11 | structural — arguments per function | `CHOOSE` with 256 arguments |
| 12 | parser rejection | `$A1>>2` |
| **13** | **none** — the rule the profile does accept | `$A1>1` |
| **14** | not an `expression` rule at all | `notContainsBlanks` |

**One row each, because the report has to be able to tell them apart.** §5.11 raises W2502 once per
refused rule and FS-04 locates it at the rule's own ranges. Rules sharing a range would produce
warnings a report reader could not separate, and this fixture's whole claim is that `{reason}` names
*that* rule's cause and no other — so cause *n* is the rule at `@priority` *n* over the single cell
`A{n}`, and nothing else.

**Rows 13 and 14 answer two different questions.** Row 13 is an `expression` rule whose condition
breaches nothing on §3.3's list and nothing in §3.2: it is what separates "this front refuses the
rules §5.11 names" from "this front refuses every `expression` rule". Row 14 is not an `expression`
rule at all, so no phase of this programme refuses it — its claim on all of `A1:A12` is what makes
"a refused rule does not take the sheet down" answerable **now** rather than only at the end.

**Three of the twelve are lengths, not functions.** FS-11 §3.2's structural limits — formula text
length ≤ 8,192, nesting depth ≤ 64, arguments per function ≤ 255 — are the part of the preflight a
fixture can state without naming a function. Each of rows 9–11 passes exactly *one* of them by one
and stays inside the other two, so no reader has to decide which limit a row is about. Those three
formulas are generated rather than typed; the generator writes them from the numbers, and
`ExpressionRefusedFixtureTests.Each_structural_cause_is_one_past_the_FS_11_limit_it_names` measures
the committed bytes back against FS-11's own text rather than against a copy of it.

## Ground truth

**Two of the causes are causes only because the package says so**, and each therefore costs a part:

- `[1]Sheet1!$A$1` indexes a book an `externalLinks` part declares, plus the `externalReferences`
  entry in `xl/workbook.xml` that makes `[1]` an index rather than a typo. The part carries one
  cached value, so the reference is one a reader *could* satisfy from the package — which is what
  makes refusing it a decision rather than a missing cache.
- `Table1[@Col]` names a table a `tables` part defines over `D1:D4`, its header the inline string in
  `D1`.

Without them both formulas would reach a preflight as something else — an unresolvable name, which
row 8 already states — and the fixture would be asserting one cause twice.

**Both parts are detect-only to FS-01 §2.2, and each is reported**: an external link as W1011 with
`F-PARSE-external-links-detect` and `F-PARSE-external-links-refresh` `skipped`, a table as W1026 with
`F-PARSE-tables` **`unsupported`**. Only the second of those is an `unsupported` occurrence, and
FS-09 §4 reaches exit 2 on one — so the two parts are **per workbook** rather than shared. Keeping
the table out of `input.xlsx` is what leaves that workbook a single cause for its exit code, and
`The_refusals_alone_take_the_run_to_exit_2` is the assertion that would otherwise be true whatever
the CF front did.

**Facets.** The twelve causes carry `@dxfId="0"` (`font.bold` + `fill`) and row 13 carries
`@dxfId="1"` (`fill` + `border.left`) — both would outrank row 14 if they matched. Row 14 carries
`@dxfId="2"` (`font.italic` + `font.color`), and it is the only dxf §7 ever composes here. A rule
recorded `unsupported` by §5.11 whose dxf were also graded `rendered` would put two contradictory
occurrences in the report for one rule, at one location; `No_refused_rule_claims_a_facet_or_has_its_dxf_graded`
is what forbids it.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.BuildExpressionRefused`, over `CfFixtures.ExpressionRefusedCauses`). No theme part, for
the reason `spec/fixtures/README.md` §3 gives. Packed stored, as every generated fixture is.

**Two workbooks, one table.** Four of the twelve causes are shapes desktop Excel will not load, and
`spec/excel-verdicts.json` asks its question **per workbook** — so a single package mixing them with
the other eight could only be declared `refuses-by-design` as a whole, and the eight would then be
riding on a verdict that says nothing about them (`spec/fixtures/README.md` §1). They are therefore
split:

| file | states |
|---|---|
| `input.xlsx` | causes 1, 2, 3, 4, 5, 6, 8, 10 · the `externalLinks` part · rows 13 and 14 |
| `excel-refused.xlsx` | causes 7, 9, 11, 12 · the `tables` part · rows 13 and 14 |

**Each cause keeps the row and the `@priority` it has in the table above, whichever file it is in.**
The fixture is one table of twelve stored in two files, not two fixtures — a cause that changed rows
when it changed file would leave the table above describing neither. `Every_cause_sits_on_its_own_row_in_exactly_one_of_the_two_workbooks`
reads both files back and is what holds that together.

## Excel verdict: `input.xlsx` opens, `excel-refused.xlsx` refuses-by-design

Observed, not assumed: the unpublished oracle-probe record FS-04-cf-evaluation-fixture-load §10 records
the run at **Excel 16.0.20326** with FS-13 §2.2's settings, and §10.1 records the **bisect** the
split rests on — each cause packaged alone by this fixture's own generator and handed to Excel on
its own, against a control package built from an *empty* cause list, which differs from each probed
package by exactly one `cfRule` and **opens**.

Four causes refuse: **7** (structured reference), **9** (formula length), **11** (argument count)
and **12** (parser rejection). The refusal of `excel-refused.xlsx` is therefore **by design** and
declared here: every one of the four is a shape this fixture exists to state, and correcting any of
them would delete the row's own subject matter — the same trade `CF/blanks-errors` and
`STY/fonts-theme-scheme` record.

Row **10** is worth reading in the other direction: 65 nested `IF`s **open** in Excel. FS-11 §3.2's
depth cap of 64 is *Rendlio's* own limit and not a restatement of Excel's, and that measurement is
what stops this file claiming otherwise.

## Expectation at this milestone

This programme (RE-1153) moves these expectations in **two** steps, and they move different halves.
Everything below is asserted **today** in `tests/Rendlio.Layout.Tests/ExpressionRefusedFixtureTests.cs`;
nothing is skipped, and each guard names the phase that reddens it.

**Now — phase 3d has landed, and the engine has not.** The seam exists and the conversion host
composes one per run, so every rule goes through FS-11 §2.7's preflight — which refuses on its
**first** cause, because no `IRecalcEngine` instance was produced (§2.7 (g) case 1) and the
construct-specific rows are unreachable behind it. The thirteen rules therefore still produce
thirteen copies of **one** sentence, and that sentence is now FS-11's own cause rather than a
statement about what this build has integrated.

The per-cause carriage *is* asserted, against an **injected stand-in** that states a different cause
for each of the thirteen rules: each one arrives once, at its own rule's location, under its own
rule's occurrence (`The_seam_carries_every_cause_to_its_own_rules_own_location`). What no test in
`rendlio.sln` can assert is that a *real* preflight assigns the causes in this file's first table to
these thirteen rules — that is the certification phase's measurement.

- Rules come back as `[expression @1 … expression @12, expression @13, notContainsBlanks @14]`, each
  cause at its own single-cell location — the subset its own workbook states.
- **W2502** once per `expression` rule, at that rule's own location, at `warn`.
- `F-CF-expression` `unsupported`, count = the workbook's `expression` rules, with their locations.
  Never `rendered`, never `approximated`.
- Every cell `A1:A12` claims `font.italic` + `font.color` from row 14 and **nothing else**.
- `input.xlsx` alone reaches exit **2**, and `F-CF-expression` is its only `unsupported` occurrence.

**At phase 2a-ii — the native adapter.** The first phase that can tell the twelve apart on the real
path, and it does so with **one** of them: an engine exists, so `Prepare` reaches the profile check.
Every rule that states a function the profile does not carry is refused with `function X is outside
the formatting profile`, a different X per rule, and the rows that state no function at all (the
external reference, the array formula, the structured reference, the parser rejection, the
structural three) are refused by the engine's own analysis — **except the array formula, which the
shim measurably does not see**; §"What the real engine answers" below states why and names the item
it is filed as.
`The_report_cannot_yet_tell_the_twelve_causes_apart` is what reddens then; rewrite it to the
twelve-row mapping in this file's first table.

**Phase 3e has since certified the profile (RE-1185), and this paragraph's arithmetic changed with
it.** `scopes.formatting` used to be empty, so *every* function-naming rule was out of scope and
row 13 — `$A1>1`, which names no function at all — was refused by the empty profile too. The scope
now carries sixty-four certified functions, so a rule here is refused only where its function is
genuinely outside it, and **row 13 is no longer refused by the profile at all**: what refuses it is
FS-11 §2.7 (g) case 1. **RE-1460 has since wired the engine factory, and that changed which (g)
case 1 it is without changing this file's expectation.** `RecalcCfExpressionEvaluator.Create` now
composes FS-11 §4's native adapter whenever its caller supplies no factory, so both shipped
pipelines probe FS-11 §5.3's `runtimes/<rid>/native/` — but `artifacts/native/` is git-ignored, so
a checkout that has not run the container build still has no library and the probe still answers
with none. The runs these guards are taken from reach even less of it: they pass no
`ICfExpressionEvaluator` to `CfRun.Of`. Nothing in the expected report above moves — the count is
unchanged and every rule still refuses — but the *cause* for row 13 is the absent library rather
than the empty promise, and phase 3f is where it clears.

**At phase 3f — the programme acceptance.** The join of the adapter and the certified profile, and
where row 13 finally renders. `$A1>1` is written against the range's top-left and re-anchored down
it (§5.11's origin, §5.1's Δ rule), so over a column holding `1..12` it matches `A2:A12` — and not
`A1`, where it asks `1 > 1` — claiming `fill` + `border.left` at priority 13, ahead of row 14, on
each cell it matches. More than one guard reddens on that, and naming only the obvious one would
understate the phase's work. `The_evaluable_rule_is_refused_at_this_milestone_too` is the guard
named for it. With it go `Each_refused_rule_raises_W2502_at_its_own_location` and
`F_CF_expression_counts_one_unsupported_occurrence_per_refused_rule`, which lose row 13 from their
counts and from their location sets; `A_refused_rule_does_not_take_the_sheet_down_with_it`, which
sees priority 13 above the control on every cause row but the first; and
`No_refused_rule_claims_a_facet_or_has_its_dxf_graded`, which sees a second `F-CF-dxf` `rendered`.
`The_refusals_alone_take_the_run_to_exit_2` is **not** among them: the twelve causes still breach
FS-11 §3.3, so `F-CF-expression` still carries `unsupported` occurrences and the file still
reaches exit 2. **Eleven of the twelve, on the build measured at the seam** — §"What the real engine
answers" below records the twelfth, row 6, which this build does not refuse; it changes neither the
`unsupported` occurrences nor the exit code, and it is filed.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.994**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.888**. What is missing is the rules whose condition or
threshold is a formula: a build from source has no native formula library (FS-11 §2.7), each such rule
is reported as not evaluated, W2502, and nothing of it is drawn. Some of them stay refused with the
library: that is this fixture's subject. With the text the box is 0.855: the letters are Carlito's and
not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Both workbooks are rewritten — `CfFixtures.Files` is what the regeneration walks, and it returns two
entries for this fixture. Then re-probe **both** ledger rows; changing the bytes fails
`fixture-verdicts check` with `XLV032` until a human confirms each verdict still holds, and
`excel-refused.xlsx`'s cannot be restored by the driver at all (it can never promote a refusal to
`refuses-by-design` — `spec/fixtures/README.md` §4).

## What the real engine answers — measured at the seam (RE-1186)

RE-1153's acceptance phase built the shim, composed
`RecalcCfExpressionEvaluator` over a live `NativeRecalcEngine` and drove `CfEvaluator` over these
committed bytes at `--reference-date 2026-09-11`. The measurement is pinned in the native lane, in
`native/tests/Rendlio.Recalc.Native.Tests/CfFixtureEngineTests.cs`, which runs under
`pwsh -File tools/recalc-shim/build.ps1 && dotnet test native/native.sln` and nowhere else — an
assertion needing the library present may not live in a `rendlio.sln` assembly. The engine is
`Formualizer 0.9.3` and the profile is the certified `scopes.formatting` of
`spec/recalc-profile-v1.yaml`.

**This is the measurement this file says is owed.** The section above states it plainly — "What no
test in `rendlio.sln` can assert is that a *real* preflight assigns the causes in this file's first
table to these thirteen rules" — and before the acceptance phase every rule here carried one copy of
one sentence, because no engine existed to reach the construct-specific rows behind FS-11 §2.7 (g)
case 1. With one present, each refusal names its own cause at its own rule's location:

| location | cause, as the engine states it |
|---|---|
| `A1` | `function BAHTTEXT is outside the formatting profile` |
| `A2` | `function RAND is on the excluded-by-design list` |
| `A3` | `function INDIRECT is on the excluded-by-design list` |
| `A4` | `function OFFSET is on the excluded-by-design list` |
| `A5` | `the formula reaches an external reference` |
| `A6` | **nothing — the rule was not refused.** See below |
| `A8` | `defined name 'nosuchname' could not be evaluated` |
| `A10` | `the formula breaches a structural limit: nesting depth 65 exceeds 64` |

Seven distinct sentences for seven rules — the property the fixture exists for, and the one a
single-cause build satisfies vacuously, so the native-lane guard asserts the distinctness and not
just the texts.

**`input.xlsx` carries eight causes, and this measurement accounts for seven.** `F-CF-expression`
comes back `unsupported` **seven** times and `rendered` **twice**, where the eight causes plus row 13
specify eight and one. The rule the arithmetic is missing is **row 6**, `SUM($A$1:$A$3*$B$1:$B$3)>0`
over `A6` — the array-shaped formula. It raises no W2502, evaluates, matches and paints.

The reason is stated here rather than smoothed over, because the two sides of it are both written
down. FS-11 §2.7 (c) row 4 refuses "any array formula, dynamic or legacy CSE" and §4 makes it one of
the engine-decided rows, so nothing on the managed side is meant to catch it. What the shim observes
for row 4 is `FLAG_ARRAY_LITERAL`, which `native/rendlio-recalc-shim/src/preflight.rs` sets for an
`ASTNodeType::Array` node and for nothing else — an inline array constant such as `{1,2;3,4}` — and
`wire.rs` records that reading as deliberate: the flag "is NOT a claim that the CELL is a CSE or
dynamic-array formula, which is a property of how the cell was committed rather than of the text". A
`cfRule/formula` has no `f/@t="array"` to read and this one carries no array constant, so the flag
never sets and preflight passes.

So row 4's stated subject and the shape this row states are not the same thing, and which of the
three — row 4's wording, the shim's reading of it, or this row's claim to be a cause — should move is
**not decided here and is not guessable from these bytes**. It is filed as **RE-1466**, with the
`PrepareExpression` output that measured it; `CfFixtureEngineTests` pins the divergence as an
explicit absence of `A6` so that it reddens the day row 4 fires. Until then the other seven causes
this workbook carries are unaffected, and every one of the twelve populated cells still claims a
facet — which is what the native-lane guard measures, and what keeps `A6` painting from being a
sheet-level regression as well as a rule-level one.

**The expectation above has not moved, and this section is why it has not.** The acceptance runs
this section reports were taken on 2026-12-09, when neither `rendlio sheets convert` nor
`rendlio sheets diagnose` composed an engine: both callers reached
`RecalcCfExpressionEvaluator.Create` without an `engineFactory`, and it answered FS-11 §2.7 (g)
case 1 without probing, whatever was staged on disk. *Since RE-1460 that is a statement about those
runs and no longer about the build* — `Create` now composes FS-11 §4's native adapter whenever its
caller supplies no factory, so both shipped pipelines probe FS-11 §5.3's `runtimes/<rid>/native/`.
The expectation above still does not move: the guards it is taken from pass no
`ICfExpressionEvaluator` to `CfRun.Of` and take `CfUnavailableExpressionEvaluator` whatever is on
disk, and on the shipped path `artifacts/native/` is git-ignored, so a checkout that has not run the
container build has nothing for the probe to find. Converting a workbook with the library actually
loaded is filed as **RE-1490**; the unpublished test-results note RE-1153/acceptance is the acceptance
evidence, and the record of what the shipped path did before RE-1460.

# CF/expression-budget

**Exercises:** FS-04 §8's third cap — the (rule × cell) evaluation budget per sheet
(`RENDLIO_MAX_CF_EVALUATIONS`, default 10,000,000) — from the side that *spends* it:

> **An engine evaluation of a (rule, cell) pair is one of those pairs and costs one unit**, whether
> the rule is an `expression` one (§5.11), a `cellIs` one with a computed operand (§5.1) or neither
> … Preparing a rule's formula, preflighting it and resolving its `formula` cfvos are **per-rule**
> work done before the walk and cost this cap nothing … **A rule refused at preflight never enters
> the walk and spends nothing at all.**

**Registered under:** `F-CF-expression`.

**Expected outcome:** a hundred units for five `expression` rules over twenty cells; nothing at all
for the rule this front refuses; **W2512** once against a lowered cap, naming the quantity, the cap
and the variable; the run continuing past the breach.

**Generated, not committed** — `gen.json` carries the numbers the fixture is.

## Intent

Six rules over twenty cells, in one `conditionalFormatting` block on `A1:A20`:

```xml
<sheetData>
  <row r="1"><c r="A1"><v>1</v></c></row>
  … 19 more, ascending …
</sheetData>
<conditionalFormatting sqref="A1:A20">
  <cfRule type="colorScale" priority="1">
    <colorScale><cfvo type="percentile" val="150"/><cfvo type="max"/>…</colorScale>
  </cfRule>
  <cfRule type="expression" priority="2"><formula>$A1&gt;0</formula></cfRule>
  … priorities 3–6, thresholds 1–4 …
</conditionalFormatting>
```

5 × 20 = **100** (rule × cell) pairs that an engine is asked about, and 20 more that it is not.

**The metered quantity is a product, and 100 is the only number that says so.** 120 is what the
sheet would cost if the refused rule spent; 20 is what a per-cell meter would report; 5 is what a
per-rule one would. So the fixture needs more than one rule *and* more than one cell, and it needs
the two counts to be different from each other — which is the whole reason it is five and twenty
rather than, say, ten and ten.

**One rule is refused before the walk, and it is at the top of the priority order.** `@priority="1"`
means every one of the twenty cells meets it first, so a build that let it spend would cost twenty
extra units rather than hiding behind the rules above it. Its `colorScale` states a `percentile`
`cfvo` at `@val="150"`: FS-04 §4 defines `percentile(V, p)` as an index into the sorted values and
states no range for `p`, and outside 0–100 the index addresses no element — so the rule is refused
with **W2505** and counted `unsupported` against `F-CF-color-scale` (**FS-04 Open 24**).

**Why a `colorScale` and not an `expression` rule.** FS-11 §3.3's per-rule preflight does not exist
in this build. Every `expression` rule here is declined by the matcher answering `false` for the
type — which happens *after* the meter has taken its unit — so today an `expression` rule is not the
kind of refusal §8's last sentence is about. A malformed `cfvo` **is**: it is the one refusal
today's code already routes through the flag the evaluation loop tests *before* metering. That flag
is the mechanism §8's sentence describes, and it is what the layout child will put `expression`
rules through. See *Expectation at this milestone*.

**The five conditions are evaluable on purpose.** `$A1>0` … `$A1>4` state no function at all, so
they breach nothing on FS-11 §3.3's list and sit nowhere near §3.2's three structural limits. A rule
an arriving preflight would refuse would take itself out of the count and this fixture with it — the
refusals are `CF/expression-refused`'s subject, and this one is about what an evaluation *costs*.
Five different thresholds rather than five copies of one, so a build that collapsed identical rules
would show up as a changed rule count rather than as a changed budget.

## Ground truth

**The cap is lowered to the fixture rather than the fixture raised to the cap.** The published cap
is ten million; a workbook crossing it with `expression` rules is `CF/cap-evaluations`' half-megabyte
of repetition again, and the claim here is about *which rules spend*, not about how many. FS-12 §5's
precedence (CLI flag > environment variable > default) is applied by the host and the module is
handed a resolved record, which is what lets the assertions state a number instead of a process
environment.

**Where the breach lands is arithmetic, not observation.** Each cell costs 5 — the refused rule
spends nothing — so:

| | |
|---|---|
| cells evaluated in full | 60 ÷ 5 = **12** |
| the pair that crosses the cap | the **61st**, on the first `expression` rule of row 13 |
| where the walk stops | that rule's index, so rows 14–20 cost nothing |
| **units spent in total** | **61** = cap + 1 |

**cap + 1, not cap + 2**, and the difference is the refused rule once more. When the budget trips,
the skip point moves to the *breaching rule's* index — index 1 here, not 0 — so on the next cell the
`colorScale` at index 0 is still reached, still refused, and still free, and the rule after it is
already past the skip point. A sheet whose first rule spends pays one more unit there, which is
exactly what `CF/cap-evaluations` measures (10,000,002 against a ten-million cap). Two fixtures, two
numbers, one cause.

**Nothing here crosses any other cap**, and nothing crosses this one at the published caps: 6 rules
against 65,536, a 20-cell domain against 4,000,000, and 100 pairs against 10,000,000. That is why
the metering claim is asserted under the *published* caps — where the counter after a full sweep is
the product and nothing else — and the reporting claim under the lowered one.

## Why generated

Not size: this package is a few kilobytes. Two other reasons, and either would be enough.

**It could not be an Excel-authored workbook.** The rule at `@priority="1"` exists to be refused, and
desktop Excel repairs or declines a `percentile` `cfvo` stating `@val="150"` rather than writing
one — so the construct the fixture turns on is one Excel will not author. A generated fixture has no
committed bytes and therefore no `spec/excel-verdicts.json` row, which is the convention the three
`CF/cap-*` fixtures and the `SEC/` scale fixtures already follow; there is nothing to probe and
nothing to pin a verdict to.

**And the fixture *is* its numbers.** Everything above is arithmetic over four of them — five rules,
twenty rows, a hundred pairs, a cap of sixty — and none is legible inside a ZIP container.
`gen.json` puts them in front of the reader, and
`ExpressionBudgetFixtureTests.The_gen_json_describes_the_fixture_the_generator_writes` holds every
field of it to the constant it names, so a retune cannot leave the declaration describing a workbook
that no longer crosses anything.

## Provenance

Generated by `tests/Rendlio.Layout.Tests/CfExpressionBudgetFixture.cs`
(`CfExpressionBudgetFixture.Workbook`) over `tests/Rendlio.Harness/ZipBuilder.cs`. No theme part,
for the reason `spec/fixtures/README.md` §3 gives, and no `dxfs`: no rule here states a `@dxfId`,
because the fixture is about which rules *run* and not about what they paint.

**Deliberately not one of `CfCapFixtures`' three.** Those breach a *published* cap — that is what
makes each of them a hostile file — and this one breaches nothing at the published caps. Folding it
into that generator would put it inside
`CapFixtureTests.Each_fixture_is_over_one_cap_and_under_the_other_two`, where it is false by
construction.

```bash
dotnet test tests/Rendlio.Layout.Tests -f net10.0 --filter FullyQualifiedName~ExpressionBudgetFixtureTests
```

## Expectation at this milestone

This programme (RE-1153) moves these expectations in **two** steps. Everything below is asserted
**today** in `tests/Rendlio.Layout.Tests/ExpressionBudgetFixtureTests.cs`; nothing is skipped, and
each guard names the phase that reddens it.

**Now — phase 3d has landed, and it splits this file's runs in two.** §5.11's refusal is settled at
collection and sets the same flag §4's malformed `cfvo` does, which the evaluation loop tests
*before* metering. So a run that composes **no engine** — which is every conversion on this build —
refuses all five `expression` rules and spends **nothing at all**, and that is the first time §8's
"a rule refused at preflight never enters the walk and spends nothing at all" is true of one. The
*cost* claims are therefore asserted under an **injected evaluator** that accepts the five conditions
and answers a stated constant: §8 counts (rule, cell) pairs and has nothing to say about what a
condition answered, so the product, the trip point and the request shape are the whole of what the
section states.

- Collection — six rules compiled, the refused rule's two `cfvo`s read, W2502 raised five times and
  W2505 once — spends **0** on either run. That is §8's "prepare … costs this cap nothing", and
  under the injected evaluator it is a prepare that really happened: **five prepare calls**, one per
  `expression` rule, none of them charged. What the evaluation then costs is the next bullet but
  one. §8's "resolving its `formula` cfvos" clause is
  pinned by `CF/cfvo-formula`, which `F-CF-cfvo-formula` is registered against; this workbook states
  no `formula` cfvo it resolves.
- A full sweep under the published caps spends exactly **100** — under the injected evaluator, and
  **0** with no engine.
- The refused `colorScale` spends **0** of those, and is `unsupported` against `F-CF-color-scale`.
- **Two request shapes, two seam members, one number.** FS-11 §2.7 (b)'s pass — the contract the
  native adapter has to satisfy, stated here where it can be held before an adapter exists — asks
  **five** `ICfExpressionEvaluator.Evaluate` requests, one per rule, each naming that rule's whole
  twenty-cell list in FS-04 §7's order and each granted twenty units; the list is deliberately not
  pruned by `stopIfTrue` (FS-11 **OPEN-14**). FS-03 §4.2(d)'s used-range sweep is the second cap
  caller (f) admits and asks one cell at a time — **100** `EvaluateAt` asks, one unit each — because
  it decides *which* cells are rendered and so cannot be served from a pass over them. Either way §8
  charges the same 100 pairs, and a pair the pass answered costs the walk after it nothing.
  **The member and not the cell count is what separates them**, because FS-11 §2.7 (h) rule 3
  measures every disposition over the pass's cell list: a sweep ask spelled as a one-cell `Evaluate`
  would read as a rule answered at every cell it covers and report it `evaluated` on one cell of
  twenty (FS-11 **OPEN-17**).
- Under `RENDLIO_MAX_CF_EVALUATIONS` = 60: **W2512** once at `error`, reading
  `CF limit exceeded (61 rule-by-cell evaluations on the sheet; limit is 60
  (RENDLIO_MAX_CF_EVALUATIONS)); remaining rules skipped`.
- Five `skipped` occurrences under `F-CF-expression` — one per rule the breach cuts — beside the
  five **`rendered`** ones those rules already earned (FS-04 **Open 29**: a rule cut mid-sheet keeps
  the occurrence its type already earned and gains a `skipped` one; under the injected evaluator the
  occurrence a rule that RAN earns is `rendered`). `F-CF-color-scale` gains no `skipped` occurrence,
  because the skip point never reaches index 0.
- The run **continues**: every cell after the breach is answered, and costs nothing.
- Verdict `unsupported-content` / exit **2** — from the six `unsupported` occurrences, *not* from the
  cap. §8's own half is `warnings` / 1, because FS-09 §4 takes no severity and §8 asks for
  `skipped`; that conflict is FS-04 **Open 29** and `docs/rfc/0003-cf-cap-status-fs04-vs-fs09.md`.

**Verdict on the engineless run.** Exit **2** still, from the six `unsupported` occurrences — but
the counter is 0, no cap is crossed and there is no W2512 at all, which
`A_run_that_composes_no_engine_spends_nothing_on_any_expression_rule` asserts in its own right.

**At phase 3f — the programme acceptance.** The join of the adapter and the certified profile. The
five conditions are evaluated for real, and the same two numbers come back — a hundred pairs, a cap
crossed at the sixty-first — this time because an engine was asked a hundred questions rather than
because a stand-in answered them. What moves is which evaluator the cost claims run under, not the
numbers: the fake is the same callback the adapter is handed, so the metering they measure is one
mechanism. What the fake cannot say is whether the hundred answers are *right*, which is the
certification phase's measurement and not this cap's.

## What the real engine answers — measured at the seam (RE-1186)

RE-1153's acceptance phase built the shim, composed
`RecalcCfExpressionEvaluator` over a live `NativeRecalcEngine` and drove `CfEvaluator` over these
committed bytes at `--reference-date 2026-09-11`. The measurement is pinned in the native lane, in
`native/tests/Rendlio.Recalc.Native.Tests/CfFixtureEngineTests.cs`, which runs under
`pwsh -File tools/recalc-shim/build.ps1 && dotnet test native/native.sln` and nowhere else — an
assertion needing the library present may not live in a `rendlio.sln` assembly. The engine is
`Formualizer 0.9.3` and the profile is the certified `scopes.formatting` of
`spec/recalc-profile-v1.yaml`.

**This fixture's row is the one the acceptance phase could not move, and the reason is its
generator rather than the engine.** Its bytes are not committed: `gen.json` is the fixture and the
package is built at test time by `CfExpressionBudgetFixture`, which is an `internal` of
`tests/Rendlio.Layout.Tests` and reaches `Rendlio.Harness`. The native lane references neither, so
measuring W2512 here from real engine calls means either widening that generator's visibility or
copying it into the lane, and both are larger changes than the measurement. The five other CF
fixtures of this programme carry committed `input.xlsx` bytes and are measured; this one is named as
owed, in the unpublished test-results note RE-1153/acceptance, rather than quietly skipped.

What that costs is bounded and worth stating: §8 counts (rule, cell) pairs and has nothing to say
about what a condition answered, so the product, the trip point and the request shape — everything
this fixture claims — are already measured exactly by the injected evaluator above. What a real
engine would add is only that five conditions this profile certifies really do evaluate, which
`CF/expression-gantt` and `CF/cellis-computed` now say in the lane over committed bytes.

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

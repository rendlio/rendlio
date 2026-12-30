# CF/defined-name-today

## Intent

FS-04 §5.11's **Defined names** paragraph, and §5.1's computed operand, over the five kinds of name
a CF formula can reach. Two sheets, six names, four rules.

The names, as `xl/workbook.xml` states them:

| name | scope | text | why it is here |
|---|---|---|---|
| `today` | workbook | `TODAY()` | the volatile clock call the Gantt templates write — §5.11's own example, bound to the run's reference date through FS-11 §2.7 rather than to a clock |
| `today` | **Sheet2** | `TODAY()+1` | **shadows** the workbook-scoped one for a reference made from Sheet2 (FS-11 §3.2 step 3) |
| `refdate` | workbook | `DATE(2026,9,11)` | not referenced by any rule; it is what the helper cells read so their saved values are pinned to one day |
| `rate` | workbook | `0.19` | the ordinary numeric name of FS-01 OPEN-18 (c) — referenced by nothing, and that is its job |
| `limit` | workbook | `Sheet1!$B$1*2` | a name that is arithmetic over a sheet-qualified reference, used as a `cellIs` **operand** (§5.1, `F-CF-cellis-expr`) |
| `bad` | workbook | `INDIRECT("A1")` | a name no formatting profile admits — the rule that reads it is refused **for good**, which is what makes the other three refusals temporary |

The rules:

| sheet | priority | type | operand / formula | dxf fill |
|---|---|---|---|---|
| Sheet1 | 1 | `cellIs greaterThan` | `limit` | red |
| Sheet1 | 2 | `expression` | `=A2=today` | green |
| Sheet1 | 3 | `expression` | `=A2>bad` | blue |
| Sheet2 | 1 | `expression` | `=A2=today` | green |

`Sheet1!A1` is `7` and `Sheet1!B1` is `50`, so `limit` is `100` and `bad` resolves to `7`. Both
sheets hold the same five values in `A2:A6`: `46276` (= 2026-09-11), `120`, `80`, `46277`
(= 2026-09-12) and `7`.

**The run has to state `--reference-date 2026-09-11`.** The rules read `today`; the helpers read
`refdate`. They agree on exactly one day.

## Ground truth

Two sources, and they are the only two:

1. **FS-04 §5.11** (its *Defined names* and *Refusal* paragraphs), **§5.1**'s computed-operand
   paragraph, and **FS-11 §3.2 step 3**, which is the sentence that says a sheet-scoped name shadows
   a workbook-scoped one for a reference made from that sheet.
2. **Excel's own computed values.** This workbook was authored in desktop Excel and carries a helper
   cell per rule per covered cell, holding the same formula text with `refdate` in place of `today`:

   | block | formula at its top-left | stands for | Excel's saved values, `A2`…`A6` |
   |---|---|---|---|
   | `Sheet1!C2:C6` | `=A2>limit` | the `cellIs` rule's condition | `TRUE TRUE FALSE TRUE FALSE` |
   | `Sheet1!D2:D6` | `=A2=refdate` | `=A2=today` on Sheet1 | `TRUE FALSE FALSE FALSE FALSE` |
   | `Sheet1!E2:E6` | `=A2>bad` | `=A2>bad` — **Excel's answer only** | `TRUE TRUE TRUE TRUE FALSE` |
   | `Sheet2!C2:C6` | `=A2=refdate+1` | `=A2=today` on **Sheet2**, where `today` is the sheet-scoped `TODAY()+1` | `FALSE FALSE FALSE TRUE FALSE` |

   `tools/oracle-probe/fs04-expression-fixtures.ps1 -Verb verify` re-derives this table from the
   committed bytes and cross-checks each helper against the rule formula it stands for. It needs no
   Excel.

**`Sheet1!E2:E6` is the one helper that is not an expectation.** Excel evaluates `INDIRECT("A1")`
happily; FS-11's formatting profile does not admit `INDIRECT` at all, so Rendlio refuses the rule
that reads `bad` and paints nothing — at this milestone, at phase 3d, and after phase 3f alike. The
column is committed so that the difference is visible in the bytes rather than argued about in prose:
a build that ever painted `A2:A5` blue would be agreeing with Excel and disagreeing with the
specification, and that is the failure this fixture exists to make visible.

**What is NOT ground truth here.** Excel's *rendering* of these highlights is not in this tree.
The FS-13 §2.1 oracle rig was commissioned under **RE-1143** and its qualification is still open; an
export of this workbook is **queued** against it, not assumed. The one expectation below that a
helper value cannot reach — which of the two `today` names Sheet2's rule resolves — is stated from
FS-11 §3.2 step 3 and marked as such; FS-11 **OPEN-5** is the row that owns its unmeasured edges, and
this fixture is the input that row's discovery task asks for.

## Provenance

Authored in **desktop Excel, build 16.0.20326**, by
[`tools/oracle-probe/fs04-expression-fixtures.ps1`](../../../../tools/oracle-probe/fs04-expression-fixtures.ps1)
`-Verb author`, and committed as Excel saved it. Its ledger row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) was written by
`dotnet run --project tools/fixture-verdicts -- probe`. Like its sibling `CF/expression-gantt` it is
deflated rather than stored, and carries a theme part, `docProps/` and a `calcChain.xml`, for the
reasons that fixture's README gives under "Provenance".

**Excel does not write `xl/_rels/workbook.xml.rels` in sheet order.** This workbook's `<sheets>`
states `Sheet1` = `rId1` then `Sheet2` = `rId2`, and the relationships part lists **`rId2` before
`rId1`**. Three of this repository's test runners read a committed workbook by pairing the *n*-th
sheet with the *n*-th worksheet relationship — `LayoutFixtureRun`, `Rendlio.Ooxml.Tests`'
`WorksheetRun` and the `Read` helper in `Rendlio.Harness.Cli.Tests`' `LayoutProbeGeometryTests` —
which is sound while a workbook's `sheets` order and its worksheet relationships agree: true of every
generator-written package in the tree and false here, where the positional pairing evaluates each
sheet's rules against the other sheet's cells, silently, with the sheet name in the report still
reading right.
`tests/Rendlio.Layout.Tests/CfRun.cs` follows the `r:id` instead, and this fixture is why.
`LayoutFixtureRun`, the one of the three that does walk this workbook, names it in its own remarks
as the exception, and
`FixtureWorksheetOrderTests.Only_the_declared_workbooks_state_their_worksheets_out_of_relationship_order`
holds the whole set of committed fixtures whose two orders differ — so a re-authoring that happened
to write the relationships in sheet order reds a test rather than quietly making this paragraph
false.

That set is **no longer this workbook alone**: RE-1163's six Excel-authored chart probes under
`spec/fixtures/CHT/` are saved with their worksheet relationships out of sheet order too, which is
the same producer behaviour this paragraph opens with, observed again on a different day and a
different workbook shape. What stays true of *this* fixture is the part that matters here — it is
the only one of the seven that a positional reader actually walks, which is why `CfRun` follows the
`r:id` and why the swap costs something here and nothing there.

## Excel verdict: opens

Observed, not assumed: `dotnet run --project tools/fixture-verdicts -- probe` opened these exact bytes
in Excel 16.0.20326 without a repair prompt. Excel wrote every byte of this package; nothing in it is
meant to be refused.

## Expectation — three milestones, and which one is asserted today

The guards live in `tests/Rendlio.Layout.Tests/DefinedNameTodayFixtureTests.cs`.

| milestone | state | what this fixture expects |
|---|---|---|
| RE-1153 phase 3d | **live** | the seam exists and the engine behind it does not, so every one of the four rules is refused at preflight and **all four now take W2502** — the `cellIs` operand included, which is FS-04 §5.1's "the code is §5.11's, not W2501's" landing. Sheet1: **W2502 ×3** (two `expression` rules and the `cellIs` operand), `F-CF-cellis-expr` `unsupported` ×1 and `F-CF-expression` `unsupported` ×2. Sheet2: **W2502 ×1**, `F-CF-expression` `unsupported` ×1. Every message states its cause alone — an unavailable engine "belongs to the rule as a whole" (§5.11), so `limit` is no longer quoted. **No W1023 anywhere**, all six names recorded as `F-PARSE-defined-names` `skipped`, and no cell claims a facet from any rule. At 3d there is still no engine. **Phase 3e (RE-1185) has since certified the `formatting` scope of `spec/recalc-profile-v1.yaml` and RE-1460 has since wired the engine factory, and this row still does not move — for a reason that is now about these runs rather than about the build.** `RecalcCfExpressionEvaluator.Create` composes FS-11 §4's native adapter whenever its caller supplies no factory, so both shipped pipelines (`WorkbookConversion.cs`, `WorkbookInspection.cs`) probe FS-11 §5.3's `runtimes/<rid>/native/` and a staged shim now reaches them. The runs this row is taken from reach none of that: they pass no `ICfExpressionEvaluator` to `CfRun.Of`, so `CfEvaluator` takes `CfUnavailableExpressionEvaluator` and FS-11 §2.7 (g) case 1 refuses all four rules whatever is on disk. Building the shim still would not move this row; a run that composes the shipped evaluator over one is phase 3f |
| RE-1153 phase 3d, through a fake | **live** | the per-formula shape of `{reason}`: an injected evaluator naming a cause that belongs to one operand makes the message read `operand '…': {cause}`, which is the form §5.11 spells out and which no run without an engine can reach. The fake looks its answers up in the helper table above and never parses or computes a formula |
| RE-1153 phase 3f | **pending** | the join of phases 3d and 3e, at `--reference-date 2026-09-11`: the `cellIs` rule applies to `A2 A3 A5` and the Sheet1 `=A2=today` rule matches `A2`; on **Sheet2** `=A2=today` resolves the **sheet-scoped** name and applies to `A5` alone. `F-CF-cellis-expr` and `F-CF-expression` `rendered`. **`=A2>bad` stays refused** — one W2502 naming the **defined name** `bad` rather than the `INDIRECT` inside it (`defined name 'bad' could not be evaluated`; corrected in place from the RE-1186 measurement recorded below, which is also why the cause here is FS-11 §2.7 (c) **row 6** and not row 2), and one `F-CF-expression` `unsupported` beside the `rendered` ones — so W2502 never reaches zero on this workbook, which is the difference between this fixture and `CF/expression-gantt` |

The two live rows are what the guard file asserts as behaviour. The pending row is asserted as a
statement about this table — that it is still pending, and that it names the phase that lands it —
in the binary-probe style `tests/Rendlio.Cli.Tests` already uses. Nothing is `Skip`ped.

### What `today` does not draw, and why that is the point

FS-01 §4.6's grammar fails on every one of these six names — none is a literal reference union — and
before **FS-01 OPEN-18 (c)** was resolved (2026-11-27, RE-1148) that meant six W1023 warnings reading
"ignored for print" about names that were never for print. W1023 is now scoped to the two print
built-ins, `_xlnm.Print_Area` and `_xlnm.Print_Titles`, neither of which this workbook has. So the
six names are recorded — `F-PARSE-defined-names`, `skipped`, one occurrence each, text retained —
and warn about nothing. The guard asserts the absence, because an absence is the only thing that can
regress silently.

### Sheet1's priority interaction

At phase 3f the `cellIs` rule at priority 1 and the `=A2=today` rule at priority 2 both match `A2`,
and neither carries `stopIfTrue`, so both are in the matched list and the **first** one claims `fill`
(§6 step 2). The today rule therefore paints nothing on Sheet1 and matches there all the same, which
is worth asserting in both halves: a build that dropped the second rule from the walk and a build
that let it re-claim the facet produce the same *picture* and different *matched lists*. Sheet2 is
where the today rule paints, with no competitor, and where the name it resolves is the sheet-scoped
one.

### One measured oddity, now resolved

Sheet1 used to record **`F-CF-dxf` `rendered` ×1** for the `cellIs` rule — even though §5.1 refused
that rule and it composed nothing — because `CfDxfReport.Report` graded a dxf by the rule's *kind*
and the per-rule refusals were not in that predicate. They are settled before the call now: the
collector stops reporting a rule the preflight refused, so **no `F-CF-dxf` `rendered` on either
sheet**. The predicate itself has one fewer kind in it as well: an `expression` rule that *runs* is
taken down §7's `default` arm like any other non-visual kind and its dxf is composed, so
"that kind composes nothing by construction" stopped being true the moment §5.11 gained an engine
seam. The guard now pins the absence on both sheets.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.972**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.361**. What is missing is the rules whose condition or
threshold is a formula: a build from source has no native formula library (FS-11 §2.7), each such rule
is reported as not evaluated, W2502, and nothing of it is drawn. With the text the box is 0.530: the
letters are Carlito's and not Calibri's.

## Rebuilding

```bash
pwsh -File tools/oracle-probe/fs04-expression-fixtures.ps1 -Verb author   # needs desktop Excel
dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/CF/defined-name-today/input.xlsx
```

**Re-authoring is not idempotent and is not a tidy-up** — see `CF/expression-gantt/README.md`
§Rebuilding for what an Excel save embeds and why `XLV032` is the correct response to it. Hand-editing
the ledger hash is banned (`spec/fixtures/README.md` §4).

## What the real engine answers — measured at the seam (RE-1186)

RE-1153's acceptance phase built the shim, composed
`RecalcCfExpressionEvaluator` over a live `NativeRecalcEngine` and drove `CfEvaluator` over these
committed bytes at `--reference-date 2026-09-11`. The measurement is pinned in the native lane, in
`native/tests/Rendlio.Recalc.Native.Tests/CfFixtureEngineTests.cs`, which runs under
`pwsh -File tools/recalc-shim/build.ps1 && dotnet test native/native.sln` and nowhere else — an
assertion needing the library present may not live in a `rendlio.sln` assembly. The engine is
`Formualizer 0.9.3` and the profile is the certified `scopes.formatting` of
`spec/recalc-profile-v1.yaml`.

Measured: Sheet1 paints exactly `A2 A3 A5` and **Sheet2 paints exactly `A5`**, which is the
sheet-scoped `today` winning over the workbook-scoped one — the expectation this fixture exists for
and the one no helper value can reach. `F-CF-cellis-expr` `rendered` once, `F-CF-expression`
`rendered` twice.

`=A2>bad` stays refused, so W2502 does not reach zero here — the difference from
`CF/expression-gantt` that the table above states. **The measurement corrected the milestone row's
wording, and the row now carries the correction rather than this section alone**: the engine names
the **defined name** rather than the function inside it, so the message reads `CF expression not
evaluated (defined name 'bad' could not be evaluated); rule not applied` and not a sentence naming
`INDIRECT`. That text is `ExpressionRefusalKind.UnresolvableName`'s, so the cause is FS-11 §2.7 (c)
row 6 and not row 2's excluded-by-design list, which is what the row said before. The refusal is the
expected one; what moved is its subject and the row it comes from.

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

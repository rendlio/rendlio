# CF/expression-gantt

## Intent

FS-04 §5.11 over a real template rather than a one-line probe: a twelve-task, twenty-day Gantt whose
whole picture is drawn by three `expression` rules, plus the two-area `@sqref` that FS-04 **Open 42**
is about.

`Gantt!D1:W1` holds twenty day serials — 2026-09-01 … 2026-09-20, as **values**, not formulas, so the
header is not a function of anyone's clock. `B` holds each task's start date and `C` its duration in
days. Three rules cover `D2:W13`, in this priority order:

| priority | type | formula | dxf fill | `stopIfTrue` |
|---|---|---|---|---|
| 1 | `expression` | `=D$1=today` | red | **yes** |
| 2 | `expression` | `=WEEKDAY(D$1,2)>5` | grey | no |
| 3 | `expression` | `=AND(D$1>=$B2,D$1<$B2+$C2)` | blue | no |

A fourth `expression` rule at priority 4, `=D15=1` with a green fill, covers `D15:W15 D17:W17` —
**one** rule over **two** areas, with a fully relative formula. That is Open 42's shape and it is
here for that row alone; see "The two-area rule" below.

The three rules over `D2:W13` are what make this fixture a template rather than a probe. `today`
is a **defined name** whose text is `TODAY()`, so the today line exercises §5.11's *Defined names*
paragraph and FS-11 §2.7's clock binding at once. `=WEEKDAY(D$1,2)>5` re-anchors by column and by
column only (`$1` is absolute), so the Δ of FS-04 §5.1 has to move the *reference* and not the
formula. `=AND(D$1>=$B2,D$1<$B2+$C2)` re-anchors by **both** axes — the column moves with the day and
the row with the task — which is the one shape where a Δ implementation that shifts only one axis
still produces a plausible-looking picture. And all three overlap: `stopIfTrue` on the today rule
settles the today column outright, and where a bar crosses a weekend the weekend claims the fill
first because it is the earlier priority. None of those three interactions is visible in a fixture
with one rule.

**The run has to state `--reference-date 2026-09-11`.** The CF rules read `today`, which is
`TODAY()`; the helper block reads `refdate`, which is `DATE(2026,9,11)`. The two agree on exactly one
day, and that day is the fixture's.

## Ground truth

Two sources, and they are the only two:

1. **FS-04 §5.11** — its origin-and-Δ, result-coercion, refusal and defined-name paragraphs, and
   §3/§6's composition, which together say what a rule that ran does to a cell.
2. **Excel's own computed values.** This workbook was authored in desktop Excel and carries a
   **helper block** beside the data holding the same formula texts as the CF rules, entered as
   ordinary cell formulas, with `refdate` in place of `today`:

   | block | formula at its top-left | what it is |
   |---|---|---|
   | `Z2:AS13` | `=D$1=refdate` | the today rule, per covered cell |
   | `AU2:BN13` | `=WEEKDAY(D$1,2)>5` | the weekend rule, per covered cell |
   | `BP2:CI13` | `=AND(D$1>=$B2,D$1<$B2+$C2)` | the bar rule, per covered cell |
   | `Z15:AS17` | `=D15=1` | the two-area rule under Open 42's **documented fallback** |

   Each block was filled from its top-left cell, so the shift from one helper cell to the next is
   Excel's own relative-reference rule — the same shift FS-04 §5.1 states as Δ — and the saved
   package carries Excel's computed `TRUE`/`FALSE` in the `<v>` of every one of them. **The expected
   highlight set is read off those cached values.** Excel computed them; Rendlio only reads them
   (FS-11 §2.1).

   `tools/oracle-probe/fs04-expression-fixtures.ps1 -Verb verify` re-derives the tables below from
   the committed bytes and cross-checks every helper cell against the rule formula it stands for,
   re-anchored by Δ. It needs no Excel, so the check runs anywhere.

**What is NOT ground truth here, and what would be.** Excel's *rendering* of these highlights — what
`Range.DisplayFormat.Interior` answers over `D2:W13` — is not in this tree and is not guessed at
anywhere below. The FS-13 §2.1 oracle rig was commissioned under **RE-1143** and its qualification is
still open; an export of this workbook is **queued** against it, not assumed. When that export lands
it adds the one thing the helper block cannot: the *visual* verdict, which is what settles Open 42
and confirms that a matched rule paints the cell Excel paints. Until then every expectation below is
a statement about which cells the three **conditions** are true for, which is a question Excel has
already answered in these bytes.

## Provenance

Authored in **desktop Excel, build 16.0.20326**, by
[`tools/oracle-probe/fs04-expression-fixtures.ps1`](../../../../tools/oracle-probe/fs04-expression-fixtures.ps1)
`-Verb author`, and committed as Excel saved it. Its ledger row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) was written by
`dotnet run --project tools/fixture-verdicts -- probe`.

**This is one of the few workbooks under `spec/fixtures/` that desktop Excel wrote**, and it
therefore departs from two of `spec/fixtures/README.md` §3's habits on purpose:

- **It is deflated, not stored.** §3's stored rule exists so a *generated* fixture's bytes are a
  function of its content rather than of the .NET runtime that packed it. Nothing in this repository
  packs this file — Excel did, once — so the drift that rule prevents cannot reach it. It is listed
  in `tools/fixture-verdicts.Tests/CommittedWorkbookCompressionTests` beside the FS-06 OPEN-2 sweep
  for exactly that reason.
- **It carries a theme part, `docProps/`, and a `calcChain.xml`.** An Excel save writes all three.
  They are not the fixture's subject and nothing asserts over them; re-authoring is the only thing
  that moves them.

Two further properties of an Excel save are worth knowing before reading the bytes, because both
look like defects and are neither:

- **`xl/_rels/workbook.xml.rels` lists the worksheet relationships in a different order from
  `<sheets>`.** This workbook has one sheet, so nothing here turns on it; its sibling
  `CF/defined-name-today` has two and does.
- **`xl/workbook.xml` carries an `mc:AlternateContent` block Rendlio does not read**, so every run
  over this workbook records one `F-PARSE-mc-compat` `skipped` occurrence. That is FS-01's
  disposition working, not a gap in this fixture.

## Excel verdict: opens

Observed, not assumed: `dotnet run --project tools/fixture-verdicts -- probe` opened these exact
bytes in Excel 16.0.20326 without a repair prompt. Nothing in this package is meant to be refused —
Excel wrote every byte of it, and the only unusual thing in it is a pair of rules Rendlio does not
evaluate yet.

## Expectation — three milestones, and which one is asserted today

The guards live in `tests/Rendlio.Layout.Tests/ExpressionGanttFixtureTests.cs`. **`F-CF-expression`
flips in two steps, not one**, and this table is the fixture's statement of which step is which.

| milestone | state | what this fixture expects |
|---|---|---|
| RE-1153 phase 3d | **live** | the seam exists and the engine behind it does not. **W2502 ×4**, one per `expression` rule, each reading `CF expression not evaluated (engine unavailable: …); rule not applied` — the cause is now FS-11 §2.7's own and is stated alone, because an unavailable engine "belongs to the rule as a whole" (FS-04 §5.11). `F-CF-expression` `unsupported`, count 4, at the four rule locations; no cell claims a facet from any of the four. Phase 3d depends on neither the native adapter nor the profile certification, so at its merge point there is still no engine. **Phase 3e (RE-1185) has since certified the `formatting` scope of `spec/recalc-profile-v1.yaml` and RE-1460 has since wired the engine factory, and this row still does not move — for a reason that is now about these runs rather than about the build.** `RecalcCfExpressionEvaluator.Create` composes FS-11 §4's native adapter whenever its caller supplies no factory, so both shipped pipelines (`WorkbookConversion.cs`, `WorkbookInspection.cs`) probe FS-11 §5.3's `runtimes/<rid>/native/` and a staged shim now reaches them. The runs this row is taken from reach none of that: they pass no `ICfExpressionEvaluator` to `CfRun.Of`, so `CfEvaluator` takes `CfUnavailableExpressionEvaluator` and FS-11 §2.7 (g) case 1 refuses all four rules whatever is on disk. Building the shim still would not move this row; a run that composes the shipped evaluator over one is phase 3f |
| RE-1153 phase 3d, through a fake | **live** | the match grid below, asserted against an **injected fake** that looks its answers up in this fixture's helper block and never parses or computes a formula — the highlight set, the `stopIfTrue` truncation, the facet claiming, and the request shape the native adapter has to satisfy — one prepare per rule at its own anchor, and FS-11 §2.7 (b)'s pass asking **once per rule** through `ICfExpressionEvaluator.Evaluate` with that rule's whole rendered cell list, unpruned by `stopIfTrue` (OPEN-14). A cell the pass was not given is asked about through `EvaluateAt` — a member of its own, because (h) rule 3 measures the four dispositions over the pass's cell list and a one-cell `Evaluate` would read as a rule answered at every cell it covers. §8's number is the same either way, one unit per (rule, cell) pair. `tests/Rendlio.Layout.Tests/ExpressionGanttEvaluatedTests.cs` |
| RE-1153 phase 3f | **pending** | the join of phases 3d and 3e: **W2502 absent**, the match grid below rendered through the **real engine** at `--reference-date 2026-09-11`, and `F-CF-expression` `rendered` in `diagnose` mode. What the fake cannot say is that a real engine agrees with the helper block; that is phase 3e's measurement |

The two live rows are what the guard files assert as behaviour, and they are deliberately two: one
run composes no evaluator at all and one injects a stand-in, and a reader who took the second for
the first would think this build highlights a Gantt chart. The pending row is asserted as a
*statement about this table* — that it is still pending, and that it names the phase that lands it —
in the binary-probe style `tests/Rendlio.Cli.Tests` already uses for a row a build does not reach
yet. Nothing is `Skip`ped: a skipped test lowers a floor, and a guard that asserts today's refusal
and names the change that flips it does not.

### The match grid — which rules are true for which cells

Read off the helper blocks. `t` = the today rule, `w` = the weekend rule, `b` = the bar rule; a cell
lists every rule whose condition Excel computed `TRUE` there.

| row | D | E | F | G | H | I | J | K | L | M | N | O | P | Q | R | S | T | U | V | W |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 2 | b | b | b | . | w | w | . | . | . | . | t | w | w | . | . | . | . | . | w | w |
| 3 | . | b | b | b | wb | wb | . | . | . | . | t | w | w | . | . | . | . | . | w | w |
| 4 | . | . | . | b | wb | w | . | . | . | . | t | w | w | . | . | . | . | . | w | w |
| 5 | . | . | . | . | wb | wb | b | b | . | . | t | w | w | . | . | . | . | . | w | w |
| 6 | . | . | . | . | w | w | b | b | b | b | tb | wb | w | . | . | . | . | . | w | w |
| 7 | . | . | . | . | w | w | . | . | b | b | tb | wb | wb | . | . | . | . | . | w | w |
| 8 | . | . | . | . | w | w | . | . | . | . | tb | wb | wb | . | . | . | . | . | w | w |
| 9 | . | . | . | . | w | w | . | . | . | . | t | wb | wb | b | b | . | . | . | w | w |
| 10 | . | . | . | . | w | w | . | . | . | . | t | w | w | b | b | b | . | . | w | w |
| 11 | . | . | . | . | w | w | . | . | . | . | t | w | w | . | b | b | b | b | wb | w |
| 12 | . | . | . | . | w | w | . | . | . | . | t | w | w | . | . | . | b | b | w | w |
| 13 | . | . | . | . | w | w | . | . | . | . | t | w | w | . | . | . | . | . | wb | wb |

`N` is 2026-09-11 and every row is `t` there, which is the Δ moving the *column* reference. `H`/`I`,
`O`/`P` and `V`/`W` are the three weekends. The bar runs are the twelve tasks, each starting where
`B` says and running `C` days, which is the Δ moving *both* axes. The overlaps — `wb` wherever a bar
crosses a weekend, `tb` wherever one crosses the today line — are what §3's priority walk and §6's
first-claim rule have to resolve, and a fixture without them would not tell a correct implementation
from one that took the last matching rule instead of the first.

**The composed fill follows from the grid by FS-04's own rules and is not a second measurement:** a
cell showing `t` takes the red fill and nothing else, because the today rule carries `stopIfTrue`
(§3); otherwise the first rule in priority order that matched claims `fill` and later rules cannot
re-claim it (§6 step 2), so `w` beats `b` wherever both are true. `ExpressionGanttFixtureTests`
derives the grid from the committed helper cells and holds it against this table, so the table cannot
drift from the bytes.

### The two-area rule

`=D15=1` over `D15:W15 D17:W17` is one rule with two areas and a relative reference, which is exactly
what FS-04 **Open 42** records as undecided: "the first area's top-left cell" and "the top-left cell
of the area the cell is in" are two different anchors, and over the second area they name different
cells. Rows 15 and 17 hold complementary alternating values (`1,0,1,0…` and `0,1,0,1…`) so the two
readings paint **disjoint** sets over `D17:W17`:

| reading | painted over `D17:W17` |
|---|---|
| first area's top-left (`D15`) — **Open 42's documented fallback** | `E G I K M O Q S U W` |
| the area's own top-left (`D17`) | `D F H J L N P R T V` |

`Z15:AS17` holds Excel's values for the **fallback** reading as this rule's result, and no helper
cell is labelled with the other one. Both readings are still derivable from these bytes, and that is
a strength rather than a gap: the block was filled from `Z15`, so its own first row is row 15's
values — exactly what the area's-own-top-left reading paints over `D17:W17`. One file can therefore
tell Open 42's two answers apart, which is the whole reason the two rows hold complementary values;
`ExpressionGanttFixtureTests` derives both out of the package and pins each one's mask, so neither
can drift. **This fixture's expectation for this rule is the fallback's set, because that is what
FS-04 documents — not because anything measured it.** Open 42's own probe, which reads
`Range.DisplayFormat.Interior` off desktop Excel, is what would turn it into a measurement, and it
is queued to the RE-1143 rig with the rest. `Z16:AS16` is the intermediate row of
that fill and belongs to no rule; row 16 is empty, so it reads `FALSE` throughout.

One more thing this rule pins today, and it is not obvious: **W2502's location for a multi-area rule
names the first area alone** — `Gantt!D15:W15`, not both areas and not a union. That is what the
current build does and the guard records it as such.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.936**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.853**. What is missing is the rules whose condition or
threshold is a formula: a build from source has no native formula library (FS-11 §2.7), each such rule
is reported as not evaluated, W2502, and nothing of it is drawn. With the text the box is 0.726: the
letters are Carlito's and not Calibri's.

## Rebuilding

```bash
pwsh -File tools/oracle-probe/fs04-expression-fixtures.ps1 -Verb author   # needs desktop Excel
dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/CF/expression-gantt/input.xlsx
```

**Re-authoring is not idempotent and is not a tidy-up.** An Excel save embeds the build, the save
timestamp and the authoring identity, so the bytes change even when nothing in the workbook does —
which fails `fixture-verdicts check` with `XLV032` until a human re-probes and confirms the verdict
still holds. Hand-editing the hash instead is banned for the reason `spec/fixtures/README.md` §4
gives. Re-author only to change what the fixture *is*, and when you do, re-run `-Verb verify`: the
match grid above moves with the bytes and the guard compares the two.

## What the real engine answers — measured at the seam (RE-1186)

RE-1153's acceptance phase built the shim, composed
`RecalcCfExpressionEvaluator` over a live `NativeRecalcEngine` and drove `CfEvaluator` over these
committed bytes at `--reference-date 2026-09-11`. The measurement is pinned in the native lane, in
`native/tests/Rendlio.Recalc.Native.Tests/CfFixtureEngineTests.cs`, which runs under
`pwsh -File tools/recalc-shim/build.ps1 && dotnet test native/native.sln` and nowhere else — an
assertion needing the library present may not live in a `rendlio.sln` assembly. The engine is
`Formualizer 0.9.3` and the profile is the certified `scopes.formatting` of
`spec/recalc-profile-v1.yaml`.

Measured, over the four rules this workbook states: **no W2502 at all**, `F-CF-expression`
`rendered` with count 4, `prepared` 4 and `refused` 0. The today rule paints column `N` — the
2026-09-11 column — for every one of the twelve task rows, which is the Δ moving the *column*
reference; `H2` and `I2` take the first weekend and `G2` takes nothing, which is the match grid
above rather than a rectangle. So a real engine agrees with the helper block, which is the one thing
the fake beside it could never say.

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

# CF/expression-gantt

## Intent

FS-04 §5.11 over a real template rather than a one-line probe: a twelve-task, twenty-day Gantt whose
whole picture is drawn by three `expression` rules, plus one rule over two areas.

`Gantt!D1:W1` holds twenty day serials — 2026-09-01 … 2026-09-20, as **values**, not formulas, so the
header is not a function of anyone's clock. `B` holds each task's start date and `C` its duration in
days. Three rules cover `D2:W13`, in this priority order:

| priority | type | formula | dxf fill | `stopIfTrue` |
|---|---|---|---|---|
| 1 | `expression` | `=D$1=today` | red | **yes** |
| 2 | `expression` | `=WEEKDAY(D$1,2)>5` | grey | no |
| 3 | `expression` | `=AND(D$1>=$B2,D$1<$B2+$C2)` | blue | no |

A fourth `expression` rule at priority 4, `=D15=1` with a green fill, covers `D15:W15 D17:W17` —
**one** rule over **two** areas, with a fully relative formula; see "The two-area rule" below.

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
   | `Z15:AS17` | `=D15=1` | the two-area rule, counted from `D15` |

   Each block was filled from its top-left cell, so the shift from one helper cell to the next is
   Excel's own relative-reference rule — the same shift FS-04 §5.1 states as Δ — and the saved
   package carries Excel's computed `TRUE`/`FALSE` in the `<v>` of every one of them. **The expected
   highlight set is read off those cached values.** Excel computed them; Rendlio only reads them
   (FS-11 §2.1).

   `tools/oracle-probe/fs04-expression-fixtures.ps1 -Verb verify` re-derives the tables below from
   the committed bytes and cross-checks every helper cell against the rule formula it stands for,
   re-anchored by Δ. It needs no Excel, so the check runs anywhere.

**What Excel paints** was read later, off `Range.DisplayFormat` in Excel 16.0.20625 on 2026-12-29,
cell by cell and one rule at a time: the weekend rule, the bar rule and the two-area rule paint the cells
their helper blocks say. The today rule painted nothing, because that day is not in the header.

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

## Expectation

| run | what is expected | asserted by |
|---|---|---|
| without the formula library | **W2502 ×4**, one per rule, each reading `CF expression not evaluated (engine unavailable: …); rule not applied`; `F-CF-expression` `unsupported`, count 4, at the four rules' locations; no cell claims a facet from any of them | `tests/Rendlio.Layout.Tests/ExpressionGanttFixtureTests.cs` |
| with a stand-in that looks its answers up in the helper block | the match grid below: the highlight set, the `stopIfTrue` truncation, the facet claiming, one prepare per rule at its own anchor and one pass per rule over its whole cell list | `tests/Rendlio.Layout.Tests/ExpressionGanttEvaluatedTests.cs` |
| with the library, at `--reference-date 2026-09-11` | **no W2502**, `F-CF-expression` `rendered` ×4 in `diagnose` mode, and the match grid | `CfFixtureEngineTests`, `GanttParityTests` and, through `convert` and `diagnose` as they ship, `ConversionTests` in `native/tests/Rendlio.Recalc.Native.Tests` |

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

`=D15=1` over `D15:W15 D17:W17` is one rule with two areas and a relative reference. FS-04 §5.1
counts every cell from the top-left cell of both areas together, `D15`; counting each area from its own
corner is the other reading one might take. Rows 15 and 17 hold complementary alternating values
(`1,0,1,0…` and `0,1,0,1…`), so the two paint **disjoint** sets over `D17:W17`:

| counted from | painted over `D17:W17` |
|---|---|
| `D15`, the corner of both areas — **what Excel paints** | `E G I K M O Q S U W` |
| `D17`, the area's own corner | `D F H J L N P R T V` |

`Z15:AS17` holds Excel's values for the first reading as this rule's result. The block was filled from
`Z15`, so its own first row is row 15's values, which is what the other reading would paint over
`D17:W17`: one file tells the two apart, and `ExpressionGanttFixtureTests` derives both out of the
package. `Z16:AS16` is the intermediate row of that fill and belongs to no rule; row 16 is empty, so it
reads `FALSE` throughout.

One more thing this rule pins, and it is not obvious: **W2502's location for a multi-area rule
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

**The expectation above is about runs that compose no formula engine**, which is what every suite of
`rendlio.sln` does: the library is no part of a checkout, and a verdict there may not turn on whether
somebody built one. `ConversionTests`, in the same lane, runs the shipped pipelines with the library
loaded.

# CF/cellis-computed

## Intent

FS-04 §5.1's **computed operands**, as amended — the paragraph that stopped refusing an operand
outside the literal grammar and started evaluating it:

> *An operand outside that grammar is not refused: it is a formula, and the engine evaluates it.
> FS-01's parse front classifies such a `<formula>` child `CfOperandKind.Expression` and keeps its
> text verbatim; this section prepares it once per rule and evaluates it per cell at the anchor and
> Δ rule below, exactly as §5.11 does for an `expression` rule's own formula and through the same
> engine (FS-11 §2.7). The engine's typed result enters `cmp(a, b)` below **as a literal of that
> class would**.*

Seven rules, one per column, each stating one of the operand shapes the section names. One rule per
column for the reason `CF/open-1-mixed-type-ordering` gives: overlapping matches would compose by
§6's facet rules and priority, and a cell's resolved fill would stop saying which rule matched it.
Every rule has a `dxf` of its own, so the fill **is** the rule's name.

### The sources

| cell | value | what reads it |
|---|---|---|
| `A1` | the number `7` | `INDIRECT("A1")` |
| `A2:A7` | `ab`, `abcd`, `xyz`, `wxyz!`, `q`, `abcdef` | `LEN(A2)>3` and its Δ shifts |
| `B1` | the number `6` | `$B$1` at every row, and `B1` at the first |
| `B2:B6` | `1`, `9`, `2`, `8`, `3` | what the Δ shift of `B1*2` walks onto |
| `Sheet2!A1` | the number `30` | the sheet-qualified operand |

`B2:B6` is deliberately **not monotone**: a front that shifted by the wrong Δ lands on a different
number rather than on a neighbouring one.

### The rules

Each rule's `@sqref` is its own column, rows 2–7, so its anchor — §5.1's "top-left cell of the FIRST
range in sqref" — is that column's row 2.

| col | `@operator` | operands | the shape it states |
|---|---|---|---|
| `C` | `greaterThan` | `$B$1*2` | absolute arithmetic: one operand value for all six cells |
| `D` | `greaterThan` | `B1*2` | **relative** — §5.1's Δ rule, one operand value per cell |
| `E` | `lessThan` | `TODAY()+7` | the clock binding (FS-11 §2.7) |
| `F` | `equal` | `LEN(A2)>3` | a **Boolean**-valued operand into `cmp` |
| `G` | `greaterThan` | `Sheet2!$A$1` | sheet-qualified — FS-04 Open 10 (b) superseded for an `Expression`-kind operand |
| `H` | `between` | `10` **and** `$B$1*4` | one literal and one computed operand in one rule |
| `I` | `greaterThan` | `INDIRECT("A1")` | the one operand the `formatting` profile refuses |

`H` is the only rule that mixes the two operand kinds, and it is what makes §5.1's "the operator's
arity is untouched: `between` reads two operands whatever each one is, and both are resolved before
either is compared" something the fixture can fail.

### The value classes

Every column holds all five of §5.1's classes at the same six rows, so a coercion row that moved
would move in every column at once:

| row | class | `C`, `D`, `E`, `G`, `H`, `I` | `F` |
|---|---|---|---|
| 2 | Number | a number below or above the operand | `FALSE` |
| 3 | Number | the other side of it | `TRUE` |
| 4 | Text | an inline string | an inline string |
| 5 | Boolean | `TRUE`/`FALSE` | the number `1` |
| 6 | Error | one of FS-04 §2's nine literals — six distinct over the seven columns, `C` and `D` sharing `#DIV/0!` | `#VALUE!` |
| 7 | Blank | **no cell at all** — FS-01 §4.1 makes a cell that is not there Blank | — |

Column `F` trades row 3's second Number for a second Boolean and row 5's Boolean for a Number,
because its operand is the Boolean-valued one and `equal` is class-strict: a Boolean cell on each
side of the operand's own answer is what makes that rule falsifiable, and the Number at row 5 is
what shows the class-strictness.

## The helper block — Excel's arithmetic, in the workbook

`C12:I17` holds, **as values desktop Excel computed and saved**, what each rule's computed operand
resolves to at each of its six cells. The rule is `helper = subject + 10 rows`: the operand value
for `D5` is in `D15`.

| col | helper formula | value at rows 2…7 |
|---|---|---|
| `C` | `$B$1*2` | 12, 12, 12, 12, 12, 12 |
| `D` | `B1*2`, `B2*2`, `B3*2`, `B4*2`, `B5*2`, `B6*2` | 12, 2, 18, 4, 16, 6 |
| `E` | `DATE(2026,9,18)` | 46283 ×6 |
| `F` | `LEN(A2)>3` … `LEN(A7)>3` | `FALSE`, `TRUE`, `FALSE`, `TRUE`, `FALSE`, `TRUE` |
| `G` | `Sheet2!$A$1` | 30 ×6 |
| `H` | `$B$1*4` | 24 ×6 |
| `I` | `INDIRECT("A1")` | 7 ×6 |

**Column `E` states `DATE(2026,9,18)` and not `TODAY()+7`**, deliberately. A helper stating the
volatile call would have recorded the day its author sat down; this one is the same 46283 whenever
the file is saved, and it is the value `TODAY()+7` takes **at the reference date this fixture is run
with**. Run it `--reference-date 2026-09-11` — serial 46276, and 46276 + 7 = 46283. The reference
date is not in the workbook, because §5.7 and FS-11 §2.7 resolve the clock from the run's options;
every test that reads this fixture passes it in, and one that forgot to would silently be asserting
against the deterministic default.

**Why the block is here at all.** It is what makes the three milestones below honest against one
another, and each of them reads it for a different reason:

- at **RE-1153 phase 3d** the layout front's injected fake looks operand values up in it, and never
  parses or computes a formula;
- at **phase 2a-ii** (the native adapter) and **phase 3e** (the profile certification) the engine's
  own answers are measured against it;
- at **phase 3f** the rendered result is compared with it.

A number in it that nobody measured would make all three of those agree about the wrong thing.

## Ground truth

FS-04 §5.1 as amended, plus the Excel-saved helper values above. The assertions are
`tests/Rendlio.Layout.Tests/CellIsComputedFixtureTests.cs`.

### What desktop Excel does with these bytes

Measured on **Excel 16.0 build 20326** by opening the committed workbook read-only and reading
`Range.DisplayFormat.Interior.Color` — Excel's own resolved formatting — over `C2:I7`. Each rule's
`dxf` is a distinct fill, so a highlighted cell names the rule that highlighted it:

| rule | operand value(s) | cells Excel highlights |
|---|---|---|
| `C` `>$B$1*2` | 12 | `C2`, `C4`, `C5` |
| `D` `>B1*2` | 12, 2, 18, 4, 16, 6 | `D2`, `D3`, `D4`, `D5` |
| `E` `<TODAY()+7` | 46283 | `E2`, `E7` |
| `F` `=LEN(A2)>3` | `FALSE`, `TRUE`, `FALSE`, `TRUE`, `FALSE`, `TRUE` | `F2`, `F3` |
| `G` `>Sheet2!$A$1` | 30 | `G2`, `G4`, `G5` |
| `H` `between 10, $B$1*4` | 10 and 24 | `H2` |
| `I` `>INDIRECT("A1")` | 7 | `I3`, `I4`, `I5` |

All **forty-two** readings agree with §5.1 as written — the Δ shift, the mixed-class ranking
`Number < Text < Boolean`, the blank coercions (`E7` matches because a blank cell is Number 0
against a Number operand; `H7` does not, because 0 is outside 10…24), the class-strict `equal` in
column `F`, and "Error in cell: never matches" on every row 6. That is a corroboration of the
section, not a resolution of anything open in it: the reading was taken on a dev box at one build,
so it stands beside Opens 1–8's evidence rather than above it.

**One reading here is load-bearing for column `I` and is easy to misread.** Excel evaluates
`INDIRECT("A1")` perfectly well and highlights three cells for it. The refusal this fixture expects
at every milestone below is therefore **not** a statement about Excel: it is FS-11 §3.4's, a
function outside the `formatting` scope of the supported profile. The helper records the value all
the same, because a helper that recorded nothing would suggest it was unknowable.

## Provenance

**The shapes were read off desktop Excel before they were written.** Excel 16.0 build 20326 was
driven through the object model to author each of these operand shapes, and the saved package
unpacked: Excel writes a computed `cellIs` operand as a plain `<formula>` child holding the text
**without** a leading `=` — `<formula>$B$1*2</formula>`, `<formula>INDIRECT("A1")</formula>`,
`<formula>Sheet2!$A$1</formula>` — which is the spelling this workbook uses.

The committed bytes are then written by `tests/Rendlio.Ooxml.Tests/CfFixtures.Formula.cs`
(`CfFixtures.CellIsComputed`), packed **stored** so they are a function of their content and not of
the runtime that packed them (`spec/fixtures/README.md` §4). No theme part, and every colour an
explicit `@rgb`, for the reason `spec/fixtures/README.md` §3 gives.

This workbook declares **two** sheets, and it has to: §5.1's sheet-qualified operand names a sheet,
and a workbook stating one sheet gives it nothing to name. `Sheet2` holds one cell and no rule.
It is one of two CF fixtures that declare a second sheet — `CF/defined-name-today` is the other,
for the analogous reason that a sheet-scoped defined name needs a sheet to scope it to.

## Excel verdict: opens

Observed, not assumed — see `spec/excel-verdicts.json`. An ordinary workbook: every rule states a
`@type`, a `@priority` and an `@operator`, every `@dxfId` addresses a record the styles part
supplies, `sheetData` is in row order, and the six error literals used here are among the ones this
Excel loads from a cached `t="e"` cell (`spec/fixtures/CF/blanks-errors/README.md` records the two
it does not).

## Expectation at this milestone

This fixture's expectation **moves twice**, and the two moves belong to two different phases of
RE-1153. Nothing below is a guess about a third.

### At phase 3d — what is asserted today

§5.1's grammar has stopped being a refusal: "an operand outside that grammar is not refused: it is a
formula, and the engine evaluates it". The seam exists and the conversion host composes one per run,
so every one of these seven operands goes to FS-11 §2.7's preflight — which refuses on its **first**
cause, because no `IRecalcEngine` instance was produced at this phase's merge point and the
construct-specific rows are unreachable behind it. So all seven rules are still refused whole, before
any cell is looked at, and what moved is the code and the wording:

- one **W2502** per rule, stating its cause **alone** — an unavailable engine "belongs to the rule as
  a whole" (§5.11), so no operand is quoted. The code is settled by FS-04's Warning-codes table,
  under *"Which code a refused computed operand draws, and why it is W2502"*, and is not this
  fixture's to choose;
- one `unsupported` occurrence per rule against **`F-CF-cellis-expr`**, detail
  `CfCellIs.ExpressionOperandDetail`;
- no rule matches any cell, claims any facet or truncates anybody's candidate list;
- `F-CF-cellis` is not counted at all: no rule here is broken on its operand *count*, so §5.1's
  arity paragraph never fires.

Two further claims are asserted against an **injected fake** that looks values up in this fixture's
helper block and never parses or computes a formula:

- the **per-formula** shape of `{reason}` — a cause belonging to one operand reads
  `operand '$B$1*4': {cause}`, naming for column `H` the first operand in document order the grammar
  does not admit and not the literal `10` that precedes it (FS-04 §5.11's own worked example of that
  shape is `operand '=INDIRECT("A1")': function INDIRECT is outside the formatting profile`);
- the **request shape** §5.1's Δ rests on — one prepare per computed operand at its rule's own
  anchor, and an evaluation naming the cell being asked about with the origin unmoved, so the
  re-anchoring is the engine's and never a rewrite of this module's. The shape asserted here is the
  single-cell one — `ICfExpressionEvaluator.EvaluateAt`; FS-11 §2.7 (b)'s pass asks through
  `Evaluate`, once per rule with the rule's whole cell list, and `CF/expression-budget` is where both
  shapes are measured side by side. Column `D`'s operand is the one that makes it
  measurable: `B1*2` is relative on both parts and the helper block records six different values for
  it, so a front that asked once at the anchor would paint one of the six everywhere.

Any assertion that needs the native library present belongs in the native lane
(`native/native.sln`), never in a `rendlio.sln` assembly.

### At phase 3f — the join of the layout front and the certified profile

The refusals are gone for the six rules whose functions the profile certifies, the highlights are
the ones the table above records for desktop Excel, and `F-CF-cellis-expr` counts `rendered` once
per rule that ran. Column `I` stays refused, with the profile named in `{reason}` — see the reading
above.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.993**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.863**. What is missing is the rules whose condition or
threshold is a formula: a build from source has no native formula library (FS-11 §2.7), each such rule
is reported as not evaluated, W2502, and nothing of it is drawn. With the text the box is 0.963: the
letters are Carlito's and not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.

## What the real engine answers — measured at the seam (RE-1186)

RE-1153's acceptance phase built the shim, composed
`RecalcCfExpressionEvaluator` over a live `NativeRecalcEngine` and drove `CfEvaluator` over these
committed bytes at `--reference-date 2026-09-11`. The measurement is pinned in the native lane, in
`native/tests/Rendlio.Recalc.Native.Tests/CfFixtureEngineTests.cs`, which runs under
`pwsh -File tools/recalc-shim/build.ps1 && dotnet test native/native.sln` and nowhere else — an
assertion needing the library present may not live in a `rendlio.sln` assembly. The engine is
`Formualizer 0.9.3` and the profile is the certified `scopes.formatting` of
`spec/recalc-profile-v1.yaml`.

Measured, over the seven computed operands: `F-CF-cellis-expr` `rendered` six times and
`unsupported` once, with a **single** W2502 whose text is
`CF expression not evaluated (operand 'INDIRECT("A1")': function INDIRECT is on the
excluded-by-design list); rule not applied` — FS-04 §5.11's per-formula `{reason}` shape, from a real
preflight rather than a stand-in, naming the operand the cause belongs to.

Column `D`'s operand is `B1*2`, relative on both parts, and the painted set is `D2`…`D5` with `D6`
untouched: the Δ moves per cell, so a front that asked once at the rule's anchor and reused the
answer would paint the whole block or none of it.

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

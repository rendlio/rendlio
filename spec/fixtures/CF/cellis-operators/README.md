# CF/cellis-operators

## Intent

FS-04 §5.1's eight `cellIs` operators — `lessThan`, `lessThanOrEqual`, `equal`, `notEqual`,
`greaterThanOrEqual`, `greaterThan`, `between`, `notBetween` — once against each of the three
literal operand classes the section's grammar admits, plus the computed operand it sends to the
engine instead.

Four blocks. The first three each state all eight operators; the fourth is the refusal case and
states two rules. **No rule anywhere carries `stopIfTrue`**, so every cell runs its block's whole
list and the set of priorities that matched it is the answer to all eight questions at once.
Priorities are blocked by column, so a matched list names its own column:

| block | cells | operand | priorities |
|---|---|---|---|
| numbers | `A1:A7` = 1…7 | `4`, and `3`…`5` for the pair | 1–8 |
| strings | `B1:B5` = `apple`, `banana`, `cherry`, `BANANA`, `""` | `"banana"`, and `"apple"`…`"banana"` | 11–18 |
| booleans | `C1:C2` = FALSE, TRUE | `TRUE`, and `FALSE`…`TRUE` | 21–28 |
| refusal | `D1:D3` = 1, 2, 3 | `SUM(A1:A2)` at priority 31, an ordinary `>= 1` at 32 | 31–32 |

The string block carries **`BANANA` beside `banana`**. §5.1 compares text "after Unicode simple case
folding (culture-invariant)", so those two rows must produce identical matched lists — a comparison
that folded nothing would still pass six of the ten string cells, and this is the pair that
separates them. `B5` is an empty inline string, the smallest value the ordering operators have
anything to say about.

## Ground truth

FS-04 §5.1's operator list and comparison table, and FS-04 Scope's row *"cellIs operands outside
§5.1's grammar: functions, arithmetic, or a sheet-qualified reference → In — evaluated through the
external engine (FS-11 §2.7); refused and reported per rule when the engine cannot evaluate one"*.
Targeted assertions in `tests/Rendlio.Layout.Tests/CellIsOperatorsFixtureTests.cs`.

§5.1's grammar has stopped being a refusal — "an operand outside that grammar is not refused: it is
a formula, and the engine evaluates it" — so `SUM(A1:A2)` in column D goes to FS-11 §2.7's per-rule
preflight rather than being turned away for its shape. **The runs below compose no formula engine at
all**, so that preflight refuses on its **first** cause, and the rule at priority 31 is still
refused whole, before any cell of `D1:D3` is looked at. That refusal is what this fixture asserts
below.

*Since RE-1460 that is a statement about these runs and no longer about the build.*
`RecalcCfExpressionEvaluator.Create` composes FS-11 §4's native adapter whenever its caller supplies
no factory, so both shipped pipelines probe FS-11 §5.3's `runtimes/<rid>/native/` and a staged
library reaches them. `CellIsOperatorsFixtureTests` passes no `ICfExpressionEvaluator` to `CfRun.Of`,
so its runs take `CfUnavailableExpressionEvaluator` whatever is on disk — and on the shipped path
`artifacts/native/` is git-ignored, which is what keeps the absent library the ordinary case there
too.

What the seam moved is the code and the wording, not the disposition. The code is **W2502**, settled
by FS-04's Warning-codes table under *"Which code a refused computed operand draws, and why it is
W2502"* and not this fixture's to choose; **W2501 cannot take the case**, because its sentence
states a *cause* — the operand "is not a literal or a single-cell reference" — which after the
amendment is no longer a cause of anything. The wording is `{reason}`'s, and a cause that belongs to
the rule as a whole is stated **alone**, "because naming a construct would suggest the others were
fine" (§5.11) — so on an engine-less run **no operand is quoted** and nothing here prints
`SUM(A1:A2)`. The per-operand shape `operand '…': {cause}` is reachable only through an injected
evaluator, and is asserted that way below.

**The change that flips this fixture is the engine itself:** `SUM` is on none of FS-11 §3.4's
excluded-by-design lists, and RE-1153 phase 3e has since certified it into the `formatting` scope of
`spec/recalc-profile-v1.yaml` — the scope was empty when this paragraph was first written and is
not now. What is left is a run that composes the shipped evaluator over a staged library; then the
operand is evaluated, column D's two rules both run, and `F-CF-cellis-expr` counts `rendered` rather
than `unsupported`.

**Gate G1's second criterion is pass/fail on column D** — URS §2 requires the compat report to
"correctly flag 100% of deliberately-unsupported fixtures" — so the three halves of that claim are
asserted separately: **W2502** fires with FS-04's own wording and states its cause alone,
`F-CF-cellis-expr` is counted `unsupported` against its registered id with a location, and the rule
applies nothing.

Column D's priorities are the point. The refused rule sits at **31** with a dxf claiming
`font.bold` and `fill`, ahead of an ordinary rule at **32** claiming `font.italic` and
`font.color`. An implementation that evaluated `SUM(A1:A2)` would claim first and leave the second
rule nothing; one that dropped the rule silently would produce this exact claim set and no warning.
Both are visible, and only one assertion set passes.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.CellIsOperators`). No theme part, for the reason `spec/fixtures/README.md` §3 gives.
The `styles.xml` is the five-`dxf` table the other CF evaluation fixtures share, which between them
cover all eleven of FS-04 §6's facets exactly once.

## Excel verdict: opens

Observed, not assumed — see `spec/excel-verdicts.json` for the run and the build. Nothing in this
package is meant to be refused: every rule states a `@type`, a `@priority` and an `@operator`, the
one construct `PARSE/cf-blocks-parse` measured Excel refusing on a `cellIs` rule
(the unpublished oracle-probe record cf-blocks-parse-refusal §4.3), and every `@dxfId` addresses a
record the styles part supplies. The function operand is ordinary Excel markup — it is unsupported
by *Rendlio Sheets at M1*, not by Excel.

## Expectation at this milestone

- The sheet's rules come back as 8 + 8 + 8 + 2 `cellIs` rules in that priority order.
- Numbers, strings and booleans match per §5.1's comparison table; `B2` and `B4` match identically.
- **W2502** fires **once** — not once per cell of `D1:D3` — with FS-04's wording, stating its cause
  alone and quoting no operand; **no W2501** anywhere on this workbook.
- Through an **injected** evaluator refusing `SUM(A1:A2)` with a cause of its own, the same
  `{reason}` takes the per-operand shape instead — `operand 'SUM(A1:A2)': {cause}` — which is the
  form §5.11 spells out and which no engine-less run can reach.
- `F-CF-cellis-expr` is recorded `unsupported`, count 1, located at `Ops!D1:D3`.
- `D1:D3` claim `font.italic` and `font.color` from priority 32 and nothing from 31.
- `F-CF-cellis` records **no** `unsupported` occurrence: no rule here is broken on its operand
  *count*, so §5.1's arity paragraph never fires.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.994**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.907**. The rest is the weight of the borders, 0.75 pt
here and 0.96 in Excel (FS-03 §9.2), which is not conditional formatting's own. With the text the box
is 0.865: the letters are Carlito's and not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.

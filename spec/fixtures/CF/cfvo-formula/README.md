# CF/cfvo-formula

## Intent

FS-04 §4's **`formula` cfvo**, on each of the three rule types that reads a threshold:

> *A `formula` cfvo is evaluated, once per rule. Text that parses as a bare numeric literal is that
> number and nothing is evaluated … Anything else is a formula: §2's `Cfvo.Formula` carries it, and
> this module prepares it once per rule and evaluates it **once**, at §5.11's origin … Once, and not
> per cell, because a cfvo is a property of the rule's scale rather than of a cell.*

Four blocks, one rule each, over one sheet.

| block | rule | thresholds | what it states |
|---|---|---|---|
| `C2:C10` | `dataBar` | `formula $B$1`, `formula MAX($A$2:$A$20)/2` | the **twinned** case: the classic pair *and* an `x14:dataBar` whose own pair states `xm:f` |
| `D2:D10` | `colorScale` (3) | `min`, `formula $B$1*3`, `max` | a formula **midpoint**, twinless |
| `E2:E10` | `iconSet` | `percent 0`, `formula $B$1`, `formula $B$1*2` | formula thresholds on the walk §5.10 reads, twinless |
| `F2:F10` | `dataBar` | `formula A2`, `max` | **FS-04 Open 44** — a relative reference in a threshold resolved once per rule |

`D` and `E` are twinless because **Excel writes no x14 twin for a `colorScale` or an `iconSet`** —
measured, see Provenance — so they are the blocks that carry §4's "evaluated, once per rule" with
Open 13 out of the way. `C` is the block where the two carriers state the same two thresholds and
the question is which one is read.

### The sources

| cells | value | what reads it |
|---|---|---|
| `B1` | the number `4` | every `$B$1` in every threshold |
| `A2:A20` | `1`…`19` | `MAX($A$2:$A$20)/2`, so that threshold is **9.5** |
| `C2:C10` | `0, 2, 4, … 16` | the twinned bar's own domain |
| `D2:D10` | `0, 3, 6, … 24` | the colour scale's |
| `E2:E10` | `0, 2, 4, … 16` | the icon set's |
| `F2:F10` | `0, 2, 4, … 16` | Open 44's bar |

`MAX($A$2:$A$20)/2` is **9.5** on purpose: not an integer, and not a value any cell in any rule's
own range holds, so a threshold read off the wrong column or rounded lands somewhere visible. The
colour scale's domain climbs by 3 where the other three climb by 2, for the same reason.

## The helper block — Excel's arithmetic, in the workbook

Rows 12–13, in the column of the rule whose threshold each one records, so the mapping needs no key.
Every value was computed by desktop Excel over these same sources and read back through the object
model; nothing here is this fixture's own arithmetic.

| cell | formula | Excel's value | the threshold it is |
|---|---|---|---|
| `C12` | `$B$1` | `4` | the twinned bar's barMin |
| `C13` | `MAX($A$2:$A$20)/2` | `9.5` | the twinned bar's barMax |
| `D12` | `$B$1*3` | `12` | the colour scale's midpoint |
| `E12` | `$B$1` | `4` | the icon set's `t1` |
| `E13` | `$B$1*2` | `8` | the icon set's `t2` |
| `F12` | `A2` | `1` | what Open 44's relative reference takes **at §5.11's origin** |

Both rows are outside every rule's `@sqref`, so no helper value takes part in any rule's own
statistics. `F12` is typed rather than filled, so the reference it stores is the operand's own text.

**Why the block is here at all.** It is what makes the milestones below honest against one another:
at **RE-1153 phase 3d** the layout front's injected fake looks thresholds up in it and never parses
or computes a formula; at **phase 2a-ii** and **phase 3e** the engine's own answers are measured
against it; at **phase 3f** the rendered bars, ramp and icon walk are compared with it.

## Ground truth

FS-04 §4's `formula` paragraph and its Open 44 paragraph, §5.8, §5.9 and §5.10 for what each rule
does with a resolved threshold, and the Excel-saved helper values above. The assertions are
`tests/Rendlio.Layout.Tests/CfvoFormulaFixtureTests.cs`.

## Provenance

**Every shape here was read off desktop Excel before it was written.** Excel 16.0 build 20326 was
driven through the object model — a data bar's `MinPoint.Modify` at `xlConditionValueFormula`, and a
`ColorScaleCriterion` and an `IconCriterion` set to the same type — and the saved package unpacked.
Three readings decide this workbook's markup:

1. **A formula threshold on a data bar is written twice.** Excel emits the classic carrier *and* the
   x14 one, with no leading `=` in either:

   ```xml
   <dataBar><cfvo type="formula" val="$B$1"/><cfvo type="formula" val="MAX($A$2:$A$20)/2"/><color rgb="FF638EC6"/></dataBar>
   ```
   ```xml
   <x14:dataBar minLength="0" maxLength="100" negativeBarColorSameAsPositive="1" axisPosition="none">
     <x14:cfvo type="formula"><xm:f>$B$1</xm:f></x14:cfvo>
     <x14:cfvo type="formula"><xm:f>MAX($A$2:$A$20)/2</xm:f></x14:cfvo>
   </x14:dataBar>
   ```

   Block `C` is that, element for element, with this fixture's own twin GUID in place of the one
   Excel minted for the measurement session — the id is the twin *key* (FS-04 §1, Open 10 (c)) and
   nothing about it is a reading of Excel.

2. **A `colorScale` and an `iconSet` get the classic carrier and no x14 twin at all** — Excel wrote
   `<cfvo type="formula" val="$B$1*3"/>` inside `<colorScale>` and `<cfvo type="formula" val="$B$1"/>`
   inside `<iconSet>`, and emitted no `x14:conditionalFormatting` for either rule. Blocks `D` and `E`
   are those.

3. **Excel refuses to author a relative reference in a formula cfvo.**
   `MinPoint.Modify(xlConditionValueFormula, "=D2")` fails with `0x800A03EC` and the threshold falls
   back to `type="formula" val="0"`. Block `F` is therefore **hand-authored**, exactly as
   `CF/data-bar-classic-defaults`' twinless bar is and for the same reason: the shape is one FS-04
   has a rule about and Excel's own writer will not produce. That is a reading about the **authoring**
   path only — what Excel does *reading* a file that already states one is Open 44's own question,
   and the probe that answers it is `CF/open-13-x14-cfvo-twin`'s sibling concern, not this file's.
   What was measured here: desktop Excel **opens** these committed bytes and loads all four rules,
   block `F` included.

The committed bytes are written by `tests/Rendlio.Ooxml.Tests/CfFixtures.Formula.cs`
(`CfFixtures.CfvoFormula`), packed **stored** so they are a function of their content and not of the
runtime that packed them (`spec/fixtures/README.md` §4). No theme part, and every colour an explicit
`@rgb`, for the reason `spec/fixtures/README.md` §3 gives.

## Excel verdict: opens

Observed, not assumed — see `spec/excel-verdicts.json`. Excel loads all four rules and recalculates
every helper cell to the value committed in it.

## Expectation at this milestone

This fixture's expectation **moves twice**, and the two moves belong to two different phases of
RE-1153. Nothing below is a guess about a third.

### At phase 3d — what is asserted today

The seam exists and nothing is composed behind it, so §4 hands each of the five **absolute**
thresholds to FS-11 §2.7's preflight and each is refused there; the one carrying a relative
reference never reaches an engine at all. All four rules are **not applied**. The exact shape is
asserted in `CfvoFormulaFixtureTests` and is worth reading carefully, because two things about it do
not follow from §4 alone: what the twinned block `C` does, and which of the two codes each block
draws.

*Since RE-1460 that is a statement about these runs and no longer about the build.* The shipped
pipelines compose FS-11 §4's native adapter and probe §5.3's `runtimes/<rid>/native/`, so a staged
library reaches them. Neither run this section is taken from goes near that: `CfvoFormulaFixtureTests`
passes no `ICfExpressionEvaluator` to `CfRun.Of`, and `CfExpressionConversionTests` — which converts
this workbook end to end — states `RecalcEngineSources.None`. Both are FS-11 §2.7 (g) case 1 by
construction, on any box.

**Three W2502s and one W2501** — the preflight's cadence is **once per rule** ("a formula §5.11's
preflight refuses is W2502, once per rule"), so blocks `C` and `E` state two refused thresholds each
and owe one warning each:

| # | code | subject | location | which block |
|---|---|---|---|---|
| 1 | W2502 | *(the cause alone)* | `C2:C10` | `C`, whose formula pair is its whole pair |
| 2 | W2502 | *(the cause alone)* | `D2:D10` | `D`, whose first value object is a `min` |
| 3 | W2502 | *(the cause alone)* | `E2:E10` | `E`, whose first is `percent 0` |
| 4 | W2501 | `cfvo 1 (formula)` | `F2:F10` | `F`, Open 44's relative reference |

The cause is stated **alone** on all three W2502s because it is the engine's absence, which §5.11
says "belongs to the rule as a whole … naming a construct would suggest the others were fine".

**And the report's own counts say three, not five — this file is the one that can tell the two
apart.** FS-11 §2.7 (h) rule 3 makes `evaluated + partial + refused + skipped` "the rules that needed
the engine, **exactly**", and blocks `C`, `D` and `E` state **five** `formula` thresholds between
them — two, one and two. So `formulas.expressionEvaluator` reads `refused: 3`, one per rule and
never one per threshold; a count taken per preflight call would publish five, which is the shape a
rule stating several formulas is the only way to see. `prepared` reads **0** on this build and is
not a disagreement with it: (h) rule 3 names "a rule whose own prepare call faulted" as one of the
shapes that count falls short by, and with no engine loaded there is no `PrepareExpression` to
reach — FS-11 §2.7 (g) case 1 refuses the rule before one. Block `F` is in neither number: Open 44
refuses its relative reference before the engine is asked, so it never opens an ask at all.
Asserted on the real path in
`tests/Rendlio.Engine.Tests/CfExpressionConversionTests.A_rule_stating_several_formulas_is_one_rule_in_every_count`. The
`cfvo N (formula)` identification is still what a cause belonging to **one threshold** prints, and
that shape is asserted through an injected evaluator: `cfvo 2 (formula): function INDIRECT is outside
the formatting profile` and the rest.

**Blocks `C`, `D` and `E` are §4's, block `C`'s included — and that is a change RE-1177 made.** That
front put an `x14:cfvo`'s `xm:f` on FS-01's read list and on §2's `Cfvo.Formula`, so this workbook's
twin now carries nothing §1's read list cannot name: `CfRuleExtension.UnreadContent` comes back
`None`, §1's unread-content path does not fire, and the twin merge runs to completion rather than
withholding the rule. §4 then sees the classic pair and hands it to the engine, exactly as it does
for `D` and `E`.

**And the resolved thresholds are asserted, against an injected fake.** Fed the helper block's own
numbers — Excel's arithmetic over this workbook's own sources — the twinned bar's `barMin`/`barMax`
come out 4 and 9.5 through §5.9's own `u(v)`, the colour scale's midpoint reaches §5.8's ramp as 12,
each resolved **once per rule at §5.11's origin**, and `F-CF-cfvo-formula` is `rendered` once per
rule. A threshold that answers with something other than a Number is **W2505** with §4's own
`{detail}`, per value object. What the fake cannot say is that a real engine agrees with the helper
block: that is the certification phase's measurement, and an assertion needing the native library
belongs in the native lane.

**The merge is observable, and block `C`'s bar carries the proof.** The classic `<dataBar>` states
neither length, so on its own it takes §1's classic defaults — 10 and 90, which is what twinless
block `F` still carries — and the twin's `minLength="0" maxLength="100"` are what stand after the
override. `Min`/`Max` are untouched by it: Open 13's fallback keeps the **classic** pair, which here
is character-for-character what the twin stated anyway.

**No `approximated` occurrence is owed here, and the reason is FS-04 §1's own scope sentence.** The
interim Open 13 disposition — the bar renders from the classic pair and the rule counts one
`approximated` occurrence naming the row — is scoped to a twin whose pair the bar does **not** render
from, compared as a pair and by value. Block `C`'s two carriers state the *same* two formulas, so
nothing of the file's was replaced and `approximated` ("rendered inexactly") would be the report
asserting a deviation that did not happen. The workbook that *does* owe it is
`CF/open-13-x14-cfvo-twin`, whose `Fx` sheet states carriers that disagree on purpose.

**The warning cadence and the occurrence cadence now agree, and the change that made them agree is
the code.** §4 states W2502's cadence in so many words — "once per rule" — where it stated none at
all for a cfvo's W2501, so blocks `C` and `E` draw one warning each and count one occurrence each:
four warnings against four occurrences for the sheet. **RE-1292** still owns the §4 sentence that
settles W2501's own cadence, and what it has to settle is now a shape no committed fixture states —
this file's only W2501 is block `F`'s single relative threshold.

The occurrences themselves are one per rule, against each rule's own type's feature: `F-CF-color-scale`
×1, `F-CF-icon-set` ×1 and `F-CF-data-bar` ×2 — blocks `C` and `F` are both data bars, and FS-09 §6
aggregates one (id, status) into one entry carrying the first detail recorded, which is block `C`'s
`CfCfvo.FormulaRefusedDetail`. No bar, no ramp and no glyph is drawn, and no facet is claimed
anywhere: a rule §4 refuses is settled before any cell and never becomes a candidate at all.

Block `F` **is** a special case now, which is what it was always for. Open 44's fallback refuses it
*before the engine is asked* — the relative reference is read by a detection-only scan of the
characters, which FS-11 §1 constraint 1 permits and a grammar would not — so it keeps W2501 whatever
the engine does, and the same run that resolves every other threshold still refuses this one.

### Block `C`, and why it stopped being its own paragraph

Block `C` sits in the list above rather than in a paragraph of its own, which is where it sat until
RE-1177 landed. While `xm:f` was off FS-01's read list block `C`'s refusal was §1's and fired before
§4 looked at anything, so what moved it was the **parse front**, not this one — the change FS-04
**Open 14** recorded as owed. That front has landed, `Cfvo.Formula` carries the text from either
carrier, and block `C` is now a `formula`-cfvo case like the other two: three absolute thresholds,
one preflight, one wording.

**Block `F` keeps W2501 at this phase and at every later one.** Open 44's fallback refuses a
relative-reference threshold *before the engine is asked*, so no preflight cause exists to name and
no engine ever sees it. It is the last of this code's branches W2501's template sentence does not
describe, and FS-04 §4 records the re-wording that is owed for it.

### At phase 3f — the join of the layout front and the certified profile

Blocks `C`, `D` and `E` render: the twinned bar's `barMin`/`barMax` are 4 and 9.5, the scale's
midpoint is 12, and the icon walk's two thresholds are 4 and 8 — each resolved **once per rule**, at
§5.11's origin, to the values the helper block records. Block `C`'s two come from the **classic**
pair, which is what Open 13's fallback keeps.

**Here the two carriers state the same two formulas, so Open 13's fallback costs nothing at all —
not numerically, and not in the report either.** Both carriers ask for 4 and 9.5, so no threshold the
file states is replaced, and §1's scope sentence withholds the `approximated` occurrence as well as
the substitution. That this fixture settles nothing about Open 13 is deliberate — this is the shape
desktop Excel writes, and a fixture of Excel's own output should not be quietly turned into
something Excel does not produce to make an assertion easier. The workbook that *separates* the two
readings is `CF/open-13-x14-cfvo-twin`, whose `Fx` sheet states carriers that disagree on purpose and
says so.

Block `F` stays refused under Open 44 until that row's rig probe lands.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.986**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.643**. What is missing is the rules whose condition or
threshold is a formula: a build from source has no native formula library (FS-11 §2.7), each such rule
is reported as not evaluated, W2502, and nothing of it is drawn. With the text the box is 0.916: the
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

Measured: `F-CF-cfvo-formula` `rendered` three times, **no W2502 at all**, and
`formulas.expressionEvaluator` reads `prepared: 3, evaluated: 3, refused: 0` — three, not five,
because blocks `C`, `D` and `E` state five `formula` thresholds between them and are three rules, and
FS-11 §2.7 (h) rule 3 counts rules. All twenty-seven cells of the three blocks claim a facet.

Block `F` is unchanged and that is the point: FS-04 **Open 44** refuses its relative reference before
the engine is asked, so it draws W2501 rather than W2502 and appears in neither count. An engine that
had started answering for it would be answering a question Open 44 has not decided.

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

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

### Before phase 3d — what is asserted today

No engine is integrated, so §4's non-literal `formula` cfvo is still refused before the engine is
asked. All four rules are **not applied**. The exact shape is asserted in
`CfvoFormulaFixtureTests` and is worth reading carefully, because two of its three parts are not
what §4 alone would lead a reader to expect.

**Five W2501s, not four**, in document order:

| # | subject | which block, and whose refusal |
|---|---|---|
| 1 | `x14:cfRule content` | `C` — **§1's**, not §4's; see below |
| 2 | `cfvo 2 (formula)` | `D`, whose first value object is a `min` |
| 3 | `cfvo 2 (formula)` | `E`, whose first is `percent 0` |
| 4 | `cfvo 3 (formula)` | `E` again — its **second** formula threshold |
| 5 | `cfvo 1 (formula)` | `F`, whose formula is its first |

**Block `C` is refused by §1 and never reaches §4.** Its twin's two `x14:cfvo` elements each carry an
`xm:f`, which FS-01's read list reaches and §2's `Cfvo` cannot hold, so §1's unread-content path
refuses the whole rule in the twin merge and withholds the visual child, the `@dxfId` and the
`@stopIfTrue`. The classic `formula` pair is therefore never resolved and the refusal's subject names
the twin rather than a cfvo. That is FS-04 Open 13's and Open 14's territory, and it is what the
rule's occurrence detail says.

**The warning cadence and the occurrence cadence disagree, and only one of them is stated.** Block
`E` draws **two** warnings and counts **one** `unsupported` occurrence. §5.1 fixes a cadence for a
computed *operand* ("one refusal with one cause to quote, not two") and §5.11 fixes one for W2502
("once per rule"); neither reaches a cfvo's W2501, and §4 and the Warning-codes table's W2501 row are
both silent on it. This fixture pins what the build does and names the silence — it is not evidence
that the build is right, and a separate row asks FS-04 to say.

The occurrences themselves are one per rule, against each rule's own type's feature:
`F-CF-color-scale` ×1 and `F-CF-icon-set` ×1 with detail `CfCfvo.FormulaDetail`, and `F-CF-data-bar`
×2 — blocks `C` and `F` are both data bars, and FS-09 §6 aggregates one (id, status) into one entry.
No bar, no ramp and no glyph is drawn, and no facet is claimed anywhere.

Block `F` is **not** otherwise a special case today: Open 44's fallback is the same W2501 the twinless
two take, so today's assertions cannot tell it apart from them. That is stated rather than hidden —
what makes `F` its own block is the milestone below, where the others stop refusing and it does not.

### At phase 3d — the layout front that hands a threshold to an engine

**For blocks `D` and `E` the refusal's reason changes and nothing else does.** That child depends on
neither the native adapter nor the profile certification, so at its merge point there is no native
library and `scopes.formatting` of `spec/recalc-profile-v1.yaml` is empty — both of these thresholds
still refuse at preflight. What moves is the code and the wording: **W2502**, carrying
`engine unavailable: {detail}` or a named profile cause, with the cfvo identified as §4 states
(`cfvo 2 (formula): …`).

**Block `C` is not that child's to move.** Its refusal is §1's unread-content path, which fires
before §4 looks at anything, and what moves it is the **parse front that puts `xm:f` on FS-01's read
list** and gives `CfRuleExtension` an enum naming the unread element — the change FS-04 **Open 14**
records as owed and **Open 13**'s amendment already describes the consequence of. Only once that
lands does block `C` become a `formula`-cfvo case at all, and take the interim disposition Open 13
states: the bar renders from the **classic** pair and the rule counts one `approximated` occurrence
naming that row. That is FS-09 §3's second status and not its third, because the bar is still drawn
— the thresholds the file stated in `xm:f` were replaced by a documented fallback rather than
dropped. Which of the two fronts lands first is not this file's to predict, and nothing here depends
on the order.

**Block `F` keeps W2501 at that phase and at every later one.** Open 44's fallback refuses a
relative-reference threshold *before the engine is asked*, so no preflight cause exists to name and
no engine ever sees it. It is the last of this code's branches W2501's template sentence does not
describe, and FS-04 §4 records the re-wording that is owed for it.

The resolved thresholds in the helper table above are asserted at that phase against an **injected
fake** that looks them up in this fixture's helper block and never parses or computes a formula. Any
assertion that needs the native library present belongs in the native lane (`native/native.sln`),
never in a `rendlio.sln` assembly.

### At phase 3f — the join of the layout front and the certified profile

Blocks `D` and `E` render: the scale's midpoint is 12, and the icon walk's two thresholds are 4 and
8 — each resolved **once per rule**, at §5.11's origin, to the values the helper block records.
Block `C` renders too once the parse front above has landed with it, its `barMin`/`barMax` taken
from the **classic** pair at 4 and 9.5, beside the `approximated` occurrence Open 13 owes.

**Here the two carriers state the same two formulas, so Open 13's substitution costs nothing
numerically and the occurrence is the only observable.** That is deliberate — this is the shape
desktop Excel writes, and a fixture of Excel's own output should not be quietly turned into
something Excel does not produce to make an assertion easier. The workbook that *separates* the two
readings is `CF/open-13-x14-cfvo-twin`, whose `Fx` sheet states carriers that disagree on purpose and
says so.

Block `F` stays refused under Open 44 until that row's rig probe lands.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.

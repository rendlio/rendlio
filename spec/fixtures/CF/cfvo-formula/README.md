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
`CfvoFormulaFixtureTests` and is worth reading carefully, because two things about it do not follow
from §4 alone: what the twinned block `C` does, and how the warning count relates to the occurrence
count.

**Six W2501s, one per refused cfvo**, in document order and each located on its own block's range:

| # | subject | location | which block |
|---|---|---|---|
| 1 | `cfvo 1 (formula)` | `C2:C10` | `C`, whose formula pair is its whole pair |
| 2 | `cfvo 2 (formula)` | `C2:C10` | `C` again — its **second** formula threshold |
| 3 | `cfvo 2 (formula)` | `D2:D10` | `D`, whose first value object is a `min` |
| 4 | `cfvo 2 (formula)` | `E2:E10` | `E`, whose first is `percent 0` |
| 5 | `cfvo 3 (formula)` | `E2:E10` | `E` again — its **second** formula threshold |
| 6 | `cfvo 1 (formula)` | `F2:F10` | `F`, whose formula is its first |

**All six are §4's, block `C`'s included — and that is a change RE-1177 made.** That front put an
`x14:cfvo`'s `xm:f` on FS-01's read list and on §2's `Cfvo.Formula`, so this workbook's twin now
carries nothing §1's read list cannot name: `CfRuleExtension.UnreadContent` comes back `None`, §1's
unread-content path does not fire, and the twin merge runs to completion rather than withholding the
rule. §4 then sees the classic pair and refuses it cfvo by cfvo, exactly as it does for `D`, `E` and
`F`.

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

**The warning cadence and the occurrence cadence disagree, and only one of them is stated.** Blocks
`C` and `E` each draw **two** warnings and count **one** `unsupported` occurrence — six warnings
against four occurrences for the sheet. §5.1 fixes a cadence for a computed *operand* ("one refusal
with one cause to quote, not two") and §5.11 fixes one for W2502 ("once per rule"); neither reaches a
cfvo's W2501, and §4 and the Warning-codes table's W2501 row are both silent on it. This fixture pins
what the build does and names the silence — it is not evidence that the build is right, and
**RE-1292** owns the §4 sentence that settles it.

The occurrences themselves are one per rule, against each rule's own type's feature, all four
carrying detail `CfCfvo.FormulaDetail`: `F-CF-color-scale` ×1, `F-CF-icon-set` ×1 and
`F-CF-data-bar` ×2 — blocks `C` and `F` are both data bars, and FS-09 §6 aggregates one (id, status)
into one entry. No bar, no ramp and no glyph is drawn, and no facet is claimed anywhere: a rule §4
refuses is settled before any cell and never becomes a candidate at all.

Block `F` is **not** otherwise a special case today: Open 44's fallback is the same W2501 the twinless
two take, so today's assertions cannot tell it apart from them. That is stated rather than hidden —
what makes `F` its own block is the milestone below, where the others stop refusing and it does not.

### At phase 3d — the layout front that hands a threshold to an engine

**For blocks `C`, `D` and `E` the refusal's reason changes and nothing else does.** That child depends
on neither the native adapter nor the profile certification, so at its merge point there is no native
library and `scopes.formatting` of `spec/recalc-profile-v1.yaml` is empty — all three of these
thresholds still refuse at preflight. What moves is the code and the wording: **W2502**, carrying
`engine unavailable: {detail}` or a named profile cause, with the cfvo identified as §4 states
(`cfvo 2 (formula): …`).

Block `C` is in that list rather than in a paragraph of its own, which is where it sat until RE-1177
landed. While `xm:f` was off FS-01's read list block `C`'s refusal was §1's and fired before §4
looked at anything, so what moved it was the **parse front**, not this one — the change FS-04
**Open 14** recorded as owed. That front has landed, `Cfvo.Formula` carries the text from either
carrier, and block `C` is now a `formula`-cfvo case like the other two: three absolute thresholds,
one preflight cause, one wording.

**Block `F` keeps W2501 at that phase and at every later one.** Open 44's fallback refuses a
relative-reference threshold *before the engine is asked*, so no preflight cause exists to name and
no engine ever sees it. It is the last of this code's branches W2501's template sentence does not
describe, and FS-04 §4 records the re-wording that is owed for it.

The resolved thresholds in the helper table above are asserted at that phase against an **injected
fake** that looks them up in this fixture's helper block and never parses or computes a formula. Any
assertion that needs the native library present belongs in the native lane (`native/native.sln`),
never in a `rendlio.sln` assembly.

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

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.

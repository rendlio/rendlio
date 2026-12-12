# NUM/invalid-formats

**Exercises:** FS-02 §4 and §5 — every compile-time diagnostic the number-format engine can raise,
the General program §5 step 6 substitutes for a rejected code, and the two boundaries §4's
unrecognised-bracketed-modifier note draws.

**Registered under:** `F-NUM-general`, `F-NUM-subsecond`, `F-NUM-fill-skip`, `F-NUM-cjk-era`,
`F-NUM-thai-calendar` (FS-02).

## Intent

Twelve format codes, one per cell from `A1` down, chosen so that each of FS-02's compile-time
decisions is reached by exactly one of them and nothing else:

| cell | format code | what it reaches |
|---|---|---|
| `A1` | `0;0;0;0;0` | §3's four-section limit → **W2101** |
| `A2` | `0"abc` | §4's unterminated quote → **W2101** |
| `A3` | 300 × `0` | §4's 255-UTF-16-unit hostile limit → **W2109** |
| `A4` | `[>1]0;0;[<0]0` | §4's "a condition on section 3+ is invalid" → **W2101** |
| `A5` | `0@` | §4's "`@` in a section with digit or date tokens" → **W2101** |
| `A6` | `s.0000` | §4's `s.0` row: a subsecond run clamped to 3 digits → **W2107** |
| `A7` | `*x0*y` | §4's `*x` row: only the first fill per section is honoured → **W2108** |
| `A8` | `ggge"年"` | §4's era row: `ggg` and `e` dropped, the literal renders → **2 × W2102** |
| `A9` | `B2mm/dd/yyyy` | §4's `B1`/`B2` row: the calendar token dropped → **W2102** |
| `A10` | `[ENG]0` | §4's unrecognised-modifier row: letters-only, dropped → **W2102** |
| `A11` | `[123]0` | the same row's boundary: not letters-only, so merely malformed → **W2101** |
| `A12` | `[Color99]0` | the other boundary: a recognised form with a bad operand → **W2101** |

`A10`–`A12` are the three statements §4's note makes about each other, and they are here rather than
only in `NUM/cjk-era-detect` because the note's whole point is where the line falls: with two of the
three in one fixture and the third somewhere else, a tokenizer could satisfy each on its own and
still put the line in the wrong place. The dedicated era/calendar fixture (`NUM/cjk-era-detect`,
FS-02's Fixtures table) still owns the full matrix end to end.

`A8` was the first case to render, and deliberately: after the two era tokens are dropped the
section is nothing but a literal, so it is a §5 step-3 `LiteralOnly` section and its output is
`年` — which makes "detected, dropped, and the rest of the section renders" a rendered assertion
rather than a claim about a compiled shape. `A7` and `A10` now say the same thing for a section that
renders a *number*: both compile to a plain `§7` numeric section, so the `0` prints `1235` while the
ignored second fill and the dropped `[ENG]` print nothing at all. `A9` says it for a *date*: it keeps
a whole date section after its `B2` goes, and prints `05/19/1903` for the shared value `1234.5` —
serial 1235 under §10.1 rule 4, the `.5` having rounded up at §10.2 step 2's displayed unit, which
for a date-only code is the whole day. That rounding is FS-02 §10.2's numbered rule and nothing here
claims Excel was asked; this fixture claims no Excel parity at all (see §"Excel verdict"). Whether
Excel rounds a date-only code's serial at all is **OPEN-20** — the day the probe measures truncation,
this cell's `05/19/1903` becomes `05/18/1903` and moves with §10.2 step 2. Since RE-864 read §10.1
rule 1 off the value rather than off step 2's serial, this is the **only** cell in the fixture tree
that row still reaches: `NUM/date-tokens` `A23` used to be the second site and is now a measured
hash fill, which is why the row is narrowed to the non-negative arm the value here sits on.

`A6` says it for §10.6, and it is the **only** end-to-end assertion of §4's subsecond clamp in the
fixture tree: `s.0000` keeps its whole section, so after the clamp the code displays a second and
exactly **three** fractional digits — `0.000` for the shared value `1234.5`, whose day fraction is
exactly half a day and therefore a whole number of seconds. Four digits would print `0.0000`, so the
string is the clamp and not merely a code that compiled. It is here rather than in `NUM/subseconds`
because a code Excel refuses to load cannot sit in a fixture whose verdict is `opens` without taking
the whole workbook down with it — the same reason `A9`'s date section lives here.

## Ground truth

**FS-02 §4, §5 and the Warning-codes table, which are normative.** No oracle reading is involved and
none would help: every row above is a statement FS-02 makes about what the *engine* must do with a
code, not a claim about what Excel prints. The W21xx code, the diagnostic status and the substituted
program are all pinned in the FS text, and `expected-strings.json` carries them per case.

Two rows deliberately record a documented fallback rather than measured behaviour, and both are
tracked as FS-02 open decisions:

- `A10`'s treatment — drop the token, warn, report `unsupported` — is what §4 ships while **OPEN-11**
  measures what Excel actually prints for an `[ENG]`-style modifier and which bracketed spellings it
  accepts at all. If OPEN-11 finds a different grammar, this case moves with §4's row.
- The tokenizer matches bracketed and letter tokens as §4 spells them, so `[H]`, `[DBnum1]` and
  `YYYY` take §4's own fallbacks rather than a case rule this repo invented. **OPEN-13** carries the
  probe.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` /
`cellXfs` entry / cell per code, every cell carrying the same value (`1234.5`) so a difference
between two cells is attributable to the code and nothing else. ZIP entries are written in a fixed
order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`NumFixtureRegeneration` compares the committed bytes against what the generator produces, and
`spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: refuses, by design

**Desktop Excel does not open this workbook, and that is what a fixture full of rejected format
codes looks like.** Eight of the twelve codes are codes Excel itself refuses to load: the six
grammar violations at `A1`, `A2`, `A4`, `A5`, `A11` and `A12`, plus `[ENG]0` (`A10`) and `s.0000`
(`A6`) — two codes this engine keeps and reports rather than rejects. So a version of this fixture
that Excel accepted could only be one with the grammar violations taken out, i.e. not this fixture.

`A3` is deliberately not in that list. Its 300-character code is the one rejection that is
**Rendlio's alone** — §4's own 255-UTF-16-unit hostile limit, registered in FS-12 §5 — and Excel
loads it. The probe record's §6 item 3 is the row that says so.

The refusal is *measured and attributed*, not assumed:
the unpublished oracle-probe record FS-02-num-fixture-load opens the same package shape carrying an
ordinary `0.00` and `#,##0` (both **open**), then one code at a time, in a fresh Excel instance per
file. The package is fine; the codes are the point. `spec/excel-verdicts.json` records the row as
`refuses-by-design` on that evidence.

Consequence for the later end-to-end tier: the cells in this workbook can never be read back out of
Excel, so this fixture's ground truth is FS-02's own text and will stay that way. A fixture that
needs an Excel-rendered oracle for a *legal* code belongs in one of the thematic NUM fixtures, all
of which carry codes Excel loads.

## Expectation at this milestone

All twelve cases run through `ExpectedStringsFixtureTests`, the shared driver for every
`spec/fixtures/NUM/*/expected-strings.json`. A **compile-tier** case asserts the exact multiset of
W21xx codes the code produces, and — for the rejecting ones — that the compiled program is §5 step 6's
substitute and carries only the rejection. A **render-tier** case asserts the segments, the value
class, the colour override and the hash eligibility as well.

Ten of the twelve are render tier today. `A8` was the first; the seven rejections joined it with §11,
and `A7` and `A10` with §7. §5 step 6's substitute is a `General` program, so once §11 renders, "the
code was rejected and General was used" is a rendered string (`1234.5`, the General form of this
fixture's one value) rather than a claim about a compiled shape. What is still owed is the rendering
of the remaining two, and it is owed to one more child of the FS-02 front — which extends the cases
here with their `segments` rather than creating a second directory:

| cases | compiled kind | whose rendering |
|---|---|---|
| `A1`, `A2`, `A3`, `A4`, `A5`, `A11`, `A12` — the seven rejections | `General` (§5 step 6's substitute) | **landed** — §11 |
| `A7`, `A10` | `Number` | **landed** — §7 |
| `A6`, `A9` | `Date` | §10 |

The JSON format does not change when they land: a compile-tier case becomes a render-tier one by
gaining one key, which is what the ten render-tier cases each did.

Note what the seven rejections do **not** assert: the eleven-character budget. Their value is `1234.5`,
which spends eight of the eleven, so none of them is near a boundary. §11's budget, its branch
switchovers and FS-02 OPEN-4's minus-sign assumption are `NUM/general-11char`'s subject; the cases here
assert only that a rejected code renders through the substituted program at all.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2**, with the three FS-02 ids at the counts
the conversion reports: `F-NUM-cjk-era` 2, `F-NUM-lang-modifier` 1, `F-NUM-thai-calendar` 1. FS-09
§5's format-code pass reaches them because each is decided while a *code* is compiled — a fact about
`styles.xml` and the cells that name the code, with no value formatted and no page.

**`F-TXT-cjk` is reported by `convert` only**, on FS-09 §5's ruling: its `unsupported` reading turns
on whether this host's resolved fonts cover the characters, which is not a fact about the file. The
workbook reaches exit 2 from both verbs on the FS-02 ids regardless.

Before RE-1458 this workbook diagnosed **exit 0** and converted **exit 2**;
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` drives both verbs over it now.

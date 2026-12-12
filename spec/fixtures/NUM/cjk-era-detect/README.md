# NUM/cjk-era-detect

**Exercises:** FS-02 §4's three modifier rows and the Scope table's M5 and OUT rows — the era tokens
`g/gg/ggg/e/ee` and `[DBNum1..4]` (M5, **detected and reported from M1**), the Buddhist-calendar
`B1`/`B2` (OUT, detected and reported), and the unrecognised letters-only bracketed modifier (OUT),
together with the two boundaries §4's note draws around that last row.

**Registered under:** `F-NUM-cjk-era`, `F-NUM-thai-calendar`, `F-NUM-lang-modifier` (FS-02).

## Intent

This fixture is not about rendering an era. It is about the **three things §4 promises happen to a
modifier this milestone does not implement**, asserted together on every spelling the table names:

1. the token is **dropped** and the rest of the section renders per §7/§10/§11;
2. a **W2102** is raised per token dropped, worded by the module's own table;
3. the occurrence is reported against a feature id with status **`unsupported`** — which, through
   FS-09 §4's ladder, is what makes the run exit `2`.

The third is the one nothing else in the tree asserted. A fixture that only checked (1) and (2)
would pass on an engine that dropped the token, warned, and never graded the feature — and "every
file carrying this content reports it unsupported, one miss blocks the gate" is scored on (3).
`expected-strings.json` therefore carries a `features` array per case, compared against a real
`ReportBuilder` driven through FS-02 §1's reporting seam.

**Rendering an era name here would be a defect, not a bonus.** FS-02's Scope puts the era row in M5
and `B1`/`B2` outside the product entirely, so any Japanese era name, shaped numeral or Buddhist year
appearing in a segment below is a scope violation. Every case asserts the surviving tokens and
literals and nothing else.

Twenty format codes, one per cell from `A1` down:

| cell | format code | value | renders | what it reaches |
|---|---|---|---|---|
| `A1` | `ggge"年"m"月"d"日"` | 44927 | `年1月1日` | §4's era row, `ggg` + `e` dropped → **2 × W2102** |
| `A2` | `gge"年"m"月"d"日"` | 44927 | `年1月1日` | the `gg` spelling |
| `A3` | `ge"年"m"月"d"日"` | 44927 | `年1月1日` | the `g` spelling |
| `A4` | `gggee"年"m"月"d"日"` | 44927 | `年1月1日` | the `ee` spelling |
| `A5` | `ee"年"` | 44927 | `年` | a section that is one era token and one literal → `LiteralOnly` (§5 step 3) |
| `A6` | `gggg"年"` | 44927 | `年` | §4's longest-match preamble: `ggg`, then `g` → **2 × W2102** |
| `A7` | `ggg` | 44927 | *(nothing)* | the era token as the whole code — §3's empty rendering, reached by the drop |
| `A8` | `[DBNum1]0` | 1234.5 | `1235` | §4's `[DBNumN]` half over a §7 numeric section |
| `A9` | `[DBNum2]#,##0.0` | 1234.5 | `1,234.5` | the same, with grouping and a fraction digit |
| `A10` | `[DBNum3]0.00` | 1234.5 | `1234.50` | the same, forced decimals |
| `A11` | `[DBNum4]m/d/yyyy` | 44927 | `1/1/2023` | the same, before a §10 date section |
| `A12` | `B2mm/dd/yyyy` | 44927 | `01/01/2023` | §4's `B1`/`B2` row, `B2` dropped → **W2102** |
| `A13` | `B1yyyy-mm-dd` | 44927 | `2023-01-01` | the `B1` spelling |
| `A14` | `ggge"年"B2m"月"d"日"` | 44927 | `年1月1日` | **two feature ids from one code** → 3 × W2102 |
| `A15` | `[DBNum1]B1[DBNum2]0` | 1234.5 | `1235` | the same, and a count of 2 under one id from one cell |
| `A16` | `[Red]ggge"年"m"月"d"日"` | 44927 | `年1月1日`, red | §14's colour survives the drop |
| `A17` | `[ENG]0` | 1234.5 | `1235` | §4's unrecognised-modifier row: letters-only, dropped → **W2102** |
| `A18` | `[XYZ]0` | 1234.5 | `1235` | the same row on a spelling that is simply a typo — the widening §4's note calls deliberate |
| `A19` | `[123]0` | 1234.5 | `1234.5` | the boundary: not letters-only, so merely malformed → **W2101** → General |
| `A20` | `[Color99]0` | 1234.5 | `1234.5` | the other boundary: a recognised form with a bad operand → **W2101** |

`A17`–`A20` are also in `NUM/invalid-formats`, and that duplication is the point rather than an
oversight: §4's note is a statement about **where the line falls**, and a tokenizer can satisfy each
of the four codes on its own while putting the line in the wrong place. `NUM/invalid-formats`'
README says the same thing from its side.

`A7` is the degenerate end of the drop rule and it is deliberate. §3 gives an empty section the empty
string, and a section whose every token was dropped is the same shape arrived at differently — so
`A7` asserts an empty segment list, class `Number`, and one W2102. It is the case that would break
first if the drop were ever implemented as "reject the code" instead.

`A14` and `A15` are what the report assertions need: `A14` produces occurrences under two ids from
one compile, and `A15` produces two under one id, so the FS-09 §6 `(featureId, status) → count`
aggregation is exercised above one from a single cell rather than only by accumulation across cells.

## Ground truth

**FS-02 §4's own rows, the Scope table, and the Warning-codes table — all normative.** No oracle
reading is involved and none would help: every row above is a statement FS-02 makes about what the
*engine* must do with a code, not a claim about what Excel prints. The W2102 code, the `unsupported`
status and the id each token reports against are pinned in the FS text — the last of these in §1's
`DiagnosticKind` index, which `Fs02SeamContractTests` cross-checks against the adapter that produces
these `features` arrays, so the document stays the oracle.

**What is deliberately not asserted:** the era name, the `[DBNumN]` numeral shaping and the Buddhist
year. Those are M5 and OUT content, and this fixture asserts their absence.

Two open decisions touch these cases and neither is resolved here:

- `A17`'s and `A18`'s treatment — drop the token, warn, report `unsupported` — is what §4 ships while
  **OPEN-11** measures what Excel actually prints for an `[ENG]`-style modifier and which bracketed
  spellings it accepts at all. If OPEN-11 finds a different grammar, both cases move with §4's row.
- The tokenizer matches these tokens as §4 spells them, so `[DBnum1]` and `b2` are not the tokens
  `[DBNum1]` and `B2` and take §4's own fallbacks instead. **OPEN-13** carries the probe. No cased
  variant is asserted here, which is why: pinning one would pin a case rule this repo would have
  invented.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` /
`cellXfs` entry / cell per code. The date-bearing cells all carry serial **44927** (2023-01-01, a
whole day, so nothing rests on §10.2's rounding) and the number-bearing cells all carry **1234.5**,
so a difference between two cells of the same kind is attributable to the code and nothing else.
44927 is the serial `NUM/date-tokens` uses, for the same reason.

ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so the bytes are
reproducible; `NumFixtureRegeneration` compares the committed bytes against what the generator
produces, and `spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: refuses, by design

**Desktop Excel does not open this workbook, and six of its twenty codes are why** — measured one
code per workbook, against a `0.00` control opened immediately before each:
the unpublished oracle-probe record FS-02-era-fixture-load §3.

The six are `ggge"年"B2m"月"d"日"` and `[DBNum1]B1[DBNum2]0` — the two that put an era token and a
`B1`/`B2` in one code — plus the four §4-boundary codes at `A17`–`A20`. Every one of the six is
measured, and the two records split them: `[ENG]0`, `[123]0` and `[Color99]0` were already refused in
`FS-02-num-fixture-load.md` §4, and the other three (`A18`'s `[XYZ]0` included) are rows of
`FS-02-era-fixture-load.md` §3. `spec/excel-verdicts.json` records the row as `refuses-by-design` on
that evidence.

**Every other era, `[DBNumN]` and Buddhist-calendar spelling in this workbook opens on its own**, and
that is the useful half of the measurement: an Excel-readable era workbook is buildable, and the
probe record's §3 is the list to build it from — the fifteen opening era rows there. A later child
that needs an oracle for what Excel *prints* — an M5 era-rendering child, or OPEN-11's probe — does
not have to re-measure the load verdicts first.

What the refusal costs this fixture: nothing it asserts. Its ground truth is FS-02's text, not
Excel's rendering, and the later end-to-end tier reads these codes out of the workbook with
Rendlio's own parser. What it costs is the *option* of using this one file as an oracle input, which
is why the probe record spells out the openable subset rather than leaving it to be rediscovered.

## Expectation at this milestone

All twenty cases are **render tier** — every one states its `segments` — and run through
`ExpectedStringsFixtureTests`, the shared driver for every
`spec/fixtures/NUM/*/expected-strings.json`. Nothing here is owed to a later child: the era row's M1
treatment is a drop, and a drop is fully renderable today.

Each case asserts, in one place:

| asserted | by |
|---|---|
| the surviving tokens and literals render, and no era text appears | `expect.segments`, `expect.class`, `expect.colorOverride`, `expect.numericHashEligible` |
| one W2102 per token dropped, and nothing else | `expect.warnings` — the exact multiset |
| the feature id, status and occurrence count the compat report will carry | `expect.features` — the exact set, through FS-02 §1's reporting seam |
| exit code 2 for a case recording `unsupported`, and not 2 otherwise | the driver, from the built report's own `result` |

`CjkEraDetectFixtureTests` adds what a per-case golden cannot state:

- **Coverage is §4's, not this fixture's.** Every era and calendar spelling §4's two rows name is
  read out of the FS text and required to be carried by a cell, so a row gaining a spelling reds the
  suite instead of going quietly unasserted. The helper that decides "carries it *as a token*" has
  its own contract pinned too — a letter run inside `[…]` or `"…"` does not count, or `[Red]ggge…`
  would satisfy the spelling `e` on the strength of a colour name.
- **All three ids are reached** with a count of at least one when the cells are accumulated into one
  `ReportBuilder`, the way a conversion accumulates them, and that report resolves to exit code 2.
- **The W2102 wording is FS-02's.** Every warning is matched against the template parsed out of the
  Warning-codes table, and the token in the hole is checked to be a token of the code that raised it
  — the message is the only place the report says *which* modifier was unsupported.
- **No era text.** Every rendered character is either an ASCII digit, a culture separator, or a
  character of the code itself — which falsifies "the engine printed an era name" without this repo
  ever naming an era.
- **Two runs over the whole fixture are identical**, per FS-00 §3 R4.
- **Era tokens beside every other token family §4 defines never crash the compiler** — every era
  spelling against one fragment per family, in both orders, over four values. It asserts no throw and
  a stable result rather than a golden string: those combinations' Excel behaviour is unmeasured
  (`FS-02-era-fixture-load.md` §5) and pinning an output for them would be a guess.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2**, with the three FS-02 ids at the counts
the conversion reports: `F-NUM-cjk-era` 22, `F-NUM-lang-modifier` 2, `F-NUM-thai-calendar` 4. FS-09
§5's format-code pass is what reaches them — each of the three is decided while a *code* is
compiled, so it is a fact about `styles.xml` and the cells that name the code, and needs no value
formatted and no page. The pass compiles the code of every cell that carries a value, once per code,
which is the cadence FS-02 §5 already states for a conversion; a code no cell names, or only a blank
cell names, is compiled by neither verb.

**`F-TXT-cjk` is reported by `convert` only**, and that is FS-09 §5's ruling rather than a gap: its
`unsupported` reading is "no face in this run's resolved stack covers these characters" (FS-06 §10),
which is a fact about the host's fonts and not about the file — the same bytes would diagnose one way
on a box with a CJK face and another without, and FS-09 §4's exit 2 would stop being a statement
about the file. This workbook reaches exit 2 from both verbs on the three FS-02 ids regardless;
`TXT/cjk-detect` is the workbook where that id is the *only* one, and its README carries the same
sentence with the exit it costs.

Before RE-1458 this workbook diagnosed **exit 0**;
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` drives both verbs over it now.

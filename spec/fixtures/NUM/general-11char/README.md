# NUM/general-11char

**Exercises:** FS-02 §11 — the `General` algorithm, numbered and exact — reached through §16's
numFmtId 0, the id a workbook uses without declaring anything. §18 rows 1–6 verbatim, §11's own
worked example, and one value per branch boundary the six numbered steps have.

**Registered under:** `F-NUM-general` (FS-02).

## Intent

**The mirror image of `NUM/invalid-formats`: one format over many values, not one value over many
formats.** Every cell carries numFmtId 0 — FS-02 §16 pins it to `General`, and ids 0–49 are implicit,
so the styles part declares no `numFmt` element at all and every cell shares one `cellXfs` entry. A
difference between two cells is therefore attributable to the value and to nothing else.

Seventeen values, one per cell from `A1` down:

| cell | value | expected | what it reaches |
|---|---|---|---|
| `A1` | `0` | `0` | §18 row 1 — step 1, the one value with no magnitude to branch on |
| `A2` | `1234.567` | `1234.567` | §18 row 2 — step 4, `fd = 6` with the trailing zeros trimmed |
| `A3` | `1234567890123` | `1.23457E+12` | §18 row 3 — 13 integer digits, so step 3 refuses it and step 5 takes it |
| `A4` | `123456789.123456` | `123456789.1` | §18 row 4 — step 4 with the budget nearly spent on the integer side (`fd = 1`) |
| `A5` | `0.000123456789` | `0.000123457` | §18 row 5 — step 4 at its lower bound, `ip = 1` and `fd = 9` |
| `A6` | `0.000012345` | `1.2345E-05` | §18 row 6 — one decade below `1e-4`, so step 5 |
| `A7` | `0.00001` | `1E-05` | §11's own example — step 5.4 trims a mantissa to a single digit |
| `A8` | `1` | `1` | step 3, at its shortest |
| `A9` | `99999999999` | `99999999999` | step 3 at the budget: eleven integer digits still fit |
| `A10` | `100000000000` | `1E+11` | one digit more, so step 3 hands it to step 5 — the integer/scientific switchover |
| `A11` | `0.0001` | `0.0001` | step 4's `a ≥ 1e-4` boundary from inside, with trailing zeros trimmed |
| `A12` | `0.00009999` | `9.999E-05` | the same boundary from outside — the decimal/scientific switchover |
| `A13` | `0.5` | `0.5` | step 4.1's `ip = 1` for a value below 1: the leading `0` is emitted |
| `A14` | `1.0000000001` | `1` | step 4.3's trim in full — the zeros go, then the point goes with them |
| `A15` | `12345678901.6` | `12345678902` | step 4.1's `fd < 0 → fd = 0`: eleven integer digits leave the fraction nothing |
| `A16` | `-123456789.123456` | `-123456789.1` | step 6's minus, **outside** the budget — see OPEN-4 below |
| `A17` | `-1234567890123` | `-1.23457E+12` | step 6 on the scientific branch |

`A9`/`A10` and `A11`/`A12` are pairs on purpose: a boundary is only pinned by the two values either
side of it, and either one alone is satisfied by an implementation that put the boundary elsewhere.

`A16` is the one case whose expectation rests on an **assumption rather than a measurement** — see
Ground truth.

## Ground truth

**FS-02 §11, which is normative and numbered "exact".** No oracle reading is involved and none is
needed for the sixteen ordinary cases: §11 states the algorithm step by step and then prints its own
results, and §18 rows 1–6 are the Excel-verified subset of them. `A1`–`A6` are those rows verbatim;
`A7` is §11's `0.00001 → 1E-05`; the rest are the values §11's own numbered steps switch branch at,
computed by the algorithm §11 spells rather than by anything this repo inferred.

**`A16` and OPEN-4, stated rather than buried.** §11's opening sentence puts the minus sign *outside*
the eleven-character budget, and **FS-02 OPEN-4** is the open decision that says so: *"General: is the
minus sign inside or outside the 11-char budget; behaviour at `99999999999.5` and similar boundary
values"*. `A16` is where the difference is observable — `-123456789.123456` renders `-123456789.1`
under the exclusion and would render `-123456789` if the minus were charged to the budget — so this
fixture ships §11's text and cites the open decision instead of pretending the question is settled.

The probe belongs to **RE-34** (fixture `NUM/general-edge`, ± boundary values, printed from Excel via
the oracle rig). This work item deliberately neither probed nor reasoned about `99999999999.5` and
its neighbours: the implementation runs §11's numbered steps and no more, and the same citation sits
on `NumberFormatLimits.GeneralCharacterBudget` in code. If RE-34 finds Excel elsewhere, §11 moves and
`A16` moves with it.

**What is deliberately absent.** §11's closing note: Excel's on-screen General also shrinks its
decimals to the column width, and Rendlio reproduces the **print** behaviour — the full-width string
above, then §17's hash rule downstream if it does not fit. No case here asserts a width-adapted
string, because producing one would be a scope violation rather than a missing assertion.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, no `numFmts`
element, one `cellXfs` entry naming numFmtId 0, and one cell per value sharing it. Values are written
with `"R"` under the invariant culture, the shortest form that round-trips to the same `double`, so
the committed XML says exactly which double each case asserts about. ZIP entries are written in a
fixed order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`NumFixtureRegeneration` compares the committed bytes against what the generator produces, and
`spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

**Desktop Excel loads this workbook**, unlike the other two `NUM/*` inputs, and the reason is
structural: it carries no format code for Excel to reject. Measured, not assumed —
the unpublished oracle-probe record FS-02-num-fixture-load §8 records the run
(`tools/fixture-verdicts probe --path …`, **Excel 16.0.20326**, FS-13 §2.2 settings) against §3's
controls, which establish that the same package shape opens with an ordinary code.

That verdict is a **load** verdict and nothing more. Whether Excel would *print* these seventeen
strings is unprobed, which is exactly what OPEN-4 above is about; a fixture that needs an
Excel-rendered oracle for General is RE-34's, not this one.

## Expectation at this milestone

All seventeen cases are **render tier**: each asserts the exact segment list, the value class
(`Number` — §2's biconditional makes only a date or elapsed section a `Date`), the colour override
(none) and hash eligibility (`true`, which is what lets §17 hash a General cell in a narrow column),
plus that the case is silent — `General` is a valid code, so no W21xx fires here. They run through
`ExpectedStringsFixtureTests`, the shared driver for every
`spec/fixtures/NUM/*/expected-strings.json`, and through
`NumberFormatCultureInvarianceTests.Every_fixture_case_produces_the_same_result_under_a_hostile_ambient_culture`,
which re-runs the same theory data under a comma-decimal host.

Nothing here is owed to a later child. The three things a fixture case cannot say —
the values §11's steps reach that OPEN-4 flags, the rendering of a `General` token at its *position*
inside a larger section (§4's `General` row), and the argument contract — live in
`tests/Rendlio.NumberFormats.Tests/GeneralAlgorithmTests.cs`.

# NUM/text-at

**Exercises:** FS-02 §12 — text values, the `@` placeholder and the numeric-through-text route —
plus the §3 selection rule §12 rule 1 leans on. §18 rows 40 and 41 verbatim, then one cell per clause
of §12 a workbook cell can carry.

**Registered under:** `F-NUM-text` (FS-02).

## Intent

**Both halves of a case are the subject, so both vary.** §12 applies a text section to a *text*
value and, under a text-only code, to a *number* — so unlike `NUM/general-11char` (one code, many
values) and `NUM/invalid-formats` (one value, many codes) this fixture pairs a value with a code per
cell. The styles part carries one `numFmt` and one `cellXfs` entry per **distinct** code, and each
cell names the entry its code landed on; `@` is shared by `A9` and `A10`, which is why nine entries
cover ten cells.

Ten cells, one per row from `A1` down:

| cell | value | format code | expected | what it reaches |
|---|---|---|---|---|
| `A1` | `abc` (text) | `0.00;;;"--"@"--"` | `--abc--` | §18 row 40 — selection reaching section 4, literals either side of the `@` |
| `A2` | `5` (number) | `"Qty: "@` | `Qty: 5` | §18 row 41 — rule 4's General substitution, class Text |
| `A3` | `ab` (text) | `@"-"@` | `ab-ab` | rule 2 — each `@` emits the text **in full**, so two emit it twice |
| `A4` | `abc` (text) | `;;;"hidden"` | `hidden` | rule 2's own example — a text section with no `@` shows only its literals; the value is hidden |
| `A5` | `abc` (text) | `0.00` | `abc` | rule 1 — no text section at all, so the text renders verbatim |
| `A6` | `abc` (text) | `[Red]"("@")"` | `(abc)` in #FF0000 | §14 through §12's selection: the selected section's colour is the cell's |
| `A7` | `x` (text) | `@*-` | `x` + fill(`-`) | rule 2 — fills emit normally; layout resolves the count by width (§17) |
| `A8` | `x` (text) | `_(@` | skip(`(`) + `x` | rule 2 — skips emit normally |
| `A9` | `1234.567` (number) | `@` | `1234.567` | rule 4 = §11's decimal branch verbatim |
| `A10` | `1234567890123` (number) | `@` | `1.23457E+12` | rule 4 = §11's scientific branch verbatim |

`A9`/`A10` are a pair on purpose: rule 4 says "substitute the number's General string", and a single
value cannot tell a real §11 call from a `ToString`.

Every case asserts `class: Text` and `numericHashEligible: false` — which together are this module's
whole answer to §17 rule 1's "text is never hashed", and half of what **OPEN-6** asks (see below).

## Ground truth

**FS-02 §12 and §3, which are normative, plus §18 rows 40 and 41, which are Excel-verified.** `A1`
and `A2` are those two rows verbatim. The other eight are the clauses §12 rule 2 and rule 1 state in
words, applied to the smallest code that observes each one — nothing here is inferred from Excel's
behaviour, and the §11 strings `A9`/`A10` expect are the ones §11's own numbered steps compute
(the same values `NUM/general-11char` asserts under `General`).

**What OPEN-6 owns, and what this fixture deliberately does not carry.** FS-02 **OPEN-6** is
*"Numeric value through `@` section: hash on overflow? ordering rules for multiple text sections
(`0;@;@`)"*. Neither half is asserted here as a measured expectation:

- **Overflow** is settled the only way this module can settle it, and §17 rule 1 is where: class Text
  makes `NumericHashEligible` false, so nothing downstream may hash the cell. Every case states that
  flag. What Excel prints in a column too narrow for `Qty: 5` is unmeasured, and no case claims it.
- **Ordering** ships as §3's own sentence — "text values use the first text section" — and there is
  **no cell here for a multi-text-section code**. A fixture case for an unpinned ordering would read
  as a measured expectation; the shipped reading is asserted in
  `tests/Rendlio.NumberFormats.Tests/TextSectionTests.cs` instead, where the surrounding prose can
  say it is §3's text and not a measurement.
  - The ordering question is about which text section a **value** takes. Whether a second text
    section is in §6's numeric positional list at all is *not* open and never was: §3 removes text
    sections in the plural and §6's input line repeats it, so `0;@;@` is `k = 1`. That reading is
    pinned in `SectionSelectionTests`, beside §6's other sub-steps, and OPEN-6's row now says so.

The probe belongs to the FS-02 probe-battery spike (OPEN-6's "fixture matrix of mixed @/numeric
sections; record selection and overflow behaviour"). If it finds Excel elsewhere, §3/§12 move and
this fixture moves with them.

**Rich text is out of scope by §12 rule 3, not by omission.** A rich-text string reaches the engine
as its concatenated text; keeping the runs and re-applying them — including rule 3's demotion to the
cell font when literals surround the `@` — is FS-01's and layout's side of the boundary. There is
therefore no rich-text cell here, and the engine's XML docs carry the same statement.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` and
one `cellXfs` entry per distinct code, and one cell per case naming its entry. Text cells are
`t="inlineStr"` so the case's text sits in the cell a reader is looking at rather than behind an
index into a seventh part; FS-02 §2 treats `s`, `str` and `inlineStr` as one kind, so the choice is
invisible to what this fixture asserts. ZIP entries are written in a fixed order with every entry
timestamped 1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the
committed bytes against what the generator produces, and `spec/excel-verdicts.json` pins them by
SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

**Desktop Excel loads this workbook.** Measured, not assumed —
the unpublished oracle-probe record FS-02-num-fixture-load §9 records the run
(`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/NUM/text-at/input.xlsx`,
**Excel 16.0.20326**, FS-13 §2.2 settings) against §3's controls. Every code it carries is a code §4
recognises and §18 or §12 spells, so there is nothing here for Excel to reject — unlike
`NUM/invalid-formats`, whose subject is codes Excel itself refuses.

That verdict is a **load** verdict and nothing more. Nothing in the run read a rendered cell, so it
is no evidence about what Excel *prints* for any of these ten cells — which is exactly what OPEN-6
above is about.

## Expectation at this milestone

All ten cases are **render tier**: each asserts the exact segment list, the value class, the colour
override and hash eligibility, plus that the case is silent — every code here is valid, so no W21xx
fires. They run through `ExpectedStringsFixtureTests`, the shared driver for every
`spec/fixtures/NUM/*/expected-strings.json`, and through
`NumberFormatCultureInvarianceTests.Every_fixture_case_produces_the_same_result_under_a_hostile_ambient_culture`,
which re-runs the same theory data under a comma-decimal host and under tr-TR.

What a fixture case cannot say lives in `tests/Rendlio.NumberFormats.Tests/TextSectionTests.cs`: the
first-text-section reading OPEN-6 leaves open, the empty-text-value shape, a placeholder inside §3's
positional fourth section, a `General` token beside an `@`, the section culture reaching the rule-4
substitution, and the argument contract.

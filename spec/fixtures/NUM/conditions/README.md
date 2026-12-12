# NUM/conditions

**Exercises:** FS-02 §6 step 1 (conditional mode, sub-steps 1.1–1.4) and §6 step 3 (condition
evaluation on the raw, unscaled value with IEEE comparison).

**Registered under:** `F-NUM-condition` (FS-02).

## Intent

Thirteen cells, one format code and one value per cell from `A1` down.

| cell | value | format code | expected | why it is here |
|---|---|---|---|---|
| `A1` | `-3` | `[>=100]"big";0` | `-3` | §18 **row 37** — step 1.3's unconditional fallback, sign preserved |
| `A2` | `7` | `[<5]"low";[<10]"mid"` | `mid` | §18 **row 38** — step 1.2 |
| `A3` | `12` | `[<5]"low";[<10]"mid"` | hash fill + **W2105** | §18 **row 39** — step 1.4 |
| `A4` | `3` | `[<5]"low";[<10]"mid"` | `low` | step 1.1, so the same code is seen taking all three of its branches |
| `A5` | `-5` | `[<0]0.0;0.0` | `-5.0` | step 1.1 applies `S[0]` **sign-preserved** — the branch a `k = 2` implicit code would have given \|v\| |
| `A6` | `-5` | `[>100]"big";[<0]0.0` | `-5.0` | the same, for step 1.2's matching second section |
| `A7` | `5` | `[>=100]"big";[<0]"neg";"other"` | `other` | step 1.3 — "first of `S[1]`/`S[2]` without a condition" reaches past a conditional `S[1]` |
| `A8` | `12` | `[Red][<5]0;[Blue][<10]0` | hash fill + **W2105**, no colour override | step 1.4 selects no section, so §14 has none to take a colour from |
| `A9` | `0` | `[=0]"zero";0.0` | `zero` | step 3's `=` — exact `double` equality |
| `A10` | `0` | `[<>0]0.0;"zero"` | `zero` | step 3's `<>` is `!=`, so `0 <> 0` is false and step 1.3 takes `S[1]` |
| `A11` | `1500` | `[>=1000]0.0,;"small"` | `1.5` | step 3 evaluates the **raw, unscaled** value |
| `A12` | `0.5` | `[<1]0%;"big"` | `50%` | the same rule in the other scaling direction |
| `A13` | `-5` | `0.0;[>100]"big"` | hash fill + **W2105** | **OPEN-21** — step 1.3 searches only *later* sections, so an unconditional `S[0]` is not the fallback |

**`A5` and `A6` are the two cells that pin what "sign-preserved" costs.** In implicit mode a
two-section code sends a negative to `S[1]` as \|v\| and requires the section to supply its own sign
(§6 step 2.2, `NUM/sections-basic` `A6`). In conditional mode "the value is never negated by
selection", so the very same `0.0` section renders `-5.0` — the minus coming from §7 step 8. An
engine that shared one negation path between the two modes gets exactly one of these two fixtures
right.

**`A11` and `A12` are step 3's two directions.** `[>=1000]0.0,` divides by 1000 and `[<1]0%`
multiplies by 100, so an engine testing the *scaled* value would print `small` for 1500 (1.5 is not
≥ 1000) and `big` for 0.5 (50 is not < 1). Both are wrong in a way that is invisible on an unscaled
section, which is why neither of the two §18 rows can catch it.

**`A13` is the one shape §6's own two readings disagree about, and it ships the literal one.** Step 1
puts `0.0;[>100]"big"` in conditional mode because `S[1]` carries a condition; 1.1 does not apply
because `S[0]` carries none; 1.2 fails on −5; and 1.3 looks for an unconditional section *later* than
`S[0]`, which this code does not have. So the algorithm arrives at 1.4, whose parenthetical ("every
section conditional, none matched") is not true of this code. FS-02 **OPEN-21** carries the probe and
records why the literal `Else` ships: narrowing 1.3's explicit "later" would be reading past the
text, and falling back to `S[0]` would render a section the algorithm never selected with no W-code
to say so. Whichever way OPEN-21 resolves, the cell is reported rather than silent.

**`A8` — the colour of a no-match hash.** §6 step 1.4 states its output as
`Segments = [OutFill('#')]`, `NumericHashEligible = true` and W2105, and names no colour; §14 puts
"the selected section's colour" into `FormatResult.ColorOverride`, and this step selects no section.
So a program whose every section carries a colour still has none to hand on, and the case asserts
`colorOverride: null`. (§14's "fills and the `#` hash fill included" is about §17 rule 4's
too-narrow hash, which replaces a rendering that *did* select a section.) What Excel actually prints
for this path — fill character, count, and colour with it — is FS-02 **OPEN-3**; the engine ships
§6's text verbatim meanwhile, which is the documented fallback and not a claim about Excel.

## Ground truth

**FS-02 §18 rows 37, 38 and 39, which are normative and Excel-verified, plus §6 steps 1 and 3, which
state the rest in full.** Row 37 is quoted in §6 step 1.3's own parenthetical
(`[>=100]"big";0` with −3 → `-3`), so the FS states both the row and the rule it demonstrates. No
oracle reading is involved for any cell, and one would not help: each is a statement FS-02 makes
about the engine.

Two things this fixture deliberately does **not** claim, both recorded rather than left implicit:

- **The `#` fill's character and count are not measured.** §6 step 1.4 names the character and hands
  the count to layout (§17); FS-02 **OPEN-3** owns both, together with whether Excel prints this
  path as a fill at all. The `fill` segment the cases assert is the engine's contract with layout,
  not a claim about a printed page.
- **`W2105`'s message arguments** — the value as a `double` and the format code, in that order per
  §1 consequence 3 — are asserted by `NumberFormatWarningsTests`, not here: this format's `warnings`
  field is the code multiset only.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row, each carrying its own value written
round-trip (`"R"`) in the invariant culture. `ExpectedStringsFixtureTests` cross-checks both the code
and the value per cell against the generator. ZIP entries are written in a fixed order with every
entry timestamped 1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the
committed bytes against what the generator produces, and `spec/excel-verdicts.json` pins them by
SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Every code here carries its conditions on sections 1 and 2 only, which is the shape §4's hostile-limits
paragraph allows and Excel writes — the fixture that proves the *other* shape is refused is
`NUM/invalid-formats`, whose `[>1]0;0;[<0]0` cell Excel will not load
(the unpublished oracle-probe record FS-02-num-fixture-load §4). The verdict is measured, not assumed:
`spec/excel-verdicts.json` records it from a `tools/fixture-verdicts probe` run against local desktop
Excel, and the row names the build that observed it. The probe answers only "does the file load".

## Expectation at this milestone

All thirteen cases run **render tier** through `ExpectedStringsFixtureTests`: each asserts the exact
segment list, and the three §18-row cases plus `A8` also assert the value class, the colour override
and the hash eligibility (§2, §17). Row 38's `A2` is the one of those four that renders through a
*literal-only* section, so its three extra answers are the ones §2's biconditional and §17 rule 1
state for that case and nothing else here does: class `Number` because no date section was applied,
hash-eligible because every Number rendering is, and no colour because the section carries none.
`A13`, the second 1.4 cell, asserts the hash eligibility without the other two. Ten cases assert an
empty warning multiset; `A3`, `A8` and `A13` assert exactly `W2105`, which is the one W21xx code §6
owns and rides on `FormatResult.Diagnostics` — every occurrence, because the value is what decides it
(§5's carrier table).

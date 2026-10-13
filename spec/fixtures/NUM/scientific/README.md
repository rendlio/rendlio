# NUM/scientific

**Exercises:** FS-02 §8 steps 1–6 — the exponent taken off the decimal15 digits, the engineering
snap `exp = i × floor(e0 / i)`, the mantissa shift and its half-away rounding, step 5's re-round
overflow, and step 6's marker, sign and zero-padded exponent field.

**Registered under:** `F-NUM-scientific` (FS-02).

## Intent

Ten cells, one format code and one value per cell from `A1` down. The first three are FS-02 §18's
own rows; the rest are halves of §8's steps that no §18 row reaches.

| cell | value | format code | expected | why it is here |
|---|---|---|---|---|
| `A1` | `12200000` | `0.00E+00` | `1.22E+07` | §18 **row 17** — plain normalised scientific, `i = 1` |
| `A2` | `12200000` | `##0.0E+0` | `12.2E+6` | §18 **row 18** — the engineering snap, `i = 3` |
| `A3` | `9.999` | `0.0E+0` | `1.0E+1` | §18 **row 48** — step 5's re-round overflow |
| `A4` | `12200000` | `0.00E-00` | `1.22E07` | `E-` emits no sign for a positive exponent |
| `A5` | `0.0000122` | `0.00E-00` | `1.22E-05` | …and does emit one for a negative exponent |
| `A6` | `0.0000122` | `##0.0E+0` | `12.2E-6` | the snap below 1 — see below |
| `A7` | `12200000` | `0.0E+000` | `1.2E+007` | step 6's zero-padding to `MinDigits` |
| `A8` | `1.22e100` | `0.0E+0` | `1.2E+100` | …and "more digits emitted if needed" |
| `A9` | `0` | `0.00E+00` | `0.00E+00` | step 1 — mantissa 0, exponent 0 |
| `A10` | `-12200000` | `0.00E+00` | `-1.22E+07` | step 6's mantissa through §7 step 8's sign |

`A6` is the discriminating case for step 3, and the negative exponent is what makes it one.
`floor(-5 / 3)` is `-2`, so the exponent snaps to `-6` and the mantissa carries two integer digits:
`12.2E-6`. C#'s `/` truncates towards zero and would answer `-1`, snapping to `-3` and rendering
`0.0E-3` — a different string for the same value. `A2` and `A6` share a format code and differ only
in the value, which is why `xl/styles.xml` carries one `numFmt` per **distinct** code with two
`cellXfs` entries pointing at it; `A1`, `A9` and `A10` share `0.00E+00` the same way.

`A3` is the only case step 5 fires in. `9.999` under one fraction digit rounds to `10.0`, which is
`≥ 10^1` and therefore not a mantissa `i = 1` admits, so the step divides by `10^i`, bumps the
exponent and re-rounds — `1.0E+1`. Taking the overflow test before the rounding instead of after it
renders `10.0E+0`.

## Ground truth

**FS-02 §18 rows 17, 18 and 48, which are normative and Excel-verified, plus §8's own numbered
steps.** No oracle reading is involved. `A4`/`A5` are step 6's sign rule stated in full ("`E+`:
always; `E-`: only if negative"); `A7`/`A8` are the same step's "zero-padded to `xd` digits (more
digits emitted if needed)"; `A9` is step 1's second sentence; `A6` is step 3's `floor` read as the
floor it says; `A10` is step 6's "emit mantissa per §7 steps 6–9" composed with §7 step 8.

Two readings of step 6 are worth naming, because the code takes one of them and the fixture pins it:

- **The exponent is emitted whole, at its marker.** Step 6 spells it as one quantity — "emit `|exp|`
  zero-padded to `xd` digits" — and `xd` is `ExponentToken.MinDigits`, the count of the placeholders
  after the marker. So each exponent placeholder is a unit of that width rather than a site of its
  own, and the pad character is the step's own zero whatever the code wrote. `A7` and `A8` are the
  two halves of that rule; no case here writes a `#` or `?` in the exponent, because §8 gives that
  spelling the same zero pad and there is nothing distinct to assert.
- **The mantissa's sign is §7 step 8's.** OPEN-17's two readings coincide here: a non-zero value has
  a mantissa of magnitude at least 1, so the mantissa can never round its own sign away the way §7's
  `0.0` on −0.04 does.

`E+0` and `.0E+0` — a scientific section with no mantissa integer placeholder, which step 3 would
divide by — are **not** in this fixture. §5 step 6 rejects them as grammar violations, they are
OPEN-15's territory, and `NumberFormatCompilerTests` owns them.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row. Each cell carries **its own** value, written
round-trip (`"R"`) in the invariant culture, which is the grammar FS-01 §4.3 parses `c/v` with; so
the double a case names and the double the workbook holds are the same bits, and
`ExpectedStringsFixtureTests` cross-checks both the code and the value per cell. ZIP entries are
written in a fixed order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`NumFixtureRegeneration` compares the committed bytes against what the generator produces, and
`spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Every code here is one Excel accepts, which is what distinguishes this fixture from
`NUM/invalid-formats`. The verdict is measured, not assumed: `spec/excel-verdicts.json` records it
from a `tools/fixture-verdicts probe` run against local desktop Excel, and the row names the build
that observed it.

What the probe does **not** establish is the rendered strings. It answers one question — does the
file load — and this fixture's expectations come from FS-02's text as set out above. Reading the
displayed strings back out of Excel is the later oracle tier (FS-13), and when it arrives the three
§18 rows here are the ones it can check against a published expectation.

## Expectation at this milestone

All ten cases run **render tier** through `ExpectedStringsFixtureTests`, the shared driver for every
`spec/fixtures/NUM/*/expected-strings.json`: each asserts the exact segment list, and `A1` also
asserts the value class, the colour override and the hash eligibility that every Number rendering
carries (§2, §17). All ten assert an empty warning multiset — §8 owns no W21xx row, because a
faithful rendering emits no diagnostic at all (§1).

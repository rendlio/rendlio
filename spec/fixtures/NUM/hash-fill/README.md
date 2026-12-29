# NUM/hash-fill

**Exercises:** FS-02 §17 rule 1 — which cells layout fills with `#` when their column is too narrow, one cell per kind
of value, and the two renderings that are a hash fill already.

**Registered under:** `F-NUM-hash-fill` (FS-02).

## Cells

Column A is three characters wide. The engine prints the value in full and says whether it may be hashed
(`numericHashEligible`); layout measures and decides. Four cells share `0.00`, so that the kind of the value
is the only difference between them.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `1234.567` | `0.00` | `1234.57` | — | a number: hashed |
| `A2` | `44927` | `m/d/yyyy` | `1/1/2023` | — | a date: hashed |
| `A3` | `abc` | `0.00` | `abc` | — | a text without a text section: never hashed |
| `A4` | `abc` | `@` | `abc` | — | a text through one: never hashed |
| `A5` | `1234.567` | `@` | `1234.567` | — | a number through `@`: Excel shortens or hashes it, and this engine prints it in full until layout can shorten (FS-02 OPEN-6) |
| `A6` | `TRUE` | `0.00` | `TRUE` | — | a boolean: hashed |
| `A7` | `#DIV/0!` | `0.00` | `#DIV/0!` | — | an error: hashed |
| `A8` | `(blank)` | `0.00` | *(nothing)* | — | a blank has nothing to hash |
| `A9` | `12` | `[<5]"low";[<10]"mid"` | `fill(#)` | W2105 | §6 rule 4: no section takes it, so it is a fill already |
| `A10` | `-1` | `m/d/yyyy` | `fill(#)` | W2106 | §10.1 rule 1: a negative date is one too |

## Ground truth

Excel 16.0.20625, read as `Range.Text` and printed on 2026-12-29: at three characters `##` for a number, a date,
a boolean, an error and a number under `@`; a text runs over. `spec/excel-strings/narrow-columns.tsv` holds
the readings.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

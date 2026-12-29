# NUM/conditions

**Exercises:** FS-02 §6 — which section takes a value, where the minus goes, and what happens when no section does.

**Registered under:** `F-NUM-condition` (FS-02).

## Cells

`fill(#)` is a cell full of `#`; how many there are is the column's (§17).

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `-3` | `[>=100]"big";0` | `-3` | — | §18 row 37 — what the condition leaves goes to the second section |
| `A2` | `7` | `[<5]"low";[<10]"mid"` | `mid` | — | §18 row 38 — the second condition holds |
| `A3` | `12` | `[<5]"low";[<10]"mid"` | `fill(#)` | W2105 | §18 row 39 — no section takes it |
| `A4` | `3` | `[<5]"low";[<10]"mid"` | `low` | — | the first condition holds |
| `A5` | `-5` | `[<0]0.0;0.0` | `5.0` | — | rule 5: only negatives meet `<0`, so the section prints no minus of its own |
| `A6` | `-5` | `[>100]"big";[<0]0.0` | `5.0` | — | the same for the second section |
| `A7` | `5` | `[>=100]"big";[<0]"neg";"other"` | `other` | — | the third section takes the rest |
| `A8` | `12` | `[Red][<5]0;[Blue][<10]0` | `fill(#)` | W2105 | no section, so no colour either |
| `A9` | `0` | `[=0]"zero";0.0` | `zero` | — | `=` compares exactly |
| `A10` | `0` | `[<>0]0.0;"zero"` | `zero` | — | `<>` on the very value |
| `A11` | `1500` | `[>=1000]0.0,;"small"` | `1.5` | — | the condition reads the raw value, not the one the comma divides |
| `A12` | `0.5` | `[<1]0%;"big"` | `50%` | — | nor the one the `%` multiplies |
| `A13` | `-5` | `0.0;[>100]"big"` | `fill(#)` | W2105 | rule 4: the first section takes only positives here, and no other takes −5 |

## Ground truth

Excel 16.0.20625 prints exactly these strings: every cell was read as `Range.Text` in a wide column, with
`en-US` settings, on 2026-12-29. The rules behind them are the sections of FS-02 named above.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

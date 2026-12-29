# NUM/fractions

**Exercises:** FS-02 §9 — the integer part, the fixed denominator, the search for a variable one, the hidden
fraction and the improper one.

**Registered under:** `F-NUM-fraction` (FS-02).

## Cells

`·` marks a space and `⌴(x)` the room of the character x, printed empty.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `0.5` | `# ?/?` | `·1/2` | — | §18 row 19 — an integer part of zero, dropped by `#`; its space stays |
| `A2` | `2.5` | `# ?/?` | `2·1/2` | — | §18 row 20 — the same fraction with an integer part |
| `A3` | `3.14159` | `# ??/??` | `3·⌴(0)1/7⌴(0)` | — | §18 row 21 — the last convergent, `1/7`, not the closer `14/99`: Excel takes no semiconvergent |
| `A4` | `0.26` | `# ?/16` | `·4/16` | — | §18 row 22 — step 2's fixed denominator |
| `A5` | `5` | `# ?/?` | `5·⌴(0)⌴(/)⌴(0)` | — | §18 row 23 — step 5's hidden fraction: a digit's room for each `?` |
| `A6` | `5` | `# 0/0` | `5·0/1` | — | §18 row 49 — a `0` in the numerator shows the fraction anyway |
| `A7` | `3.5` | `?/?` | `7/2` | — | an improper fraction |
| `A8` | `12.5` | `?/?` | `25/2` | — | the numerator prints in full past its placeholders |
| `A9` | `2.8` | `# 0/2` | `3·0/2` | — | step 4: 0.8 × 2 rounds to 2, so the integer part becomes 3, and the fraction is shown |
| `A10` | `2.8` | `# ?/2` | `3·⌴(0)⌴(/)⌴(0)` | — | the same, hidden; the fixed denominator keeps the room of one digit |
| `A11` | `-2.5` | `# ?/?` | `-2·1/2` | — | the minus stands before the whole section |
| `A12` | `-0.5` | `# ?/?` | `-·1/2` | — | and so it does when no integer digit is shown |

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

# NUM/general-11char

**Exercises:** FS-02 §11 — the `General` algorithm, reached through numFmtId 0, which a workbook uses without
declaring anything.

**Registered under:** `F-NUM-general` (FS-02).

## Cells

One format over many values; the pairs `A9`/`A10` and `A11`/`A12` stand on either side of a boundary.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `0` | `General` | `0` | — | §18 row 1 — zero |
| `A2` | `1234.567` | `General` | `1234.567` | — | §18 row 2 — the decimal branch, trailing zeros trimmed |
| `A3` | `1234567890123` | `General` | `1.23457E+12` | — | §18 row 3 — 13 integer digits, so scientific |
| `A4` | `123456789.123456` | `General` | `123456789.1` | — | §18 row 4 — the budget nearly spent on the integer side |
| `A5` | `0.000123456789` | `General` | `0.000123457` | — | §18 row 5 — nine decimals |
| `A6` | `1.2345e-05` | `General` | `0.000012345` | — | §18 row 6 — below 1e-4, and all its digits fit: written out |
| `A7` | `1e-05` | `General` | `0.00001` | — | the same with one digit |
| `A8` | `1` | `General` | `1` | — | the shortest integer |
| `A9` | `99999999999` | `General` | `99999999999` | — | eleven integer digits still fit |
| `A10` | `100000000000` | `General` | `1E+11` | — | twelve do not |
| `A11` | `0.0001` | `General` | `0.0001` | — | the decimal branch at its lower bound |
| `A12` | `9.999e-05` | `General` | `0.00009999` | — | just below that bound, and its digits fit |
| `A13` | `0.5` | `General` | `0.5` | — | the leading `0` of a value below 1 |
| `A14` | `1.0000000001` | `General` | `1` | — | rounding leaves only zeros behind the point, and the point goes with them |
| `A15` | `12345678901.6` | `General` | `12345678902` | — | no room for a decimal |
| `A16` | `-123456789.123456` | `General` | `-123456789.1` | — | the minus is outside the budget |
| `A17` | `-1234567890123` | `General` | `-1.23457E+12` | — | on the scientific branch too |

In a column too narrow for the string, Excel shortens it further. That is layout's part (FS-02
**OPEN-29**), and no cell here is about it.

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

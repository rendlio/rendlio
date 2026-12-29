# NUM/placeholders

**Exercises:** FS-02 §7 — rounding, the integer digits and their surplus, the three pads `0`, `#` and `?` — and
§6, the place of the minus.

**Registered under:** `F-NUM-placeholders` (FS-02).

## Cells

`·` marks a space and `⌴(x)` the room of the character x, printed empty.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `2.5` | `0` | `3` | — | §18 row 7 — half away from zero, not to even |
| `A2` | `-2.5` | `0` | `-3` | — | §18 row 8 — the same below zero |
| `A3` | `1234.567` | `#,##0.00` | `1,234.57` | — | §18 row 9 — rounding, grouping and two forced decimals together |
| `A4` | `12345` | `00000000` | `00012345` | — | §18 row 24 — placeholders without a digit pad with zeros |
| `A5` | `-5` | `"x"0.0` | `-x5.0` | — | §18 row 47 — the minus stands before the whole section, its literals included |
| `A6` | `0.5` | `#.##` | `.5` | — | step 3: an integer part of zero prints no digit under `#` |
| `A7` | `9.96` | `0.0` | `10.0` | — | step 2: the carry reaches the integer digits |
| `A8` | `1.5` | `??.??` | `⌴(0)1.5⌴(0)` | — | a `?` without a digit leaves the room of one, on either side |
| `A9` | `12345` | `0"\|"0` | `1234\|5` | — | step 3's surplus digits stand at the leftmost placeholder, in one run |
| `A10` | `-5` | `000.00` | `-005.00` | — | the minus stands before the padding zeros |
| `A11` | `-5` | `??0.0` | `-⌴(0)⌴(0)5.0` | — | and before the room of a `?` |
| `A12` | `1234.5` | `.00` | `1234.50` | — | step 4: no integer placeholder, and the integer digits are printed all the same |
| `A13` | `-0.04` | `0.0` | `0.0` | — | §6 rule 6: a number that rounds to zero loses its minus |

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

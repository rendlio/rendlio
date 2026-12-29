# NUM/ampm-case

**Exercises:** FS-02 §10.4 — the four spellings of the designator, each before and after noon.

**Registered under:** `F-NUM-date` (FS-02).

## Cells

Two serials, 06:00 and 18:00 on 2023-01-01.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `44927.25` | `h:mm AM/PM` | `6:00·AM` | — | the usual spelling |
| `A2` | `44927.75` | `h:mm AM/PM` | `6:00·PM` | — | the same after noon |
| `A3` | `44927.25` | `h:mm am/pm` | `6:00·AM` | — | small letters print the same `AM` |
| `A4` | `44927.75` | `h:mm am/pm` | `6:00·PM` | — | and the same `PM` |
| `A5` | `44927.25` | `hh:mm A/P` | `06:00·A` | — | the short one prints as it is written |
| `A6` | `44927.75` | `hh:mm A/P` | `06:00·P` | — | the same after noon |
| `A7` | `44927.25` | `hh:mm a/p` | `06:00·a` | — | in small letters too |
| `A8` | `44927.75` | `hh:mm a/p` | `06:00·p` | — | the same after noon |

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

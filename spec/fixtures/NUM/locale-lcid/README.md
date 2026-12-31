# NUM/locale-lcid

**Exercises:** FS-02 §15 — the `[$currency-locale]` modifier: the currency, the names it brings, numeral shapes and
calendars, a locale Excel does not know, and the two system formats.

**Registered under:** `F-NUM-locale` (FS-02).

## Cells

The engine culture is `en-US`. A locale changes the names of months and days, and no separator.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `44927` | `[$-407]dddd, d. mmmm yyyy` | `Sonntag,·1.·Januar·2023` | — | §18 row 27 — German names |
| `A2` | `1234.5` | `[$€-407]#,##0.00` | `€1,234.50` | — | §18 row 43 — the currency prints, and the separators stay the engine's |
| `A3` | `1234.5` | `[$-409]#,##0.00` | `1,234.50` | — | §18 row 44 — no currency |
| `A4` | `1234.5` | `[$USD -409]#,##0.00` | `USD·1,234.50` | — | a currency of several characters |
| `A5` | `1234.5` | `$#,##0.00` | `$1,234.50` | — | a bare `$` is a literal |
| `A6` | `1234.5` | `[$-41F]#,##0.00` | `1,234.50` | — | tr-TR changes no separator |
| `A7` | `1234.5` | `[$-0463]#,##0.00` | `1,234.50` | — | nor does ps-AF |
| `A8` | `1234.5` | `[$-04010409]#,##0.00` | `१,२३४.५०` | — | rule 1: the numeral shape 04 prints Devanagari digits |
| `A9` | `1234.5` | `[$-04010463]#,##0.00` | `१,२३४.५०` | — | whatever the locale beside it |
| `A10` | `44927` | `[$-F800]` | `Sunday,·January·1,·2023` | W2110 | rule 2: the machine's long date |
| `A11` | `44927.75` | `[$-F400]` | `6:00:00·PM` | W2110 | and its time |
| `A12` | `44927` | `[$-1F800]` | `Sunday,·January·1,·2023` | W2110 | a shape on top of it |
| `A13` | `44927` | `[$-F800]dddd, mmmm dd, yyyy` | `Sunday,·January·1,·2023` | W2110 | the spelling Excel itself writes: the date once, not twice |
| `A14` | `44927` | `[$-1080000]d/m/yyyy` | `1/1/2023` | W2103 | rule 1: a calendar this engine does not print; the Hebrew one, `8/4/5783` in Excel |
| `A15` | `1234.5` | `[$-FFFF]#,##0.00` | `1,234.50` | W2104 | rule 3: a locale Excel does not know |

## Ground truth

Excel 16.0.20625 prints these strings, `A14` excepted, which is reported: every cell was read as `Range.Text`
in a wide column, with `en-US` settings, on 2026-12-29, `A14` on 2026-12-31. `A10` to `A13` are what an `en-US` machine
prints; another machine prints its own date and time, and that is why they are reported (W2110).

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

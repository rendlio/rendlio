# NUM/invalid-formats

**Exercises:** FS-02 §4 and §5 — every diagnostic that is raised while a code is compiled, and the `General` that
replaces an invalid code.

**Registered under:** `F-NUM-general`, `F-NUM-subsecond`, `F-NUM-fill-skip`, `F-NUM-lang-modifier`,
`F-NUM-thai-calendar` (FS-02).

## Cells

Every cell holds 1234.5, noon on 1903-05-18.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `1234.5` | `0;0;0;0;0` | `1234.5` | W2101 | §3's four sections |
| `A2` | `1234.5` | `0"abc` | `1234.5` | W2101 | an unterminated quote |
| `A3` | `1234.5` | `300 × 0` | `1234.5` | W2109 | §4's limit of 255 UTF-16 units, which is this engine's own: Excel loads the code |
| `A4` | `1234.5` | `[>1]0;0;[<0]0` | `1234.5` | W2101 | a condition on a third section |
| `A5` | `1234.5` | `0@` | `1234.5` | W2101 | `@` beside a digit |
| `A6` | `1234.5` | `s.0000` | `0.000` | W2107 | more than three subsecond digits are cut to three |
| `A7` | `1234.5` | `*x0*y` | `1235fill(y)` | W2108 | of two fills in a section the last one counts |
| `A8` | `1234.5` | `ggge"年"` | `1903年` | — | outside Japan `e` is the year and `ggg` prints nothing |
| `A9` | `1234.5` | `B2mm/dd/yyyy` | `05/18/1903` | W2102 | the `B2` calendar: dropped, and the date is cut to the day, not rounded |
| `A10` | `1234.5` | `[ENG]0` | `1235` | W2102 | an unrecognised modifier of letters: dropped |
| `A11` | `1234.5` | `[123]0` | `1234.5` | W2101 | not letters: an invalid code |
| `A12` | `1234.5` | `[Color99]0` | `1234.5` | W2101 | a colour that does not exist: an invalid code |

## Ground truth

FS-02 §4, §5 and the Warning-codes table: most of these codes never reach Excel's own renderer, so there
is nothing to read. `A7` and `A8` are what Excel 16.0.20625 prints, read on 2026-12-29.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: refuses, by design

Excel refuses eight of the twelve codes, each measured alone: `A1`, `A2`, `A4`, `A5`, `A6`, `A10`, `A11`
and `A12`. A version Excel opens would be another fixture.

## Both verbs

`rendlio sheets diagnose` answers **exit 2** over these bytes, with the FS-02 ids at the counts the
conversion reports: `F-NUM-lang-modifier` 1, `F-NUM-thai-calendar` 1.
Each is decided while a code is compiled, so it needs no value formatted and no page.

`F-TXT-cjk` is reported by `convert` only (FS-09 §5): whether a face covers the characters is a fact about
the host's fonts, not about the file.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` drives both verbs over it.

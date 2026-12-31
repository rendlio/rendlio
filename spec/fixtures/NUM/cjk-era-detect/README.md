# NUM/cjk-era-detect

**Exercises:** FS-02 §4's era row, `[DBNum1..4]`, `B1`/`B2` and the Buddhist year, each printed as Excel prints it;
and the unrecognised bracketed modifier, which is dropped and reported.

**Registered under:** `F-NUM-cjk-era`, `F-NUM-thai-calendar`, `F-NUM-lang-modifier` (FS-02).

## Cells

Outside Japan there is no era: `e` is the four-digit year and `g` prints nothing, in Excel as here.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `44927` | `ggge"年"m"月"d"日"` | `2023年1月1日` | — | no locale, so no era: the year |
| `A2` | `44927` | `gge"年"m"月"d"日"` | `2023年1月1日` | — | the `gg` spelling |
| `A3` | `44927` | `ge"年"m"月"d"日"` | `2023年1月1日` | — | the `g` spelling |
| `A4` | `44927` | `gggee"年"m"月"d"日"` | `2023年1月1日` | — | the `ee` spelling |
| `A5` | `44927` | `ee"年"` | `2023年` | — | `ee` alone |
| `A6` | `44927` | `gggg"年"` | `年` | — | four `g` print nothing |
| `A7` | `44927` | `ggg` | *(nothing)* | — | a code of `g` alone prints nothing |
| `A8` | `1234.5` | `[DBNum1]0` | `1235` | — | CJK numerals without a CJK locale: Excel prints the plain digits too |
| `A9` | `1234.5` | `[DBNum2]#,##0.0` | `1,234.5` | — | the same with grouping |
| `A10` | `1234.5` | `[DBNum3]0.00` | `1234.50` | — | the same with decimals |
| `A11` | `44927` | `[DBNum4]m/d/yyyy` | `1/1/2023` | — | the same before a date |
| `A12` | `44927` | `B2mm/dd/yyyy` | `06/09/1444` | — | `B2`, the Muslim calendar |
| `A13` | `44927` | `B1yyyy-mm-dd` | `2023-01-01` | — | `B1` asks for the Gregorian calendar, which is what is printed |
| `A14` | `44927` | `ggge"年"B2m"月"d"日"` | `1444年6月9日` | — | an era and `B2` in one code |
| `A15` | `1234.5` | `[DBNum1]B1[DBNum2]0` | `1234.5` | W2101 | two modifiers of one kind: an invalid code |
| `A16` | `44927` | `[Red]ggge"年"m"月"d"日"` | `2023年1月1日` in red | — | the colour survives |
| `A17` | `1234.5` | `[ENG]0` | `1235` | W2102 | an unrecognised modifier of letters |
| `A18` | `1234.5` | `[XYZ]0` | `1235` | W2102 | the same, a plain typo |
| `A19` | `1234.5` | `[123]0` | `1234.5` | W2101 | not letters: an invalid code |
| `A20` | `1234.5` | `[Color99]0` | `1234.5` | W2101 | a colour that does not exist: an invalid code |
| `A21` | `44927` | `[$-411]ggge"年"m"月"d"日"` | `令和5年1月1日` | — | in Japan there is an era |
| `A22` | `44927` | `[$-411]gee"年"` | `R05年` | — | its letter, and `ee`: two digits |
| `A23` | `44927` | `[$-411][Red]gg` | `令` in red | — | the first sign of its name alone |
| `A24` | `44927` | `d/m/bbbb` | `1/1/2566` | — | the Buddhist year |
| `A25` | `1234.5` | `[DBNum1][$-804]0` | `一二三五` | — | CJK numerals in a locale that has them |

## Ground truth

What Excel 16.0.20625 prints, read on 2026-12-29 and 30, but for the codes Excel refuses to load: `A14`, `A15` and
`A17` to `A20`. Those are here for what is dropped and what the report says about it. `expected-strings.json`
states the feature, its status and its count for each cell. Eras and numerals in a workbook that Excel opens:
`NUM/calendars`.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: refuses, by design

Desktop Excel does not open this workbook. Six of its twenty-five codes are why, each measured alone:
`A14` and `A15`, which put an era or a `[DBNumN]` and a `B1`/`B2` into one code, and `A17` to `A20`.

## Both verbs

`rendlio sheets diagnose` answers **exit 2** over these bytes, with the one FS-02 id at the count the
conversion reports: `F-NUM-lang-modifier` 2. It is decided while a code is compiled, so it needs no value formatted and no page.

`F-TXT-cjk` is reported by `convert` only (FS-09 §5): whether a face covers the characters is a fact about
the host's fonts, not about the file.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` drives both verbs over it.

# NUM/calendars

**Exercises:** FS-02 §10.7, §4 and §15 — the eras of Japan, the two Muslim calendars and the Thai one, the numerals
`[DBNum1]` to `[DBNum4]` ask for, and the one locale a code has.

**Registered under:** `F-NUM-cjk-era`, `F-NUM-thai-calendar` (FS-02).

## Cells

`·` marks a space. `fill(#)` repeats the sign over the column. The engine culture is `en-US`, and every cell is
printed: the report has nothing to say but W2111 for the day that does not exist.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `43585` | `[$-411]ggge"年"m"月"d"日"` | `平成31年4月30日` | — | the last day of Heisei |
| `A2` | `43586` | `[$-411]ggge"年"m"月"d"日"` | `令和1年5月1日` | — | the first day of Reiwa: its year is 1 |
| `A3` | `43586` | `[$-ja-JP-x-gannen]ggge"年"m"月"d"日"` | `令和元年5月1日` | — | the same day where the tag asks for 元 |
| `A4` | `9856` | `[$-411]ge.m.d` | `S1.12.25` | — | the first day of Shōwa, by its letter |
| `A5` | `45291` | `[$-411]gge.mm.dd aaa` | `令5.12.31·日` | — | the first sign of the name, two digits, a short weekday |
| `A6` | `45291` | `[$-30411]yy/mm/dd` | `05/12/31` | — | calendar 03: the year of the era, whatever the locale |
| `A7` | `45061` | `B2d mmmm yyyy` | `25·شوال·1444` | — | `B2`: the Muslim calendar by rule, in Arabic |
| `A8` | `45061` | `[$-60409]d mmmm yyyy` | `25·Shawwal·1444` | — | calendar 06: the same day in English |
| `A9` | `45291` | `[$-1170401]B2d mmmm yyyy;@` | `18·جمادى·الثانية·1445` | — | calendar 17, and a `B2` that says nothing behind a `[$…]` |
| `A10` | `60` | `[$-60409]d mmmm yyyy` | fill(#) | W2111 | a day the Muslim calendar does not have |
| `A11` | `45061` | `[$-41E]d mmmm bbbb` | `15·พฤษภาคม·2023` | — | `b` behind a `[$…]` is the year of its calendar, which is ours |
| `A12` | `45061` | `[$-D07041E]d mmmm yyyy;@` | `๑๕·พฤษภาคม·๒๕๖๖` | — | calendar 07 and the Thai digits |
| `A13` | `45061` | `d/m/bbbb` | `15/5/2566` | — | `b` without a locale: 543 years ahead |
| `A14` | `45290` | `[DBNum1][$-804]yyyy"年"m"月"d"日"` | `二○二三年十二月三十日` | — | a year digit by digit, a month and a day written out |
| `A15` | `100100.5` | `[DBNum1][$-804]General` | `一十万○一百.五` | — | the number written out, a zero for the places left out |
| `A16` | `1234567` | `[DBNum2]"In words: "[$-804]General"元整"` | `In·words:·壹佰贰拾叁万肆仟伍佰陆拾柒元整` | — | the numerals of a contract, between two literals |
| `A17` | `1234` | `[DBNum3][$-804]General` | `１千２百３十４` | — | digits of full width, and the signs of the places |
| `A18` | `1234.5` | `[DBNum2][$-804]0.00` | `壹贰叁肆.伍零` | — | a placeholder prints digits one by one |
| `A19` | `100001000` | `[DBNum1][$-404]General` | `一億一千` | — | Taiwan: 億, and no zero for a whole group of four |
| `A20` | `11110` | `[DBNum1][$-411]General` | `一万千百十` | — | Japan: no one before ten, hundred and thousand |
| `A21` | `1234` | `[DBNum2][$-411]General` | `壱阡弐百参拾四` | — | Japan, `[DBNum2]` |
| `A22` | `0.8506944444444444` | `[DBNum1][$-411]h"時"mm"分"` | `二十時二十五分` | — | an hour and a minute written out |
| `A23` | `1234` | `[DBNum1][$-412]General` | `一千二百三十四` | — | Korea |
| `A24` | `1234` | `[DBNum4][$-804]General` | `1234` | — | `[DBNum4]` has ASCII digits |
| `A25` | `-15` | `[$-1E000804]General` | `-一十五` | — | the numerals by the high byte of the LCID, and a minus |
| `A26` | `43586` | `[>44000][$-407]d mmmm;d mmmm` | `1·Mai` | — | the second section takes the locale of the first one |
| `A27` | `43586` | `[>44000]0;[$-411]ggge` | `2019` | — | the locale of a second section is not read |
| `A28` | `43586` | `[>44000][$-7041E]0;[$-409]d mmm yyyy` | `1·พ.ค.·2562` | — | the Thai years for a section that has a tag of its own |

## Ground truth

Excel 16.0.20625 prints exactly these strings: every cell was read as `Range.Text` in a column of 48 characters,
with `en-US` settings, on 2026-12-30. `spec/excel-strings/number-formats.tsv` holds some eight thousand more.

The bundled fonts have no Chinese, Japanese, Korean, Arabic or Thai letters: without a font that has them the page
shows boxes, and the report names the cell (W5004).

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 0** where `rendlio sheets convert` answers **exit 2**, and
that is stated rather than accidental (FS-09 §5, FS-09 **OPEN-6**). `F-TXT-cjk` and `F-TXT-rtl` are this workbook's
only `unsupported` ids: which face covers a character is a fact about the host's fonts, and which cells a run shapes
one about the layout. A diagnose has neither. `tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` asserts it.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

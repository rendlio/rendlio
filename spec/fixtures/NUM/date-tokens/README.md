# NUM/date-tokens

**Exercises:** FS-02 §10.1 to §10.4 — serials, weekdays, the 1900 leap day, rounding, `m` as month or minutes, and
the 12-hour clock.

**Registered under:** `F-NUM-date` (FS-02).

## Cells

The serial 44927.3628125 is 2023-01-01 08:42:27: a misread `mm` shows as `01` where `42` belongs.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `44927` | `yyyy-mm-dd` | `2023-01-01` | — | §18 row 25 |
| `A2` | `44927.75` | `m/d/yy h:mm AM/PM` | `1/1/23·6:00·PM` | — | §18 row 26 |
| `A3` | `45000` | `mmmmm` | `M` | — | §18 row 28 — the first letter of the month |
| `A4` | `60` | `m/d/yyyy` | `2/29/1900` | — | §18 row 29 — 29 February 1900, a day that never was |
| `A5` | `0` | `m/d/yyyy` | `1/0/1900` | — | §18 row 30 — day zero |
| `A6` | `0.5` | `hh:mm:ss` | `12:00:00` | — | §18 row 31 — `mm` between hours and seconds |
| `A7` | `45000.5209` | `h:mm` | `12:30` | — | §18 row 35 — cut to the minute |
| `A8` | `44927.3628125` | `h:mm` | `8:42` | — | `m` after an hour is minutes |
| `A9` | `44927.3628125` | `mm:ss` | `42:27` | — | `m` before seconds is minutes |
| `A10` | `44927.3628125` | `m/d/yyyy h:mm` | `1/1/2023·8:42` | — | a month, then minutes |
| `A11` | `44927.3628125` | `yyyy-mm-dd` | `2023-01-01` | — | a month |
| `A12` | `44927.3628125` | `h` | `8` | — | §10.2 rule 2: the hour is cut, not rounded, at 08:42:27 |
| `A13` | `44927.3628125` | `hhh:sss` | `08:27` | — | runs of three or more behave as two |
| `A14` | `44927` | `ddddd mmmmmm` | `Sunday·January` | — | longer runs of `d` and `m` are the full names |
| `A15` | `0` | `ddd` | `Sat` | — | the weekday of day zero |
| `A16` | `0` | `dddd` | `Saturday` | — | the same in full |
| `A17` | `59` | `ddd d mmm yyyy` | `Tue·28·Feb·1900` | — | the day before the leap day that never was |
| `A18` | `60` | `dddd d mmmm yyyy` | `Wednesday·29·February·1900` | — | that day |
| `A19` | `61` | `ddd d mmm yyyy` | `Thu·1·Mar·1900` | — | the day after it, real again |
| `A20` | `44927` | `dddd, mmmm d, yyyy` | `Sunday,·January·1,·2023` | — | a real weekday |
| `A21` | `-1` | `m/d/yyyy` | `fill(#)` | W2106 | §10.1 rule 1: before 1900 there is no date |
| `A22` | `-0.4` | `hh:mm` | `fill(#)` | W2106 | nor a time |
| `A23` | `-0.4` | `m/d/yyyy` | `fill(#)` | W2106 | the value decides, not what it rounds to |
| `A24` | `44927` | `h:mm AM/PM` | `12:00·AM` | — | midnight is 12 |
| `A25` | `44927.5` | `h:mm AM/PM` | `12:00·PM` | — | noon is 12 |
| `A26` | `44927.25` | `hh:mm A/P` | `06:00·A` | — | the short designator, as written |
| `A27` | `44927.75` | `hh:mm A/P` | `06:00·P` | — | the same after noon |
| `A28` | `44927.25` | `hh:mm a/p` | `06:00·a` | — | in small letters |
| `A29` | `44927.75` | `hh:mm a/p` | `06:00·p` | — | the same after noon |
| `A30` | `44927.75` | `h:mm am/pm` | `6:00·PM` | — | `am/pm` prints the same `PM` as `AM/PM` |
| `A31` | `44927.75` | `h` | `18` | — | without a designator the clock has 24 hours |

§18 row 27 carries a locale and is `NUM/locale-lcid`'s.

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

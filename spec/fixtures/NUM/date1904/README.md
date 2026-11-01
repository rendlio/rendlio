# NUM/date1904

**Exercises:** FS-02 §10.1's 1904 rows, §10.1 rule 6's negative-serial half, and §10.5 rule 4 — the
1904 date system, including negative serials.

**Registered under:** `F-NUM-date1904`.

## Intent

Four cells at `A1`–`A4` and **seven** cases: three of the cells are asserted twice, once under each
date system, so the only thing that differs between a pair of expectations is the date system. That
is the shape `NUM/grouping-scaling` already uses for its two cultures.

**This is the only fixture in the repo whose workbook declares `workbookPr/@date1904="1"`** (FS-01
§4.4). The date system is a property of the workbook, so a fixture cannot assert the 1904 half any
other way — and the four cases that override it back to 1900 are stating what the *same bytes* would
render under the other system, which is exactly the comparison the 1904 rows are about.

1. **The 1 462-day offset (`A1`, two cases).** One serial, `44927`, under both systems:
   `2027-01-02` under 1904 and `2023-01-01` under 1900. The two dates are 1 462 days apart — 1 461
   real days plus §10.1's 1900 leap-bug day — which is the whole content of "the same serial means a
   different day in each system". `DateRenderingTests` pins the same identity from the other side
   (the same *day* is 1 462 serials apart).
2. **§10.5 rule 4's two halves (`A2`, two cases).** `-1.5` under `[h]:mm` is `-36:00` under 1904 —
   emit `-`, then rules 1–3 on `|t|` — and hash fill + **W2106** under 1900. One cell, one value, two
   rules.
3. **§10.1 rule 6 against rule 1 (`A3`, two cases).** `-1` under `m/d/yyyy`, a **date** section, is
   hash fill + **W2111** under 1904 and hash fill + **W2106** under 1900. See the next section: which
   code this is, is the one decision in this fixture that moved during implementation.
4. **The 1904 epoch itself (`A4`).** Serial `0` under 1904 is `Friday 1 January 1904` — a real date,
   where the 1900 system's serial 0 is the fictitious 1900-01-**00**. It also pins the first entry of
   §10.1's 1904 weekday table `[Fri,Sat,Sun,Mon,Tue,Wed,Thu]`, and it is the smallest serial the
   system has that is not negative.

## The negative 1904 date-token case emits W2111, and that is deliberate

FS-01 §4.4's normative mapping returns `InvalidDate` for every negative serial, with the comment
"FS-02 renders '#'-fill for date formats; negative elapsed-time formats are FS-02's duration path".
FS-02 §10.1 rule 1 words only the 1900 half of that and §10.5 rule 4 only the 1904 *elapsed* half, so
for a while there was no FS-02 sentence about a negative serial under 1904 in a **date** section, and
this work item was specified to emit **no warning** for it and to leave the report treatment to
RE-34/OPEN-10.

**That is no longer the case, and the fixture follows the FS rather than the work item.** FS-02
§10.1 **rule 6** — added by the §10.1–§10.4 child together with the emitter that raises it — now
words exactly this case: "a negative serial under **1904** in a date section — render as hash fill,
**W2111**", with `OPEN-19` owning what Excel really prints. So the case is neither silent nor
invented: it reports the code FS-02 publishes for it, and `A3`'s pair of cases is what pins that the
two systems report *different* codes for the same negative serial, because W2106's published wording
names the 1900 system and would be false here.

Nothing about W2106 was widened to reach this case, and no new code was invented for it.

## Ground truth

**FS-02 §10.1 (its 1904 rows and rule 6), §10.5 rule 4, and FS-01 §4.4's normative mapping — and
nothing else.** No §18 row is a 1904 row, so there is no Excel-verified expectation among these
seven; every one is derived from the numbered rules. The Gregorian arithmetic behind serial → date
was cross-checked against an independent implementation (`System.DateTime`) rather than against the
renderer under test, and `DateRenderingTests` sweeps the 1904 mapping against `Rendlio.Model`'s
normative one.

`A3`'s treatment is the documented fallback §10.1 rule 6 ships while **OPEN-19** is owed; if that
probe finds Excel prints something else, this pair of cases moves with rule 6.

**That probe has now run for `A3`, and it found something else.** RE-34 opened this very workbook in
desktop Excel at build 16.0.20326.20100: `A3` (`-1` under `m/d/yyyy`) prints **`-1/2/1904`** — a
signed date, not a hash fill — while a 1900 control hash-filled every negative serial it was given.
Record: `docs/internal/oracle-probes/FS-01-open-4-10.md` §7. So `A3`'s golden is a **known deviation
from measured Excel output**, not an unmeasured one, and it is stated here because this README is the
document that promised to carry it. The golden does not move with the measurement, deliberately: rule
6 is normative and engine-implemented, the correction is a two-module change spanning FS-01 §4.4's
`InvalidDate` boundary as well, and **FS-01 OPEN-10** carries it. Nothing is silent meanwhile — the
deviation renders with **W2111**, which is the report entry FS-00 §3 requires for exactly this. `A2`
(`-1.5` under `[h]:mm` → `-36:00`) was measured in the same run and is **confirmed**, so §10.5 rule
4's 1904 arm needs no change at all.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, whose project deliberately
references no engine project: a fixture whose bytes followed the code under test could not falsify
it. ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so the bytes
are reproducible; `NumFixtureRegeneration` compares the committed bytes against what the generator
produces, and `spec/excel-verdicts.json` pins them by SHA-256.

The only difference between this workbook and the twelve others the same generator writes is the
`<workbookPr date1904="1"/>` element and the cells themselves — same six parts, same element order,
same single font.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

## Excel verdict: opens

`workbookPr/@date1904` is an ordinary workbook setting Excel writes itself, the four codes are
ordinary date and elapsed formats, and the values are plain numbers — two of them negative, which is
a value a cell may hold whatever the format does with it. `spec/excel-verdicts.json` records the
observation and the Excel build that made it.

That the file opens is **not** a claim that Excel renders these cells the way
`expected-strings.json` says — and for the two negative-serial cells it is explicitly not. What Excel
prints for them is no longer unmeasured: RE-34's probe read both back (`A2` → `-36:00`, matching;
`A3` → `-1/2/1904`, where this fixture's golden hash-fills), and "Ground truth" above says what each
means. The verdict says only that the bytes are a workbook.

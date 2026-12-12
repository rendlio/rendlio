# NUM/date1904

**Exercises:** FS-02 §10.1's 1904 rows, §10.1 **rule 7**'s signed rendering of a negative serial, and
§10.5 rule 4 — the 1904 date system, including negative serials.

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
3. **§10.1 rule 7 against rule 1 (`A3`, two cases).** `-1` under `m/d/yyyy`, a **date** section, is
   `-1/2/1904` under 1904 — the sign, then the date of serial 1 — and hash fill + **W2106** under
   1900. One value, two rules, and only one of them a report entry: the pair is what pins that the
   two systems do not merely report *different codes* for a negative serial but disagree about
   whether it renders at all. See the next section.
4. **The 1904 epoch itself (`A4`).** Serial `0` under 1904 is `Friday 1 January 1904` — a real date,
   where the 1900 system's serial 0 is the fictitious 1900-01-**00**. It also pins the first entry of
   §10.1's 1904 weekday table `[Fri,Sat,Sun,Mon,Tue,Wed,Thu]`, and it is the smallest serial the
   system has that is not negative.

## `A3`'s 1904 case renders, and the road it took to get there

FS-01 §4.4's normative mapping returns `InvalidDate` for every negative serial, and for a while there
was no FS-02 sentence about a negative serial under 1904 in a **date** section at all — §10.1 rule 1
worded only the 1900 half and §10.5 rule 4 only the 1904 *elapsed* half. This fixture's `A3` has
therefore carried three different goldens, and the third is the measured one:

1. **No warning**, as the change that built this fixture specified, with the report treatment left
   to the OPEN row.
2. **Hash fill + W2111**, once FS-02 §10.1 **rule 6** was added and named exactly this case. That was
   the documented fallback, not an invention: it reported the code FS-02 published for it while
   `OPEN-19` owned what Excel really prints.
3. **`-1/2/1904`** — what Excel really prints. RE-34 opened *this very workbook* in desktop Excel at
   build 16.0.20326.20100 and read `A3` back: a signed date, not a hash fill, while a 1900 control
   hash-filled every negative serial it was given. Record:
   the unpublished oracle-probe record FS-01-open-4-10 §7. RE-778 moved the rule — FS-02 §10.1 **rule 7**
   — the engine and this golden together.

So `A3`'s 1904 case is no longer a deviation of any kind, and the **only** report entry left in the
seven cases is W2106's, on the two 1900 rows. W2111 is not this fixture's code any more: it now
covers serials past 9999-12-31 and nothing else, which is `OPEN-19`'s remaining half.

**What the pair still pins**, and why `A3` keeps two cases: the same bytes, the same value, the same
format code, and the two date systems disagree about whether a negative serial renders. Under 1900 it
is hash fill and W2106 — whose published wording names the 1900 system, so it would be false on the
other row — and under 1904 it is a signed date and no diagnostic at all. Nothing about W2106 was
widened to reach either, and no new code was invented for either.

## Ground truth

**FS-02 §10.1 (its 1904 rows, rule 1 and rule 7), §10.5 rule 4, and FS-01 §4.4's normative mapping.**
No §18 row is a 1904 row. Five of these seven expectations are derived from the numbered rules and
have no Excel reading behind them; the two on `A2` and `A3`'s 1904 cases are **measured**, by the
probe named below, and the rules they follow are worded from that measurement.

The Gregorian arithmetic behind serial → date was cross-checked against an independent
implementation (`System.DateTime`) rather than against the renderer under test, and
`DateRenderingTests` sweeps the 1904 mapping against `Rendlio.Model`'s normative one — asking it, on
the negative rows, the question §10.1 rule 7 asks it: the date of `|S|`.

`A2` (`-1.5` under `[h]:mm` → `-36:00`) and `A3` (`-1` under `m/d/yyyy` → `-1/2/1904`) were both read
back out of licensed Excel by RE-34, at build 16.0.20326.20100, from these very bytes. `A2` confirmed
§10.5 rule 4's 1904 arm exactly as written; `A3` contradicted §10.1 rule 6's fallback, and rule 7 is
what that contradiction became. Record: the unpublished oracle-probe record FS-01-open-4-10 §7, whose
§7.2 also carries the 7×7 grid both readings sit inside.

The other five expectations are still derived rather than measured, `A1`'s 1 462-day offset included,
and if a later probe finds Excel disagrees with one of them it moves the way `A3` just did.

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
`expected-strings.json` says. For the two negative-serial cells it happens to be one anyway, but by a
different route: RE-34's probe read both back (`A2` → `-36:00` and `A3` → `-1/2/1904`, and both are
now this fixture's goldens), and "Ground truth" above says which of the seven that covers and which
it does not. The verdict itself says only that the bytes are a workbook.

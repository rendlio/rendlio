# CF/time-period

## Intent

FS-04 §5.7's ten `timePeriod` windows, and the section's standing verdict on all of them: "always
status=approximated, W2503".

One sheet, `Dates`. Column A spans twenty-seven rows and holds twenty-six cells — row 27 carries
none, on purpose. One `conditionalFormatting` block over
`A1:A27` states ten `timePeriod` rules at **priorities 1–10, in §5.7's own table order** —

| priority | `@timePeriod` | priority | `@timePeriod` |
|---|---|---|---|
| 1 | `today` | 6 | `lastWeek` |
| 2 | `yesterday` | 7 | `nextWeek` |
| 3 | `tomorrow` | 8 | `thisMonth` |
| 4 | `last7Days` | 9 | `lastMonth` |
| 5 | `thisWeek` | 10 | `nextMonth` |

— none of them carrying `stopIfTrue`. Every cell therefore runs the whole list, so the set of
priorities that matched one row is the answer to all ten questions at once.

## The pinned reference date

**R = 2024-01-17**, a Wednesday.

§5.7 resolves R from the run's options (`--reference-date`, else `--deterministic`'s 2000-01-01,
else the conversion-time UTC date), so it is **not in this workbook**. Every test that reads this
fixture passes it in explicitly. That is the fixture's whole determinism story: the ten windows are
fixed geometry only because R is pinned, and a test that let R float would answer differently
tomorrow and flap the double-emission byte compare.

Three properties earn the date:

- **Midweek**, so `weekStart(R) = R − dow(R)` is a real subtraction. `dow = 3`, so §5.7's
  Sunday-start week opens on the 14th; a Monday-start reading, or one anchored at the *cell's*
  weekday, moves the boundary and the rows below catch it.
- **January**, so `lastMonth` is December **2023** — the month rows roll over a year end.
- Its neighbour is **February of a leap year**, so `nextMonth` contains a real 29 February.

Windows at that R: `today` = 01-17 · `yesterday` = 01-16 · `tomorrow` = 01-18 · `last7Days` =
01-11…01-17 · `thisWeek` = 01-14…01-20 · `lastWeek` = 01-07…01-13 · `nextWeek` = 01-21…01-27 ·
`thisMonth` = 2024-01 · `lastMonth` = 2023-12 · `nextMonth` = 2024-02.

## The cells

Rows 1–20 are calendar dates, written in the generator as dates and converted by FS-01 §4.4's own
mapping, so the file states what it means and no epoch is hand-computed. Each window has a row just
inside each of its ends and a row just outside it.

| row | value | matches (priorities) |
|---|---|---|
| A1 | 2023-12-01 | 9 |
| A2 | 2023-12-31 | 9 |
| A3 | 2024-01-06 | 8 |
| A4 | 2024-01-07 | 6, 8 |
| A5 | 2024-01-10 | 6, 8 |
| A6 | 2024-01-11 | 4, 6, 8 |
| A7 | 2024-01-13 | 4, 6, 8 |
| A8 | 2024-01-14 | 4, 5, 8 |
| A9 | 2024-01-16 | 2, 4, 5, 8 |
| A10 | 2024-01-17 | 1, 4, 5, 8 |
| A11 | 2024-01-17 13:45 | 1, 4, 5, 8 |
| A12 | 2024-01-18 | 3, 5, 8 |
| A13 | 2024-01-20 | 5, 8 |
| A14 | 2024-01-21 | 7, 8 |
| A15 | 2024-01-27 | 7, 8 |
| A16 | 2024-01-28 | 8 |
| A17 | 2024-01-31 | 8 |
| A18 | 2024-02-01 | 10 |
| A19 | 2024-02-29 | 10 |
| A20 | 2024-03-01 | — |
| A21 | serial `0` | — |
| A22 | serial `60` | — |
| A23 | serial `-5` | — |
| A24 | text `2024-01-17` | — |
| A25 | boolean `TRUE` | — |
| A26 | error `#N/A` | — |
| A27 | *no cell* | — |

A11 carries a time of day: it is the same day as A10 only because §5.7 reads `d = floor(serial)`.

A21–A23 are FS-04 **Open 21**'s three serial shapes — §4.4's day zero, its fictitious 1900 leap day
and an `InvalidDate` — and A24–A27 are the value classes §5.7's "when it is numeric" excludes. The
text in A24 is spelt as a date on purpose: a cell a human reads as 17 January 2024 still carries no
serial. Open 21's reasoning is pinned case by case in `CfTimePeriodTests`, against reference dates
that could have reached it; here the three simply fall on none of the ten windows R opens.

## The derived formulas

All ten rules state the same `<formula>` child, `FLOOR(A1,1)=TODAY()`. FS-04 §5: "For types other
than `cellIs` and `expression`, any `<formula>` children … are IGNORED; semantics come from
attributes only." One identical formula across ten rules is what makes that falsifiable — a matcher
that read it would give all ten the same answer, and the table above is ten different answers.

It is **hand-authored to occupy the slot ECMA-376 admits and is not a transcription of what any
producer writes**; nothing in this tree asserts that it is, and nothing depends on its text beyond
the ten copies being identical.

## Ground truth

FS-04 §5.7's table, W2503's row in the Warning-codes table, and the `F-CF-time-period` registry
entry. Targeted assertions in `tests/Rendlio.Layout.Tests/TimePeriodFixtureTests.cs`; the
boundaries, the calendar ends and Open 21's three shapes are in
`tests/Rendlio.Layout.Tests/CfTimePeriodTests.cs`.

**Gate G1's second criterion reaches this fixture too** — URS §2 requires the compat report to flag
every deliberately-deviating fixture — so the two halves are asserted separately: **W2503** fires
once per rule with FS-04's own wording and the resolved R in its `{date}` hole, and
`F-CF-time-period` is recorded **`approximated`**, count 10, with a detail naming that date. Both
hold *even when nothing matches*: a run at the deterministic default 2000-01-01 highlights not one
of the twenty-seven rows and still reports all ten.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.TimePeriod`). No theme part, for the reason `spec/fixtures/README.md` §3 gives.

## Excel verdict: opens

Observed, not assumed — the ledger row in `spec/excel-verdicts.json` records the build. Nothing here
is meant to be refused: an ordinary workbook of serials with ten ordinary `cfRule`s over them.

Note that opening it in Excel does **not** reproduce the table above. Excel anchors `timePeriod` at
its own machine date, and this fixture's expectations are anchored at the pinned R — so the two
agree only on a machine whose date is 2024-01-17. The verdict is about the file loading, not about
what it highlights.

## Expectation at this milestone

- The ten rules come back at priorities 1–10 carrying §5.7's ten `@timePeriod` values in order.
- Each row matches exactly the priorities the table above lists, at R = 2024-01-17.
- **W2503** fires ten times — once per rule — as `info`, located at `Dates!A1:A27`.
- `F-CF-time-period` is recorded `approximated`, count 10, at that location, with a detail naming R.
- Rows A21–A27 match nothing, and no warning is raised about them.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.987**. The rules of this workbook paint nothing on the
day the page was made.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.

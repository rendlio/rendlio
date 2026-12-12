# NUM/date-tokens

**Exercises:** FS-02 §10.1 (serial mapping, both weekday tables, the 1900 leap-bug ladder), §10.2
(round before decompose), §10.3 (`m` versus `mm`) and §10.4 (12-hour switching and the designator
spellings) — the whole non-elapsed date renderer.

**Registered under:** `F-NUM-date`.

## Intent

Thirty-one cells at `A1`–`A31`, one per case in `expected-strings.json` and in the same order. Each
carries its own format code and its own cached value, because a date fixture with one value could
not reach a second serial and the two fictitious dates are the point.

The cases fall into six groups.

1. **FS-02 §18's date rows — 25, 26, 28, 29, 30, 31 and 35.** Row 27 is deliberately absent: its
   `[$-407]` is a §15 locale modifier, so FS-02's Fixtures table gives it to `NUM/locale-lcid`.
2. **§10.3's matrix**, one serial (`44927.3628125` = 2023-01-01 08:42:27) through `h:mm`, `mm:ss`,
   `m/d/yyyy h:mm` and `yyyy-mm-dd`. The value is chosen so a mis-read `mm` is loud rather than
   coincidental: as minutes it prints `42`, as a month `01`, and `yyyy-mm-dd` would print `2023-42-01`
   if the disambiguation ran the wrong way.
3. **§10.2 step 2's rounding**, on the same serial: `h` alone displays hours, so the value rounds to
   the hour and 08:42:27 prints `9`. `hhh:sss` beside it pins §4's "runs ≥ 3 behave as the 2-run".
4. **§10.1's weekday table** across serials 0, 59, 60 and 61 — the fictitious 1900-01-00 and
   1900-02-29 and the real dates either side of them — plus serial 44927, where the table has caught
   up with the real calendar.
5. **§10.1 rule 1's hash fill, and what the rule is applied to.** `-0.4` is here twice, under
   `hh:mm` and under `m/d/yyyy`, and **both** cells hash with W2106. That pair is the assertion:
   the two codes give §10.2 step 2 two different units, and step 2 takes the value to −576 minutes
   under one and to serial 0 under the other, so a renderer that read rule 1 off step 2's rounded
   serial would hash the first and print `1/0/1900` for the second. Rule 1's subject is the serial
   the cell carries — measured, RE-34's 1900 control hash-filled every negative it was given down
   to −1×10⁻⁷ — so the displayed unit cannot move the answer, and a renderer that let it would
   part these two cells.
6. **§10.4**'s four designator spellings — `AM/PM` at midnight and noon (both `12`), `A/P` and
   `a/p` each at an AM and a PM hour, and the lowercase `am/pm` at a PM hour **only** (`A30`; its AM
   hour is the one cell OPEN-7's probe input still lacks, see §"Ground truth") — plus a code with
   no designator at all (`18`, so the switch really is opt-in).

## Ground truth

**FS-02 §18's rows and §10's normative tables, and nothing else.** No oracle reading is involved and
none is claimed: every expected string here is derived from the numbered rules of §10.1–§10.4 and,
for the seven §18 rows, from §18's own "expected output" column, which is the Excel-verified one.

Two consequences of the FS text are worth naming, because a reader could otherwise mistake them for
transcription slips:

- **`m/d/yyyy` on `-0.4` hashes even though §10.2 step 2 rounds it to serial 0.** Step 2 runs
  *before* step 3 takes the serial, so a rule 1 read off *that* serial would find it non-negative
  and print `1/0/1900`. Rule 1 is read off the value the cell carries instead, and that is not a
  transcription slip but the reading RE-34's grid measured: the 1900 column hash-filled −1×10⁻⁷, a
  magnitude step 2 rounds away at *every* unit either kind of section can display
  (the unpublished oracle-probe record FS-01-open-4-10 §7.2).
- **`yyyy-mm-dd` on a fractional serial rounds the day rather than truncating it.** §10.2 step 1
  makes the finest displayed unit 86 400 s for a date-only code and step 2 rounds at it. The value
  used here (`44927.3628125`) is below the half-day mark so the day does not move, but a value above
  it would move; no §18 row exercises that, and this fixture makes no claim about it.

One case is a **provisional reading** the FS ships while a probe is owed, and it names the row that
owns it so the probe's owner finds every site it has to flip:

- **`A30` (`h:mm am/pm` → `6:00 PM`) is the lowercase-designator reading — OPEN-7.** §10.4 says
  `AM/PM` in *any* letter case renders the culture designators, so the lowercase spelling prints
  `PM` here. Whether Excel lowercases them for the lowercase spelling is unmeasured; OPEN-7's own
  fixture is `NUM/ampm-case`, and this cell is the second site its resolution has to flip.

The Gregorian arithmetic behind the serial → date step was cross-checked against an independent
implementation (`System.DateTime`) rather than against the renderer under test.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, whose project deliberately
references no engine project: a fixture whose bytes followed the code under test could not falsify
it. ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so the bytes
are reproducible; `NumFixtureRegeneration` compares the committed bytes against what the generator
produces, and `spec/excel-verdicts.json` pins them by SHA-256.

`m/d/yyyy`, `yyyy-mm-dd`, `h:mm`, `h`, `ddd d mmm yyyy`, `h:mm AM/PM` and the two `A/P`/`a/p` codes each
appear on more than one cell, over different values; `h:mm am/pm` appears on one. The styles part
declares every distinct code once and points each cell's `xf` at the right one, which is what a real
workbook does.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

## Excel verdict: opens

Every code here is an ordinary Excel date format and every value is an ordinary number, so the
workbook is a plain readable one — unlike this area's other two fixtures, whose refusal is their
subject. `spec/excel-verdicts.json` records the observation and the Excel build that made it.

That the file opens is **not** a claim that Excel renders these cells the way
`expected-strings.json` says. The expectations are FS-02's, per §"Ground truth" above; the verdict
says only that the bytes are a workbook.

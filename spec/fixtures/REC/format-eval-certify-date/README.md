# REC/format-eval-certify-date

**Exercises:** FS-11 §6 rule 1 — the `formatting` scope's certification, whose oracle is **the
values Excel SAVED**. Thirteen date functions, plus the clock binding. **`input-1904.xlsx` is the same measurement under FS-01 §4.4's other epoch** and carries the twelve rows whose answer moves with it; the two files' serials differ by exactly 1,462.

The `TODAY()` and `NOW()` rows are the only rows in any of these fixtures where `E` and `F` differ, and they differ in one stated way: the helper states `DATE(2026,9,11)` literally where the expression states the clock call, so the saved value is date-independent and a run at `--reference-date 2026-09-11` agrees with it. That is FS-11 §2.7 (d)'s binding measured rather than assumed.

**Registered under:** `F-REC-format-eval` (FS-11 — "CF/defined-name expressions evaluated through
the external engine against cached values").

## Shape

One sheet, one certification row per line, and every row states its expression **twice**:

| column | holds |
|---|---|
| `A`–`D` | the row's inputs — literal, or a CELL FORMULA where the input has to be an error or a string Excel would otherwise coerce |
| `E` | the expression as an ordinary **cell formula**. Excel computed it and saved the result in this cell's `<v>`. **This is the oracle.** |
| `F` | `formulaText` — the same expression as a **string**, without the leading `=`, which is how ECMA-376 spells a `cfRule/formula` and therefore how `IRecalcEngine.PrepareExpression` is handed one |
| `G` | `functions` — what the row certifies, comma-separated. **Empty** for a row certifying an operator, or a name whose profile spelling is open |
| `H` | `verdict` — `certified` or `not-certified`, **measured** |
| `I` | `note` — what the row is for, and for a `not-certified` row what the two answers were |

`F` is repeated rather than read back out of `E`'s `f` element because FS-11 §2.4 tokenises formula
text for **detection** only: reading `f` in order to *replay* it through the engine would be
evaluation-by-Rendlio if engine code did it (§1 constraint 1). The certification suite does it, out
of a column the fixture states, and engine code never reads a fixture.

`H` is not the fixture marking its own homework. The suite asserts the **measured** agreement equals
it **from both sides** — a `certified` row that regresses is red, and so is a `not-certified` row the
engine learns to answer, which is what stops the memo's "not certified" list going quietly stale.

## Rows

| row | inputs | `formulaText` | Excel saved | functions | verdict | note |
|---|---|---|---|---|---|---|
| 2 |  | `TODAY()` | `46276` | TODAY | certified | CLOCK ROW: the helper states the reference date literally; the engine binds TODAY() to R (FS-11 section 2.7 d) |
| 3 |  | `NOW()` | `46276` | NOW | certified | CLOCK ROW: NOW() is R at midnight UTC, so it carries no fractional part |
| 4 |  | `TODAY()+7` | `46283` | TODAY | certified | CLOCK ROW: arithmetic on the bound date |
| 5 | A=2026, B=9, C=11 | `DATE(A5,B5,C5)` | `46276` | DATE | certified | the serial of an ordinary date |
| 6 | A=2026, B=13, C=1 | `DATE(A6,B6,C6)` | `46388` | DATE | certified | month 13 rolls into the next year |
| 7 | A=2026, B=9, C=0 | `DATE(A7,B7,C7)` | `46265` | DATE | certified | day 0 is the last day of the previous month |
| 8 | A=46276 | `DAY(A8)` | `11` | DAY | certified | component of a serial |
| 9 | A=46276 | `MONTH(A9)` | `9` | MONTH | certified | component of a serial |
| 10 | A=46276 | `YEAR(A10)` | `2026` | YEAR | certified | component of a serial |
| 11 | A=46276, B=1 | `WEEKDAY(A11,B11)` | `6` | WEEKDAY | certified | return type 1 — Sunday is 1 |
| 12 | A=46276, B=2 | `WEEKDAY(A12,B12)` | `5` | WEEKDAY | certified | return type 2 — Monday is 1 (the Gantt weekend rule uses it) |
| 13 | A=46276, B=3 | `WEEKDAY(A13,B13)` | `4` | WEEKDAY | certified | return type 3 — Monday is 0 |
| 14 | A=46276 | `WEEKDAY(A14)` | `6` | WEEKDAY | certified | the omitted return type defaults to 1 |
| 15 | A=46276, B=1 | `WEEKNUM(A15,B15)` | `37` | WEEKNUM | certified | weeks begin on Sunday |
| 16 | A=46276, B=2 | `WEEKNUM(A16,B16)` | `37` | WEEKNUM | certified | weeks begin on Monday |
| 17 | A=46276, B=0 | `EOMONTH(A17,B17)` | `46295` | EOMONTH | certified | end of this month |
| 18 | A=46276, B=-1 | `EOMONTH(A18,B18)` | `46265` | EOMONTH | certified | end of the previous month |
| 19 | A=46276, B=3 | `EDATE(A19,B19)` | `46367` | EDATE | certified | three months on |
| 20 | A=46053, B=1 | `EDATE(A20,B20)` | `46081` | EDATE | certified | a month end that has no 31st to land on |
| 21 | A=="2026-09-11" -> 2026-09-11 | `DATEVALUE(A21)` | `46276` | DATEVALUE | certified | an ISO date as TEXT — the input is a formula because Value2 would parse a bare date string into a serial |
| 22 | A=="not a date" -> not a date | `DATEVALUE(A22)` | `#VALUE!` | DATEVALUE | not-certified | text that is not a date. MEASURED: Excel saves #VALUE!; the engine FAULTS (ERR_ENGINE) instead of answering with the error, which under FS-11 section 2.7 (g) case 2 refuses the whole rule |
| 23 | A=46276, B=5 | `WORKDAY(A23,B23)` | `46283` | WORKDAY | certified | five working days on, weekends skipped |
| 24 | A=46276, B=-5 | `WORKDAY(A24,B24)` | `46269` | WORKDAY | certified | five working days back |
| 25 | A=46266, B=46295 | `NETWORKDAYS(A25,B25)` | `22` | NETWORKDAYS | certified | a whole month of working days |
| 26 | A=46295, B=46266 | `NETWORKDAYS(A26,B26)` | `-22` | NETWORKDAYS | certified | reversed bounds are negative |
| 27 |  | `WEEKDAY(DATE(2026,9,11),2)` | `5` | WEEKDAY,DATE | certified | the Gantt weekend rule, with its own literal date |

### `input-1904.xlsx` — the same rows under the 1904 date system

| row | inputs | `formulaText` | Excel saved | functions | verdict | note |
|---|---|---|---|---|---|---|
| 2 |  | `TODAY()` | `44814` | TODAY | certified | CLOCK ROW: the helper states the reference date literally; the engine binds TODAY() to R (FS-11 section 2.7 d) |
| 3 |  | `NOW()` | `44814` | NOW | certified | CLOCK ROW: NOW() is R at midnight UTC, so it carries no fractional part |
| 4 | A=2026, B=9, C=11 | `DATE(A4,B4,C4)` | `44814` | DATE | certified | the serial of an ordinary date |
| 5 | A=44814 | `DAY(A5)` | `11` | DAY | certified | component of a serial |
| 6 | A=44814 | `MONTH(A6)` | `9` | MONTH | certified | component of a serial |
| 7 | A=44814 | `YEAR(A7)` | `2026` | YEAR | certified | component of a serial |
| 8 | A=44814, B=1 | `WEEKDAY(A8,B8)` | `6` | WEEKDAY | certified | return type 1 — Sunday is 1 |
| 9 | A=44814, B=2 | `WEEKDAY(A9,B9)` | `5` | WEEKDAY | certified | return type 2 — Monday is 1 (the Gantt weekend rule uses it) |
| 10 | A=44814, B=0 | `EOMONTH(A10,B10)` | `44833` | EOMONTH | certified | end of this month |
| 11 | A=44814, B=3 | `EDATE(A11,B11)` | `44905` | EDATE | certified | three months on |
| 12 | A=="2026-09-11" -> 2026-09-11 | `DATEVALUE(A12)` | `44814` | DATEVALUE | certified | an ISO date as TEXT — the input is a formula because Value2 would parse a bare date string into a serial |
| 13 | A=44814, B=5 | `WORKDAY(A13,B13)` | `44821` | WORKDAY | certified | five working days on, weekends skipped |

## What a `not-certified` row costs

Nothing on the page and nothing silently: a function with no passing row is **absent from
`spec/recalc-profile-v1.yaml`**, so FS-11 §2.7 (c) row 1 refuses every rule that names it and the
refusal is reported. §6 rule 4 prefers that to a silent approximation. The measured numbers are in
[`docs/internal/discovery/RE-1153-certification.md`](../../../../docs/internal/discovery/RE-1153-certification.md).

## Excel verdict

**opens.** Desktop Excel **authored** these bytes, so it opening them is not a surprise; what the
`spec/excel-verdicts.json` row records is that the committed bytes are still the ones Excel wrote.
Nothing in the package is meant to be refused. Deflated rather than stored, and carrying `docProps/`,
a theme part and a calc chain — an Excel save writes all four.

## Provenance

`tools/oracle-probe/fs11-format-eval-certify.ps1 -Verb author` (rows in
`fs11-format-eval-certify-rows.ps1`), on desktop Excel 16.0.20326 under FS-13 §2.2's pinned
settings. The saved bytes **are** the fixture; nothing in this repository re-packs them.

`-Verb verify` re-derives the table above from these bytes without Excel, and cross-checks that
`E`'s formula is `F`'s text with a leading `=` — the one exception being the clock rows, where the
helper states `DATE(2026,9,11)` exactly where the expression states `TODAY()` or `NOW()`, and
substituting it back has to reproduce `E`.

**`author` is not idempotent.** An Excel save embeds the build, the save timestamp and the authoring
identity, so re-authoring changes the bytes and therefore the ledger's SHA-256. Re-author only to
change what the fixture IS.

## Assertions

`native/tests/Rendlio.Recalc.Native.Tests/FormattingProfileCertificationTests.cs`, in the **native
lane** — outside `rendlio.sln`, with no row in `spec/test-assemblies.json`. The one command that
runs it:

```bash
pwsh -File tools/recalc-shim/build.ps1
dotnet test native/native.sln
```

`tests/Rendlio.Ooxml.Tests/FormatEvalCertifyFixtureTests.cs`, **inside `rendlio.sln`** and therefore
run on every change, holds the half of the same contract that needs no formula engine: this
workbook's row count and row shape — each expression stated twice and the two agreeing, a saved
value in `E`, one of the two verdicts, a note — and the set of functions a `certified` row names,
measured against `scopes.formatting` in `spec/recalc-profile-v1.yaml`. It also holds the 1904
declaration — `input-1904.xlsx` states the other epoch and its siblings do not — and resolves this
workbook's `certifiedBy` anchors: an entry naming `#rowN` here has to land on the row that certifies
that function, at the verdict `certified`.

```bash
dotnet test tests/Rendlio.Ooxml.Tests
```

# REC/format-eval-certify-text

**Exercises:** FS-11 §6 rule 1 — the `formatting` scope's certification, whose oracle is **the
values Excel SAVED**. Fourteen text functions, with eleven `TEXT` format rows: dates and parts of dates, fixed decimals, thousands, percentages and an explicit `[$-409]` locale id.

**Registered under:** `F-REC-format-eval` (FS-11 — "CF/defined-name expressions evaluated through
the external engine against cached values").

## Shape

One sheet, one certification row per line, and every row states its expression **twice**:

| column | holds |
|---|---|
| `A`–`D` | the row's inputs — literal, or a CELL FORMULA where the input has to be an error or a string Excel would otherwise coerce |
| `E` | the expression as an ordinary **cell formula**. Excel computed it and saved the result in this cell's `<v>`. **This is the oracle.** |
| `F` | `formulaText` — the same expression as a **string**, without the leading `=`, which is how ECMA-376 spells a `cfRule/formula` and therefore how `IRecalcEngine.PrepareExpression` is handed one |
| `G` | `functions` — what the row certifies, comma-separated. **Empty** for a row certifying an operator |
| `H` | `verdict` — `certified` or `not-certified`, **measured** |
| `I` | `note` — what the row is for, and for a `not-certified` row what the two answers were |

`F` is repeated rather than read back out of `E`'s `f` element because FS-11 §2.4 tokenises formula
text for **detection** only: reading `f` in order to *replay* it through the engine would be
evaluation-by-Rendlio if engine code did it (§1 constraint 1). The certification suite does it, out
of a column the fixture states, and engine code never reads a fixture.

`H` is not the fixture marking its own homework. The suite asserts the **measured** agreement equals
it **from both sides** — a `certified` row that regresses is red, and so is a `not-certified` row the
engine learns to answer.

## Rows

| row | inputs | `formulaText` | Excel saved | functions | verdict | note |
|---|---|---|---|---|---|---|
| 2 | A=46276 | `TEXT(A2,"yyyy-mm-dd")` | `"2026-09-11"` | TEXT | certified | an ISO date format |
| 3 | A=1234.5678 | `TEXT(A3,"0.00")` | `"1234.57"` | TEXT | certified | fixed decimals, rounded |
| 4 | A=1234567 | `TEXT(A4,"#,##0")` | `"1,234,567"` | TEXT | certified | a thousands separator |
| 5 | A=46276 | `TEXT(A5,"[$-409]mmm")` | `"Sep"` | TEXT | not-certified | an explicit en-US locale id. MEASURED: Excel saves "Sep"; the engine answers "46276" — it does not recognise the [$-409] prefix and falls back to the serial |
| 6 | A=0.1234 | `TEXT(A6,"0.0%")` | `"12.3%"` | TEXT | not-certified | a percentage. MEASURED: Excel saves "12.3%"; the engine answers "12%" — the fractional digit of the format is dropped |
| 7 | A=46276 | `TEXT(A7,"mm/dd/yyyy")` | `"09/11/2026"` | TEXT | certified | a US date format |
| 8 | A=2.5 | `TEXT(A8,"0")` | `"3"` | TEXT | certified | a half rounds away from zero |
| 9 | A=Hello | `LEN(A9)` | `5` | LEN | certified | character count |
| 10 | A=Hello, B=3 | `LEFT(A10,B10)` | `"Hel"` | LEFT | certified | a prefix |
| 11 | A=Hello | `LEFT(A11)` | `"H"` | LEFT | certified | the omitted count defaults to one |
| 12 | A=Hello, B=2 | `RIGHT(A12,B12)` | `"lo"` | RIGHT | certified | a suffix |
| 13 | A=Hello, B=2, C=3 | `MID(A13,B13,C13)` | `"ell"` | MID | certified | a middle run |
| 14 | A=Hello, B=4, C=99 | `MID(A14,B14,C14)` | `"lo"` | MID | certified | a count past the end is truncated, not an error |
| 15 | A=Hello | `UPPER(A15)` | `"HELLO"` | UPPER | certified | upper case |
| 16 | A=HeLLo | `LOWER(A16)` | `"hello"` | LOWER | certified | lower case |
| 17 | A=  pad   | `TRIM(A17)` | `"pad"` | TRIM | certified | leading and trailing spaces go |
| 18 | A=a  b | `TRIM(A18)` | `"a b"` | TRIM | certified | interior runs collapse to one space |
| 19 | A=a, B=b | `CONCATENATE(A19,B19)` | `"ab"` | CONCATENATE | certified | two arguments |
| 20 | A=x, B=y, C=z | `CONCATENATE(A20,B20,C20)` | `"xyz"` | CONCATENATE | certified | three arguments |
| 21 | A=a, B=b | `A21&B21` | `"ab"` |  | certified | the & OPERATOR — certifies no function name, so it adds nothing to the profile |
| 22 | A=abc, B=ABC | `EXACT(A22,B22)` | `FALSE` | EXACT | certified | case matters to EXACT where it does not to = |
| 23 | A=abc, B=abc | `EXACT(A23,B23)` | `TRUE` | EXACT | certified | identical |
| 24 | A=hello world, B=o | `FIND(B24,A24)` | `5` | FIND | certified | case-sensitive, first hit |
| 25 | A=hello world, B=O | `FIND(B25,A25)` | `#VALUE!` | FIND | certified | no case-insensitive hit, so #VALUE! |
| 26 | A=hello world, B=O | `SEARCH(B26,A26)` | `5` | SEARCH | certified | case-insensitive, first hit |
| 27 | A=hello world, B=o, C=0 | `SUBSTITUTE(A27,B27,C27)` | `"hell0 w0rld"` | SUBSTITUTE | certified | every occurrence |
| 28 | A=hello world, B=o, C=0, D=2 | `SUBSTITUTE(A28,B28,C28,D28)` | `"hello w0rld"` | SUBSTITUTE | certified | the nth occurrence only |
| 29 | A=="123.5" -> 123.5 | `VALUE(A29)` | `123.5` | VALUE | certified | a numeral as TEXT — a formula, because Value2 would store a bare "123.5" as the number |
| 30 | A=not a number | `VALUE(A30)` | `#VALUE!` | VALUE | certified | text that is not a numeral, so #VALUE! |
| 31 | A=46276 | `TEXT(A31,"ddd")` | `"Fri"` | TEXT | certified | the day of the week, as a calendar heads its columns |
| 32 | A=46276 | `TEXT(A32,"mmmm")` | `"September"` | TEXT | certified | the month |
| 33 | A=1234.5678 | `TEXT(A33,"#,##0.00")` | `"1,234.57"` | TEXT | certified | thousands and decimals |
| 34 | A=0.125 | `TEXT(A34,"0%")` | `"13%"` | TEXT | certified | a whole percentage |

## What a `not-certified` row costs

Nothing on the page and nothing silently: a function with no passing row is **absent from
`spec/recalc-profile-v1.yaml`**, so FS-11 §2.7 (c) row 1 refuses every rule that names it and the
refusal is reported. So does a call in a form that file's `argForms` do not state. §6 rule 4 prefers
that to a silent approximation.

## Excel verdict

**opens.** Desktop Excel **authored** these bytes, so it opening them is not a surprise; what the
`spec/excel-verdicts.json` row records is that the committed bytes are still the ones Excel wrote.
Nothing in the package is meant to be refused. Deflated rather than stored, and carrying `docProps/`,
a theme part and a calc chain — an Excel save writes all four.

## Provenance

`tools/oracle-probe/fs11-format-eval-certify.ps1 -Verb author` (rows in
`fs11-format-eval-certify-rows.ps1`), on desktop Excel 16.0.20625 under FS-13 §2.2's pinned
settings. The saved bytes **are** the fixture, less who saved them and in which folder, which the
driver takes out.

`-Verb verify` re-derives the table above from these bytes without Excel, and cross-checks that
`E`'s formula is `F`'s text with a leading `=` — the one exception being the clock rows, where the
helper states `DATE(2026,9,11)` exactly where the expression states `TODAY()` or `NOW()`, and
substituting it back has to reproduce `E`.

**`author` is not idempotent.** An Excel save embeds the build and the save timestamp, so re-authoring changes the bytes and therefore the ledger's SHA-256. Re-author only to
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
measured against `scopes.formatting` in `spec/recalc-profile-v1.yaml`. It also resolves this
workbook's `certifiedBy` anchors: an entry naming `#rowN` here has to land on the row that certifies
that function, at the verdict `certified`.

```bash
dotnet test tests/Rendlio.Ooxml.Tests
```

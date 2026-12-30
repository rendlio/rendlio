# REC/format-eval-certify-math

**Exercises:** FS-11 §6 rule 1 — the `formatting` scope's certification, whose oracle is **the
values Excel SAVED**. Twenty-five arithmetic and aggregate functions. The conditional aggregates read a shared block at `J2:K11` — ten values mixed in sign and magnitude against three unevenly repeated category labels, so a criterion matching everything and one matching nothing give different answers. Two rows use a **whole-column** reference.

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
| 2 | A=17, B=5 | `MOD(A2,B2)` | `2` | MOD | certified | positive dividend |
| 3 | A=-17, B=5 | `MOD(A3,B3)` | `3` | MOD | certified | negative dividend takes the divisor sign |
| 4 | A=-7.5 | `ABS(A4)` | `7.5` | ABS | certified | negative |
| 5 | A=2.3450000000000002, B=2 | `ROUND(A5,B5)` | `2.35` | ROUND | certified | two places |
| 6 | A=2.5, B=0 | `ROUND(A6,B6)` | `3` | ROUND | certified | half away from zero, positive |
| 7 | A=-2.5, B=0 | `ROUND(A7,B7)` | `-3` | ROUND | certified | half away from zero, negative |
| 8 | A=2.3410000000000002, B=2 | `ROUNDUP(A8,B8)` | `2.3499999999999996` | ROUNDUP | not-certified | away from zero, positive. MEASURED: Excel saved 2.3499999999999996 and the engine answers 2.35 — one ulp apart. FS-11 OPEN-9 is the formatting scope tolerance question and its documented fallback is bit-identical, so this row is a mismatch rather than a rounding detail |
| 9 | A=-2.3410000000000002, B=2 | `ROUNDUP(A9,B9)` | `-2.3499999999999996` | ROUNDUP | not-certified | away from zero, negative. MEASURED: -2.3499999999999996 against -2.35, the same ulp |
| 10 | A=2.3490000000000002, B=2 | `ROUNDDOWN(A10,B10)` | `2.34` | ROUNDDOWN | certified | toward zero, positive |
| 11 | A=-2.3490000000000002, B=2 | `ROUNDDOWN(A11,B11)` | `-2.34` | ROUNDDOWN | certified | toward zero, negative |
| 12 | A=-2.9 | `INT(A12)` | `-3` | INT | certified | floors rather than truncates |
| 13 | A=2.9 | `INT(A13)` | `2` | INT | certified | positive |
| 14 | A=3, B=9, C=1, D=5 | `MIN(A14:D14)` | `1` | MIN | certified | over a range |
| 15 | A=3, B=9, C=1, D=5 | `MAX(A15:D15)` | `9` | MAX | certified | over a range |
| 16 | A=3, B=9, C=1, D=5 | `SUM(A16:D16)` | `18` | SUM | certified | over a range |
| 17 | A=1.1000000000000001, B=2.2000000000000002, C=3.3 | `SUM(A17:C17)` | `6.6` | SUM | certified | binary floating point — the bit-identity edge |
| 18 |  | `SUM($J$2:$J$11)` | `29.75` | SUM | certified | the shared value block |
| 19 |  | `SUMIF($K$2:$K$11,"a",$J$2:$J$11)` | `8` | SUMIF | certified | text criterion, separate sum range |
| 20 | A=5 | `SUMIF($J$2:$J$11,">="&A20)` | `40` | SUMIF | certified | criterion built by concatenation |
| 21 |  | `SUMIFS($J$2:$J$11,$K$2:$K$11,"b")` | `3.75` | SUMIFS | certified | one criterion pair |
| 22 | A=0 | `SUMIFS($J$2:$J$11,$J$2:$J$11,">="&A22,$K$2:$K$11,"a")` | `17` | SUMIFS | certified | two criterion pairs, one concatenated |
| 23 |  | `SUMPRODUCT($J$2:$J$6,$J$7:$J$11)` | `-79.5` | SUMPRODUCT | certified | two equal-length vectors |
| 24 |  | `COUNT($J$2:$J$11)` | `10` | COUNT | certified | numbers only |
| 25 |  | `COUNTA($K$2:$K$11)` | `10` | COUNTA | certified | text counts |
| 26 |  | `COUNTIF($K$2:$K$11,"a")` | `4` | COUNTIF | certified | text criterion |
| 27 | A=0 | `COUNTIF($J$2:$J$11,">"&A27)` | `6` | COUNTIF | certified | criterion built by concatenation |
| 28 |  | `COUNTIFS($K$2:$K$11,"c",$J$2:$J$11,">0")` | `2` | COUNTIFS | certified | two criterion pairs |
| 29 |  | `AVERAGE($J$2:$J$11)` | `2.9750000000000001` | AVERAGE | certified | the shared value block |
| 30 | A=3, B=9, C=1, D=5 | `AVERAGE(A30:D30)` | `4.5` | AVERAGE | certified | over a range |
| 31 |  | `SUM(A:A)` | `12.945` | SUM | not-certified | WHOLE-COLUMN reference. MEASURED: Excel saved 12.945 and the engine answers 12.944999999999995 — the reference itself resolves (COUNTA(A:A) below agrees exactly); what differs is float ACCUMULATION over twenty terms, which is FS-11 OPEN-9 |
| 32 |  | `COUNTA(A:A)` | `21` | COUNTA | certified | WHOLE-COLUMN reference, the header text included |
| 33 |  | `MIN($J$2:$J$11)` | `-8` | MIN | certified | negative minimum |
| 34 |  | `MAX($J$2:$J$11)` | `12` | MAX | certified | the shared value block |
| 35 | B=2.1 | `ROUNDUP(B35,0)` | `3` | ROUNDUP | certified | to a whole number, positive. From here on column A stays empty, because two rows above read all of it |
| 36 | B=-2.1 | `ROUNDUP(B36,0)` | `-3` | ROUNDUP | certified | to a whole number, negative |
| 37 | B=2.3410000000000002, C=2 | `ROUNDUP(B37,C37)=2.35` | `TRUE` | ROUNDUP | certified | the last bit of rows 8 and 9 does not show in a comparison, which reads fifteen digits |
| 38 | B=-2.9 | `TRUNC(B38)` | `-2` | TRUNC | certified | toward zero where INT goes down |
| 39 | B=2.3490000000000002, C=2 | `TRUNC(B39,C39)` | `2.34` | TRUNC | certified | two places |
| 40 | B=3, D=5 | `COUNTBLANK(A40:D40)` | `2` | COUNTBLANK | certified | two empty cells of four |
| 41 | B=2 | `LARGE($J$2:$J$11,B41)` | `10` | LARGE | certified | the second largest |
| 42 | B=2 | `SMALL($J$2:$J$11,B42)` | `-4.5` | SMALL | certified | the second smallest |
| 43 | B=99 | `SMALL($J$2:$J$11,B43)` | `#NUM!` | SMALL | certified | more than there are, so #NUM! |
| 44 |  | `MEDIAN($J$2:$J$11)` | `4.125` | MEDIAN | certified | an even count: the mean of the middle two |
| 45 | B=9, C=1, D=5 | `MEDIAN(B45:D45)` | `5` | MEDIAN | certified | an odd count |
| 46 | B=7 | `RANK(B46,$J$2:$J$11)` | `3` | RANK | certified | counted from the largest |
| 47 | B=7 | `RANK(B47,$J$2:$J$11,1)` | `8` | RANK | certified | counted from the smallest |
| 48 | B=8 | `RANK(B48,$J$2:$J$11)` | `#N/A` | RANK | certified | a number that is not among them, so #N/A |
| 49 | B=4 | `ISEVEN(B49)` | `TRUE` | ISEVEN | certified | the stripes of a table: ISEVEN(ROW()) |
| 50 | B=-3.7 | `ISODD(B50)` | `TRUE` | ISODD | certified | the part after the point does not count |
| 51 |  | `SUMPRODUCT(($K$2:$K$11="a")*$J$2:$J$11)` | `8` | SUMPRODUCT | certified | a comparison cell by cell, the usual form |
| 52 |  | `COUNTIF($J$2:$J$11,B52)` | `1` | COUNTIF | certified | an empty criterion cell is the number 0 |
| 53 | B=1000000 | `INT(B53*1.1)` | `1100000` | INT | certified | 1.1 million, one bit short of it: INT reads fifteen digits |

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

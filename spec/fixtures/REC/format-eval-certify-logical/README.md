# REC/format-eval-certify-logical

**Exercises:** FS-11 §6 rule 1 — the `formatting` scope's certification, whose oracle is **the
values Excel SAVED**. Seventeen logical functions over inputs that include a cached `#DIV/0!` and a cached `#N/A`, which is FS-11 §2.7 (a)'s "a formula cell contributes its cached value only" used as an input rather than asserted about.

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
| 2 | A=TRUE, B=TRUE | `AND(A2,B2)` | `TRUE` | AND | certified | both TRUE |
| 3 | A=TRUE, B=FALSE | `AND(A3,B3)` | `FALSE` | AND | certified | one FALSE |
| 4 | A=TRUE, B=FALSE, C=TRUE | `AND(A4,B4,C4)` | `FALSE` | AND | certified | three operands |
| 5 | A=1, B=0 | `AND(A5,B5)` | `FALSE` | AND | certified | numbers coerced to logicals |
| 6 | A=FALSE, B=FALSE | `OR(A6,B6)` | `FALSE` | OR | certified | both FALSE |
| 7 | A=FALSE, B=TRUE | `OR(A7,B7)` | `TRUE` | OR | certified | one TRUE |
| 8 | A=TRUE | `NOT(A8)` | `FALSE` | NOT | certified | negation |
| 9 | A=5, B=3 | `IF(A9>B9,"bigger","smaller")` | `"bigger"` | IF | certified | text branches |
| 10 | A=5, B=3 | `IF(A10<B10,A10,B10)` | `3` | IF | certified | number branches |
| 11 | A=1, B=0 | `IFERROR(A11/B11,"caught")` | `"caught"` | IFERROR | certified | the error arm |
| 12 | A=1, B=4 | `IFERROR(A12/B12,"caught")` | `0.25` | IFERROR | certified | the value arm |
| 13 | A==1/0 -> #DIV/0! | `IFERROR(A13,"caught")` | `"caught"` | IFERROR | certified | a CACHED #DIV/0! as the input (FS-11 section 2.7 a) |
| 14 | A==NA() -> #N/A | `_xlfn.IFNA(A14,"absent")` | `"absent"` | IFNA | certified | a CACHED #N/A as the input. A file stores the function with the prefix _xlfn., which is not part of its name |
| 15 | A=7 | `_xlfn.IFNA(A15,"absent")` | `7` | IFNA | certified | the value arm, with the same prefix |
| 16 |  | `ISBLANK(A16)` | `TRUE` | ISBLANK | certified | a genuinely empty cell |
| 17 | A=0 | `ISBLANK(A17)` | `FALSE` | ISBLANK | certified | zero is not blank |
| 18 | A=5 | `ISNUMBER(A18)` | `TRUE` | ISNUMBER | certified | a number |
| 19 | A=five | `ISNUMBER(A19)` | `FALSE` | ISNUMBER | certified | text is not a number |
| 20 | A=five | `ISTEXT(A20)` | `TRUE` | ISTEXT | certified | text |
| 21 | A=5 | `ISTEXT(A21)` | `FALSE` | ISTEXT | certified | a number is not text |
| 22 | A==1/0 -> #DIV/0! | `ISERROR(A22)` | `TRUE` | ISERROR | certified | a cached error |
| 23 | A=5 | `ISERROR(A23)` | `FALSE` | ISERROR | certified | a number is not an error |
| 24 | A=TRUE | `ISLOGICAL(A24)` | `TRUE` | ISLOGICAL | certified | a boolean |
| 25 | A=1 | `ISLOGICAL(A25)` | `FALSE` | ISLOGICAL | certified | one is not TRUE |
| 26 |  | `AND(TRUE(),NOT(FALSE()))` | `TRUE` | AND,TRUE,NOT,FALSE | certified | the two nullary constants |
| 27 |  | `OR(FALSE(),TRUE())` | `TRUE` | OR,TRUE,FALSE | certified | the two nullary constants again |
| 28 | A=3, B=4 | `IF(AND(A28>0,B28>0),"both","not")` | `"both"` | IF,AND | certified | nesting |
| 29 | A=3, B=-4 | `IF(OR(A29<0,B29<0),"some","none")` | `"some"` | IF,OR | certified | nesting |
| 30 | A==1/0 -> #DIV/0! | `ISERR(A30)` | `TRUE` | ISERR | certified | a cached #DIV/0! |
| 31 | A==NA() -> #N/A | `ISERR(A31)` | `FALSE` | ISERR | certified | #N/A is the one error it does not count |
| 32 | A==NA() -> #N/A | `ISNA(A32)` | `TRUE` | ISNA | certified | a cached #N/A |
| 33 | A==1/0 -> #DIV/0! | `ISNA(A33)` | `FALSE` | ISNA | certified | another error is not #N/A |
| 34 |  | `NA()` | `#N/A` | NA | certified | the error itself |
| 35 | A=5 | `ISNONTEXT(A35)` | `TRUE` | ISNONTEXT | certified | a number |
| 36 | A=five | `ISNONTEXT(A36)` | `FALSE` | ISNONTEXT | certified | text |
| 37 |  | `ISNONTEXT(A37)` | `TRUE` | ISNONTEXT | certified | an empty cell is no text |
| 38 | A=five, B=TRUE | `AND(A38:B38)` | `TRUE` | AND | certified | over a range a text does not count |
| 39 | A=five, C=0 | `OR(A39:C39)` | `FALSE` | OR | certified | nor do a text and an empty cell here |
| 40 | A=FALSE | `AND(A40,1/0)` | `#DIV/0!` | AND | certified | every argument is looked at, so the error is the answer |
| 41 | B=5 | `IF(A41,B41)` | `FALSE` | IF | certified | the branch left out is FALSE |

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

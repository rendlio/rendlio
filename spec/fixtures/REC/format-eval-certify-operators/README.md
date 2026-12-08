# REC/format-eval-certify-operators

**Exercises:** FS-11 §6 rule 1 — the `formatting` scope's certification, whose oracle is **the
values Excel SAVED**. Every operator FS-11 §2.7 reaches, and the coercions §2.7 (a) declines to invent: what a **Blank**, a **boolean**, a **numeral-as-text** and a **cached error** do inside arithmetic, concatenation and comparison — "the engine's semantics, which §6 rule 1's certification fixtures settle function by function against the value Excel saved".

**Every row here certifies an operator, so the `functions` column is empty throughout and this family adds nothing to `scopes.formatting`.** What it adds is evidence: three of its rows are the measured coercion divergences the memo records.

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
| 2 | A=5, B=5 | `A2=B2` | `TRUE` |  | certified | equality |
| 3 | A=5, B=6 | `A3<>B3` | `TRUE` |  | certified | inequality |
| 4 | A=5, B=6 | `A4<B4` | `TRUE` |  | certified | less than |
| 5 | A=5, B=5 | `A5<=B5` | `TRUE` |  | certified | less than or equal |
| 6 | A=7, B=6 | `A6>B6` | `TRUE` |  | certified | greater than |
| 7 | A=7, B=7 | `A7>=B7` | `TRUE` |  | certified | greater than or equal |
| 8 | A=7, B=6 | `A8+B8` | `13` |  | certified | addition |
| 9 | A=7, B=6 | `A9-B9` | `1` |  | certified | subtraction |
| 10 | A=7, B=6 | `A10*B10` | `42` |  | certified | multiplication |
| 11 | A=7, B=2 | `A11/B11` | `3.5` |  | certified | division |
| 12 | A=2, B=10 | `A12^B12` | `1024` |  | certified | exponentiation |
| 13 | A=50 | `A13%` | `0.5` |  | certified | the postfix percent operator |
| 14 | A=ab, B=cd | `A14&B14` | `"abcd"` |  | certified | string concatenation |
| 15 | A=7 | `-A15` | `-7` |  | certified | unary minus |
| 16 | A=2, B=3, C=4 | `A16+B16*C16` | `14` |  | certified | precedence: * binds tighter than + |
| 17 | A=2, B=3, C=4 | `(A17+B17)*C17` | `20` |  | certified | parentheses override it |
| 18 | A=2 | `-A18^2` | `4` |  | certified | precedence: unary minus binds TIGHTER than ^ in Excel, so this is (-2)^2 |
| 19 | B=5 | `A19+B19` | `5` |  | certified | a Blank coerces to 0 in arithmetic |
| 20 |  | `A20&"x"` | `"x"` |  | certified | a Blank coerces to the empty string in concatenation |
| 21 |  | `A21=0` | `TRUE` |  | certified | a Blank compares equal to 0 |
| 22 |  | `A22=""` | `TRUE` |  | certified | and equal to the empty string |
| 23 | A=TRUE, B=1 | `A23+B23` | `2` |  | certified | TRUE coerces to 1 in arithmetic |
| 24 | A=TRUE | `A24=1` | `FALSE` |  | not-certified | MEASURED: Excel saves FALSE — its cross-type ordering puts every boolean above every number — and the engine answers TRUE, comparing TRUE numerically as 1 |
| 25 | A=="5" -> 5, B=5 | `A25+B25` | `10` |  | certified | a numeral as TEXT coerces in arithmetic |
| 26 | A=="5" -> 5, B=5 | `A26=B26` | `FALSE` |  | not-certified | MEASURED: Excel saves FALSE — a text 5 and a number 5 are different types and never equal — and the engine answers TRUE, coercing the text first |
| 27 | A=abc, B=1 | `A27+B27` | `#VALUE!` |  | certified | text that is not a numeral gives #VALUE! |
| 28 | A=1, B=0 | `A28/B28` | `#DIV/0!` |  | certified | gives #DIV/0! |
| 29 | A==NA() -> #N/A, B=1 | `A29+B29` | `#N/A` |  | certified | a cached #N/A propagates |
| 30 | A==NOSUCHFUNCTION() -> #NAME? | `A30&""` | `#NAME?` |  | not-certified | MEASURED: Excel saves the ERROR #NAME?; the engine answers the TEXT "#NAME?". The error DID reach the engine as an error (FS-11 OPEN-10 implemented fallback); what diverges is the engine concatenation operator, which stringifies it where Excel propagates it |
| 31 | A=b, B=a | `A31>B31` | `TRUE` |  | certified | text ordering |
| 32 | A=a, B=A | `A32=B32` | `TRUE` |  | certified | text equality is case-insensitive |
| 33 | A=TRUE, B=FALSE | `A33>B33` | `TRUE` |  | certified | boolean ordering |
| 34 | A=5, B=a | `A34<B34` | `TRUE` |  | certified | Excel's cross-type ordering: every number sorts below every text |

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
measured against `scopes.formatting` in `spec/recalc-profile-v1.yaml`. No `certifiedBy` anchor names
this workbook and none can: its rows certify OPERATORS, which have no function identifier, and every
`scopes.formatting` entry is a function.

```bash
dotnet test tests/Rendlio.Ooxml.Tests
```

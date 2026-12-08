# REC/format-eval-certify-lookup

**Exercises:** FS-11 §6 rule 1 — the `formatting` scope's certification, whose oracle is **the
values Excel SAVED**. Nine lookup and reference functions over four blocks laid out for four shapes: a sorted vertical table (`J2:L11`), an **unsorted** one (`N2:O6`) for the approximate-match edge row, a horizontal one (`Q1:U2`) for `HLOOKUP`, and a **descending** column (`W2:W11`) for match type `-1`.

The `ROW()` and `COLUMN()` rows carry no argument, so their answer **is** the origin — which makes them the two rows that pin where the expression was anchored rather than what it computed.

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
| 2 | A=3 | `INDEX($K$2:$K$11,A2)` | `"c"` | INDEX | certified | one-dimensional, by position |
| 3 | A=2, B=3 | `INDEX($J$2:$L$11,A3,B3)` | `2` | INDEX | certified | two-dimensional |
| 4 | A=30 | `MATCH(A4,$J$2:$J$11,0)` | `3` | MATCH | certified | match type 0 — exact |
| 5 | A=35 | `MATCH(A5,$J$2:$J$11,1)` | `3` | MATCH | certified | match type 1 — largest value at most the key, ascending data |
| 6 | A=35 | `MATCH(A6,$W$2:$W$11,-1)` | `7` | MATCH | certified | match type -1 — smallest value at least the key, DESCENDING data |
| 7 | A=5 | `MATCH(A7,$J$2:$J$11,0)` | `#N/A` | MATCH | certified | below the range, exact, so #N/A |
| 8 | A=40 | `VLOOKUP(A8,$J$2:$L$11,2,FALSE)` | `"d"` | VLOOKUP | certified | exact match |
| 9 | A=45 | `VLOOKUP(A9,$J$2:$L$11,3,TRUE)` | `4` | VLOOKUP | certified | approximate match on SORTED data |
| 10 | A=45 | `VLOOKUP(A10,$N$2:$O$6,2,TRUE)` | `#N/A` | VLOOKUP | certified | approximate match on UNSORTED data — what Excel saved is recorded, not reasoned about |
| 11 | A=999 | `VLOOKUP(A11,$J$2:$L$11,2,FALSE)` | `#N/A` | VLOOKUP | certified | no exact match, so #N/A |
| 12 | A=3 | `HLOOKUP(A12,$Q$1:$U$2,2,FALSE)` | `"three"` | HLOOKUP | certified | exact match across a row |
| 13 | A=3.5 | `HLOOKUP(A13,$Q$1:$U$2,2,TRUE)` | `"three"` | HLOOKUP | certified | approximate match across a row |
| 14 |  | `ROW($J$5)` | `5` | ROW | certified | an explicit reference |
| 15 |  | `ROW()` | `15` | ROW | certified | NO argument — the answer IS the origin, so this row pins where the expression was anchored |
| 16 |  | `COLUMN($J$5)` | `10` | COLUMN | certified | an explicit reference |
| 17 |  | `COLUMN()` | `5` | COLUMN | certified | NO argument — column E is 5, so this row pins the origin column |
| 18 |  | `ROWS($J$2:$L$11)` | `10` | ROWS | certified | the height of a range |
| 19 |  | `COLUMNS($J$2:$L$11)` | `3` | COLUMNS | certified | the width of a range |
| 20 | A=2 | `CHOOSE(A20,"x","y","z")` | `"y"` | CHOOSE | certified | the second of three |
| 21 | A=30 | `INDEX($L$2:$L$11,MATCH(A21,$J$2:$J$11,0))` | `3` | INDEX,MATCH | certified | the idiom the templates actually use |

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
measured against `scopes.formatting` in `spec/recalc-profile-v1.yaml`. It also resolves this
workbook's `certifiedBy` anchors: an entry naming `#rowN` here has to land on the row that certifies
that function, at the verdict `certified`.

```bash
dotnet test tests/Rendlio.Ooxml.Tests
```

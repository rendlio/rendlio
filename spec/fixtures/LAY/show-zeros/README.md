# LAY/show-zeros

**Exercises:** FS-03 §10 — `sheetView/@showZeros="0"`, the one thing a view states that a page follows, and
FS-01 §3, which reads it from the first view.

**Registered under:** `F-PARSE-worksheet` (FS-01).

## Sheets

`Without` states `showZeros="0"`, `With` states nothing. Both hold the same 31 cells in column A, one a row: a
zero under 24 formats, and seven values that are no zero or only look like one.

On `Without` Excel leaves a zero empty, whatever its format, with two exceptions: a format with three
sections or more for numbers says itself what a zero looks like (`0;-0;"nil"`, the `-` of the accounting
formats), and a zero no section takes is a cell full of `#`. `0.4` under `0`, a text `0` and `FALSE` are
printed.

## Ground truth

Excel 16.0.20625, `en-US`, read as `Range.Text` and printed on 2026-12-29. The table is `Cases` in
`tests/Rendlio.Layout.Tests/ShowZerosFixtureTests.cs`, which also writes the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests -f net10.0 --filter FullyQualifiedName~ShowZerosFixtureTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

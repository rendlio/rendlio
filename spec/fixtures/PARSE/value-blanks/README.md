# PARSE/value-blanks

**Exercises:** FS-01 §4.3 and §5: blanks around a value and around a text, and the four spellings of a boolean.

**Registered under:** `F-PARSE-cell-values`, `F-PARSE-shared-strings` and `F-PARSE-inline-strings` (FS-01).

## Cells

Column A, one a row. A number, an index of a shared text, a boolean, an error or a date has blanks around it, or
holds nothing else, or a boolean is spelled `true` or `false`. The last four rows are texts.

Excel takes the blanks off: `<v>2 </v>` is the third shared text, and a `v` of blanks is an empty cell. A text
keeps the blanks around it only under `xml:space="preserve"`, and each run of it is looked at alone, so `one ` and
` two` are `onetwo`.

## Ground truth

Excel 16.0.20625, `en-US`, read as `Range.Text` and printed on 2026-12-30. The table is `ValueCases` in
`tests/Rendlio.Engine.Tests/OtherProgramsConversionTests.cs`, which also writes the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests --filter FullyQualifiedName~OtherProgramsConversionTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

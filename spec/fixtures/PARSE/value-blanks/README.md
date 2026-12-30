# PARSE/value-blanks

**Exercises:** FS-01 §4.3 and §5: blanks around a value, around a text and around the text of a formula, and the
four spellings of a boolean.

**Registered under:** `F-PARSE-cell-values`, `F-PARSE-shared-strings` and `F-PARSE-inline-strings` (FS-01).

## Cells

Column A, one a row. A number, an index of a shared text, a boolean, an error or a date has blanks around it, or
holds nothing else, or a boolean is spelled `true` or `false`. The last eight rows are texts, three of them from a
formula.

Excel takes the blanks off: `<v>2 </v>` is the third shared text, and a `v` of blanks is an empty cell. A text
keeps the blanks around it only under `xml:space="preserve"`, and each run of it is looked at alone, so `one ` and
` two` are `onetwo`. The text of a formula keeps its blanks also without the attribute, because Excel calculates it
again when it opens the workbook.

## Ground truth

Excel 16.0.20625, `en-US`, read as `Range.Text` and printed on 2026-12-30. The table is `ValueCases` in
`tests/Rendlio.Engine.Tests/OtherProgramsConversionTests.cs`, which also writes the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests --filter FullyQualifiedName~OtherProgramsConversionTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

# PARSE/rich-text-own-font

**Exercises:** FS-01 §5: which font a part of a text is written in when it states only some of its properties, or
none.

**Registered under:** `F-PARSE-rich-text` (FS-01).

## Cells

Column A, one a row, every cell in the same loud font: Arial 16, bold, italic, underlined, struck through, red. The
first font of the workbook is Georgia 9, bold, green. The parts differ in what their `rPr` holds.

A part that states one property takes nothing from the cell: `<sz val="12"/>` alone is Georgia 12, black, not bold.
Without an `rPr`, or with one that is empty or has only `scheme` or `extend`, it is written in the cell's font, but
only until another part of the same text has stated a property; from then on it is in the first font of the
workbook.

## Ground truth

Excel 16.0.20625, `en-US`, read as `Range.Characters(...).Font` and printed on 2026-12-29. The table is `PartCases`
in `tests/Rendlio.Engine.Tests/OtherProgramsConversionTests.cs`, which also writes the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests --filter FullyQualifiedName~OtherProgramsConversionTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

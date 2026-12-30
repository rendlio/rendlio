# CF/text-parts

**Exercises:** FS-04 §6 step 3 on a text whose parts have fonts of their own: what a conditional format changes in
them.

**Registered under:** `F-CF-dxf` (FS-04).

## Cells

Column A, one a row. The cell is Arial 11, black or bold red; the rule on it is bold green, or italic, underlined and
struck through, or "not bold, not italic". The parts state a size, a colour and a typeface each, as Excel writes them
into every part of a text as soon as one word is formatted. Three rows have parts without properties beside them.

Excel asks setting by setting. Where a part has the cell's own bold, italic, underline, strike or colour, the rule's
takes its place; where it has another, that stays. So an ordinary word becomes bold and green, and a red one becomes
bold and stays red.

## Ground truth

Excel 16.0.20625, `en-US`, read from its PDF on 2026-12-30. The table is `RuleCases` in
`tests/Rendlio.Engine.Tests/OtherProgramsConversionTests.cs`, which also writes the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests --filter FullyQualifiedName~OtherProgramsConversionTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

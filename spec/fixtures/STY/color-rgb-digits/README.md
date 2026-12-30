# STY/color-rgb-digits

**Exercises:** FS-01 §6.7 rule 2: a colour's `@rgb` with fewer than eight digits, as many programs write it.

**Registered under:** `F-STY-fills-pattern`, `F-STY-fonts` and `F-STY-borders` (FS-01).

## Cells

Column A, one a row; column B names what stands there. Rows 1 to 8 are solid fills whose `@rgb` has eight,
seven, six, five, three and two digits. Rows 9 to 12 have six digits in the palette (`indexedColors`), in a
font, in a run of a text and in a border.

Excel reads the text as one hexadecimal number and takes its last six digits: `A7CDF0`, `FFA7CDF0` and
`00A7CDF0` are the same light blue, and `CDF` is `000CDF`.

## Ground truth

Excel 16.0.20625, `en-US`, read from the opened workbook and printed on 2026-12-29. The table is `ColourCases`
in `tests/Rendlio.Engine.Tests/OtherProgramsConversionTests.cs`, which also writes the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests --filter FullyQualifiedName~OtherProgramsConversionTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

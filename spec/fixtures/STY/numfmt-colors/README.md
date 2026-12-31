# STY/numfmt-colors

**Exercises:** FS-02 §14: `[Color1]` to `[Color56]` under the default palette, and whose colour a cell takes
when a code has several sections.

**Registered under:** `F-NUM-color` (FS-02).

## Cells

Column A, one a row, in a dark blue font; column B names the format code.

- Rows 1 to 56: the number N under `[ColorN]0`. `[ColorN]` is index `N + 7` of the palette, so `[Color10]`
  is green (`008000`). Up to `[Color8]` index `N - 1` holds the same colour, and from `[Color9]` on it does not.
- Rows 57 to 69: a colour in one section of two, three and four, and under conditions. The other sections
  print in the font's colour.
- Rows 70 to 76: a text, `TRUE` and `#N/A` under a code without a section for texts. A text and a boolean take
  the colour of the first section when that is `General` and nothing else; an error never does.
- Rows 77 and 78: `[Color10]@` colours a text and leaves a number alone.
- Row 79: the name `[Green]` is `00FF00`, another green than `[Color10]`.

A palette of the workbook's own is the subject of `NUM/colors`.

## Ground truth

Excel 16.0.20625, `en-US`, printed on 2026-12-30, the colours read from its PDF. The tables are `Colours` and
`Sections` in `tests/Rendlio.Engine.Tests/NumberColourConversionTests.cs`, which also writes the workbook:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests --filter FullyQualifiedName~NumberColourConversionTests
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

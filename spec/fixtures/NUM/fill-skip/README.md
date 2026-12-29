# NUM/fill-skip

**Exercises:** FS-02 §17 and §4 — the `*x` fill and the `_x` skip, as segments the engine emits and layout resolves.

**Registered under:** `F-NUM-fill-skip` (FS-02).

## Cells

`·` marks a space and `⌴(x)` the room of the character x, printed empty. `fill(x)` repeats x over what is left
of the column. Column A is twenty characters wide, so that every fill has room.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `1234.567` | `0.00_);(0.00)` | `1234.57⌴())` | — | §18 row 50 — the room of a `)` the cell does not draw |
| `A2` | `-1234.567` | `0.00_);(0.00)` | `(1234.57)` | — | the negative section, which draws it: the digits of both line up |
| `A3` | `1234.567` | `_($* #,##0.00_)` | `⌴(()$fill( )1,234.57⌴())` | — | the accounting shape: skip, literal, fill and skip in one section |
| `A4` | `1234.567` | `_(* #,##0.00*-_)` | `⌴(()1,234.57fill(-)⌴())` | W2108 | of two fills the last one counts |
| `A5` | `44927` | `_(m/d/yyyy*-_)` | `⌴(()1/1/2023fill(-)⌴())` | — | the same tokens in a date section |

## Ground truth

Excel 16.0.20625 prints exactly these strings: every cell was read as `Range.Text` in a wide column, with
`en-US` settings, on 2026-12-29. The rules behind them are the sections of FS-02 named above.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, the same bytes on every machine;
`NumFixtureRegeneration` compares them and `spec/excel-verdicts.json` pins them by SHA-256. Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

# NUM/text-at

**Exercises:** FS-02 §12 — text values, `@`, and a number under a code that has text sections alone.

**Registered under:** `F-NUM-text` (FS-02).

## Cells

Every result has class `Text`; of them only the numbers of A2, A9 and A10 may be hash-filled (§17 rule 1). `·` marks a space and `⌴(x)` the room of the character x, printed empty.

| cell | value | format code | prints | reported | why it is here |
|---|---|---|---|---|---|
| `A1` | `abc` | `0.00;;;"--"@"--"` | `--abc--` | — | §18 row 40 — the fourth section takes the text |
| `A2` | `5` | `"Qty: "@` | `5` | — | §18 row 41 — a number ignores a code of text sections alone and prints as `General` |
| `A3` | `ab` | `@"-"@` | `ab-ab` | — | each `@` prints the text in full |
| `A4` | `abc` | `;;;"hidden"` | `hidden` | — | a text section without an `@` shows its literals and hides the text |
| `A5` | `abc` | `0.00` | `abc` | — | no text section: the text as it stands |
| `A6` | `abc` | `[Red]"("@")"` | `(abc)` in red | — | the text section's colour is the cell's |
| `A7` | `x` | `@*-` | `xfill(-)` | — | a fill stays a fill; layout counts it |
| `A8` | `x` | `_(@` | `⌴(()x` | — | so does a skip |
| `A9` | `1234.567` | `@` | `1234.567` | — | `General`'s decimal branch |
| `A10` | `1234567890123` | `@` | `1.23457E+12` | — | and its scientific one |

In a column too narrow for it such a number is shortened and then hashed (FS-02 §12 rule 4).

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

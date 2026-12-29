# LAY/default-paper

**Exercises:** FS-03 §5.1 — a sheet that names no paper prints on the run's default paper, FS-10 §2's
`--default-paper` — and paper codes 2 and 10.

**Registered under:** `F-LAY-paper` (FS-03).

## Sheets

| Sheet | Markup | As it is | With `--default-paper a4` |
|---|---|---|---|
| `NoPageSetup` | no `pageSetup` | Letter | A4 |
| `NoCode` | `orientation="landscape"`, no `paperSize` | Letter, landscape | A4, landscape |
| `CodeZero` | `paperSize="0"` | Letter | A4 |
| `LetterSmall` | `paperSize="2"` | Letter | Letter |
| `A4Small` | `paperSize="10"` | A4 | A4 |
| `Legal` | `paperSize="5"` | Legal | Legal |

One page each. No sheet earns a warning, in either run.

## Ground truth

Excel 16.0.20625 on 2026-12-29, "Microsoft Print to PDF" holding A4: `NoPageSetup` and `CodeZero` on A4, the
printer's paper; `NoCode` on Letter, landscape; the other three as in the table. FS-03 §5.1 says why the first
three are one case here.

The workbook is written by `tests/Rendlio.Ooxml.Tests/LayoutFixtures.cs`:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration.Rewrites_the_LAY
```

The tests are in `tests/Rendlio.Layout.Tests/DefaultPaperFixtureTests.cs` and, through the command line, in
`tests/Rendlio.Cli.Tests/DefaultPaperCommandTests.cs`.

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.

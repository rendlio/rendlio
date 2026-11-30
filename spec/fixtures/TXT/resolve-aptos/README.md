# `TXT/resolve-aptos`

**Exercises** — FS-06 §3's two `missing-default` rows, reached through FS-06 §1 step 4: a workbook
asks for `Aptos` and `Aptos Narrow`, the table answers with Carlito, and the report says plainly
that Carlito is **not** metric-compatible with either.

**Feature ids** — `F-TXT-metric-subst`.

**Warning codes** — `W5001` (warn), twice: once per requested family.

**FS anchors** — FS-06 §3 (the table and its warning column), FS-06 §1 (the resolution order and
the reporting contract), FS-09 §3 (what `approximated` means).

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, four cells, whose style records name `Aptos` in Regular and Bold and `Aptos Narrow` in Regular and Italic |

**No `fonts/` directory**, for the reason its sibling `TXT/resolve-metric-subst` has none: step 4 is
reached only once steps 1–3 have all declined.

## The two things this fixture is for

**1. W5001 says what the reader will actually see.** Aptos and Aptos Narrow are Excel's post-2024
default families and have **no metric-compatible open substitute at all** — Carlito is metrically
Calibri, not Aptos. So §3 gives these rows `missing-default` and the warn-level W5001, whose message
states that glyph shapes differ from Excel and line breaks may drift — and, since FS-03 OPEN-1's
sweep measured Excel's own MDW for both families, that column widths follow Excel's own metrics
where they have been measured. That is the whole difference between this fixture and
`resolve-metric-subst`, where the substitute preserves the metrics and the code is the info-level
W5002.

**2. A step-4 hit is not a step-5/6 one.** FS-06 §1's reporting contract gives `fonts.missing[]` to
"fonts requested but resolved only by step 5/6". Step 4 found a substitute, so **neither family
appears in `fonts.missing[]`** — including these two, whose reason is spelled `missing-default`. The
reason names what happened to the *request*; the list names what happened to the *chain*, and they
are not the same question. The suite asserts the empty list and then asserts the control: with §3's
table removed, the very same four requests reach step 6 and both families do appear.

## Provenance

**Hand-authored, byte by byte.** Same generator, same rebuild command and the same package shape as
[`TXT/resolve-metric-subst`](../resolve-metric-subst/README.md) — five `font` records rather than
nine, the theme part schema-complete for the same measured reason (`spec/fixtures/README.md` §3):

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

`Aptos Narrow` carries a space, so the table's exact-string rule has something to do here: `Aptos`
is a row and `Aptos Narrow` is a *different* row rather than a prefix match of the first, and
`Aptos Narrow Bold` is neither.

## Assertions

`tests/Rendlio.Text.Tests/ResolveFixtureTests.cs`, class `ResolveAptosFixtureTests`:

| case | what it pins |
|---|---|
| the workbook asks for both Aptos families | the fixture's own premise |
| both families resolve to Carlito as `missing-default` | `Source = MetricSubstitute`, `UsedFamily = Carlito`, reason `missing-default`, the requested style honoured, `SourceSha256` equal to the manifest's digest for that bundled face; `fonts.substitutions[]` is the two rows; `W5001` ×2 at severity `warn`, with the drift sentence in the message; `F-TXT-metric-subst` `approximated`, one occurrence per cell; `fonts.missing[]` **empty** |
| without step 4 the same workbook would report the families as missing | the control that gives the empty list its edge — with §3's table removed the requests reach step 6, `fonts.missing[]` names both families and the warning becomes W5003 |

The six rows themselves are pinned against FS-06 §3's own table in
`tests/Rendlio.Text.Tests/MetricSubstitutionTableTests.cs`.

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence** — FS-01 §6 and FS-03
are both unmerged, so nothing can walk this workbook end to end. The targeted assertions above are
what satisfy the registry's REG005 in the meantime.

## Excel

Desktop Excel opens this workbook: an ordinary package, nothing in it meant to be refused. The row
in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.

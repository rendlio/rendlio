# `TXT/family-class-fallback`

**Exercises** — FS-06 §1 **step 5b**: a family with no §3 row that no source carries is sorted into
serif, monospace or sans and answered with the bundled family of that class.

**Feature ids** — `F-TXT-resolution`.

**Warning codes** — `W5003` (warn) ×3, one per requested family. Deliberately the **same** code step
6 raises: 5b changes which face a user gets, not how honestly they are told about it.

**FS anchors** — FS-06 §1 step 5b (the rule, the class table and the three targets), FS-06 §1's
reporting contract (`fonts.missing[]` is for families "resolved only by step 5/5b/6"), FS-06 §2 (the
three target families), `docs/adr/018-bundled-metric-substitutes.md`.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, four cells: `Garamond` in Regular and Bold, `Consolas`, and `Tw Cen MT` |

**No `fonts/` directory, and here the reason is sharper than usual.** Step 5b has two signals, and
the one it asks first is *the requested face's own `OS/2`* — reachable only when a source this
conversion consulted offered faces carrying the family and FS-06 §1's fsType gate refused every one
of them. A face beside this workbook would put the fixture on that branch. It is about the other one:
the **published name table**, which is what answers when there is no face to read.
`tests/Rendlio.Text.Tests/FamilyClassTableTests.cs` carries the `OS/2` branch, over faces written for
it.

## Why these three families

One per class, and each chosen because it is the case that could go wrong:

| cell | class | resolves to | why this family |
|---|---|---|---|
| `Garamond` | serif | Liberation Serif | The ordinary serif case, and the one the invoice templates in the corpus actually carry. Before step 5b it rendered in a sans. |
| `Consolas` | monospace | Liberation Mono | A fixed-pitch family with no §3 row. `sFamilyClass` has no monospace class at all, so nothing but a stated table or a `panose` reading can get this right. |
| `Tw Cen MT` | sans (the default) | Carlito | **The cell that keeps the table honest.** Twentieth Century is a geometric sans whose name reads like a serif's. A table built from a token heuristic — "anything old-sounding is a serif" — would get it wrong, and this is where that would show. It is in no row, so it takes the default. |

**Garamond twice, Regular and Bold**, because that is the difference step 5b makes on the page rather
than in the report. Step 6 resolves to Carlito **Regular** by definition — it is a face, not a family
— so a bold cell in a family nobody carries used to lose its weight as well as its shape. 5b matches
the class's family through §1's ordinary style rule, so the bold survives and the two cells are two
`IrFontId`s and two subsets.

## What step 5b does not change

Every line of the report is step 6's, verbatim: reason `fallback`, `W5003` ("not available; fell back
to"), and the family appended to `fonts.missing[]`. The requested family really is absent and
`--fonts-dir` really is the remedy — a better-shaped face is not a resolved request, and FS-00 §10's
no-silent-approximation rule is not satisfied by a substitution that looks convincing.

## Provenance

**Hand-authored, byte by byte.** The generator is `tests/Rendlio.Text.Tests/TextFixtures.cs`, over
the raw ZIP writer in `Rendlio.Harness`;
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the committed
bytes to it. To rebuild:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

An ordinary OPC package: content types, package and workbook relationships, one worksheet, a style
table of five `font` records (the Normal `Calibri` record every workbook owes, then one per cell),
and a schema-complete theme part — `a:ea`/`a:cs` beside `a:latin`, and every `a:fmtScheme` style list
at `CT_StyleMatrix`'s minimum of three entries.

## Assertions

`tests/Rendlio.Text.Tests/FamilyClassFallbackFixtureTests.cs`:

| case | what it pins |
|---|---|
| the workbook names three families step 4 has no row for | the premise: a family §3 answered would never reach 5b, and every assertion below would be about step 4 instead |
| each family lands on the bundled face of its own class | the class the name table assigned and the family that class targets, asserted separately so a repointed class and a reclassified family fail differently; plus the vendored digest of the exact face |
| the bold Garamond cell keeps its weight, which step 6 could not | the visible half of the change: two faces, two `IrFontId`s, no W5009 |
| every cell is still reported as the fallback it is | the honesty half: three `fonts.substitutions[]` rows with reason `fallback`, three `W5003`s verbatim, all three families in `fonts.missing[]`, no `W5002` and no `F-TXT-metric-subst` |
| without the name table all four cells would be sans | the control. With the table emptied (`NoFamilyClassNames`), 5b still answers — sans is its default — so all three families land on Carlito and **the compat report is byte-for-byte the same**. That is the state 5b exists to improve on, and it is why the improvement has to be asserted on the face and not on the report |

The table's rows, its exact-string comparison rule, its three targets and the `OS/2` branch are
pinned in `tests/Rendlio.Text.Tests/FamilyClassTableTests.cs`, which reads the families out of
FS-06 §1 rather than restating them.

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence** — FS-01 §6 and FS-03
are both unmerged, so nothing can walk this workbook end to end. The targeted assertions above are
what satisfy the registry's REG005 in the meantime.

## Excel

Desktop Excel opens this workbook: it is an ordinary package and nothing in it is meant to be
refused. Whether the host has Garamond, Consolas or Tw Cen MT installed changes what Excel draws and
nothing about what Rendlio does — the engine does not read the machine's font set (FS-06 §1 step 2,
default off), which is the premise the whole fixture rests on. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins the verdict to these exact bytes.

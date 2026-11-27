# `TXT/resolve-fstype-restricted`

**Exercises** — FS-06 §1's fsType gate: a face whose `OS/2.fsType` has the restricted-embedding bit
and no editable bit is rejected for resolution, `W5008` is emitted, and resolution continues to the
next source.

**Feature ids** — `F-TXT-resolution`.

**Warning codes** — `W5008` (warn), and `W5003` (warn) where the fall-through ends.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, two cells, whose style records name `Rendlio Fixture Restricted` in Regular (`A1`) and in Bold (`A2`) |
| `fonts/RendlioFixtureRestricted-Regular.ttf` | that family — with `OS/2.fsType = 0x0002` |

## Provenance of the face

**Written byte by byte, with the restricted `fsType` written rather than patched in.** The generator
is `tests/Rendlio.Text.Tests/TextFixtures.cs`, over the sfnt writer in
`tests/Rendlio.Text.Tests/SyntheticSfnt.cs`, and
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the committed
bytes to it. To rebuild:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

It is the same complete 696-byte TrueType shape as the sibling fixture's face — `OS/2`, `cmap`,
`glyf`, `head`, `hhea`, `hmtx`, `loca`, `maxp`, `name`, `post` — and differs from it in exactly two
things: the family it names, and

- **`OS/2.fsType = 0x0002`** — bit 1 set, with neither the installable (no licence bit at all) nor
  the editable (`0x0008`) permission beside it. That is the value FS-06 §1's gate names, and the
  only reason this face is not used.

**No bundled face was patched to produce it.** Every bundled family ships under the SIL OFL with its
name *reserved*; a modified copy of any of them sitting beside the pristine vendored set would turn
`src/Rendlio.Text/Assets/manifest.json`'s provenance into something a reader has to check rather
than read. Nothing here is derived from them.

**Licence.** Written for this repository, from the sfnt format, deriving nothing from any
third-party font — so no upstream licence attaches to it and it needs no row in
`spec/dependency-policy.json` or in `docs/adr/011-bundled-fonts-carlito-caladea.md`. The
vendored-asset provenance those two govern is `src/Rendlio.Text/Assets/`, which this file is not
part of.

## Assertions

`tests/Rendlio.Text.Tests/ResolveFixtureTests.cs`, class `ResolveFsTypeRestrictedFixtureTests`:

| case | what it pins |
|---|---|
| the premise | the committed face really does declare restricted embedding, and really does match the requested family — read off the bytes, so neither is assumed |
| the gate | the face is skipped and resolution continues; `W5008` (warn) fires once with the FS's wording, located at the requesting cell |
| the fall-through is reported | the next source that has anything to say for this family is step 6, so `W5003` fires too and `fonts.missing[]` names the family — the gate does not swallow the substitution |
| the control | the same face with `fsType` cleared to `0`, in a directory built for the test, resolves from step 1 with an empty report — so the bit is the only thing that stopped it |

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence**, for the reason the
sibling fixture's README gives: FS-01 §6 (workbook style → `FontKey`) and FS-03 (layout) are both
unmerged, so nothing can walk this workbook end to end. The targeted assertions above are what
satisfy the registry's REG005 in the meantime.

## What the next source is, and why that will change

Today the family matches nothing in the bundled set and the FS-06 §3 metric-substitution table is
empty until its own change lands, so "the next step" is step 6 — the last-resort Carlito Regular,
with `W5003`, a `fonts.substitutions[]` row and a `fonts.missing[]` entry. When §3's table arrives,
a *mapped* family would stop at step 4 instead. Neither of this fixture's families is on that table,
so the expectations above do not move; the assertion that would, if it were written against a mapped
family, is deliberately not.

## Excel

Desktop Excel opens this workbook: like its sibling it is an ordinary package with a schema-complete
theme part, and nothing in it is meant to be refused — the restricted permission lives in a font
file beside the workbook, not in the workbook. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.

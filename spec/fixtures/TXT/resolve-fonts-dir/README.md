# `TXT/resolve-fonts-dir`

**Exercises** — FS-06 §1 step 1: a face supplied through `--fonts-dir` / `RENDLIO_FONTS_DIR` answers
a request the bundled set cannot, and the family it answers with then takes FS-06 §1's style
preference order for a style it does not ship.

**Feature ids** — `F-TXT-resolution`, `F-TXT-fonts-dir`, `F-TXT-system-fonts`,
`F-TXT-synthetic-style`.

**Warning codes** — `W5009` (info).

The two `rendered` entries the faithful cases assert are visible under `--diagnose` only: FS-09 §3's convert-mode filter drops `rendered` from a conversion report, so these suites build theirs in Diagnose mode and assert the pipeline rather than the filter.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, two cells, whose style records name `Rendlio Fixture Sans` in Regular (`A1`) and in Bold (`A2`) |
| `fonts/RendlioFixtureSans-Regular.ttf` | the family the workbook asks for — **Regular only** |

`fonts/` is the directory a run points `--fonts-dir` at. It is a subdirectory of the fixture rather
than the fixture root so the workbook and the faces cannot be confused for one another, and so the
scan sees exactly the files this fixture means it to see.

## Provenance of the face

**Written byte by byte; not vendored, and not derived from anything.** The generator is
`tests/Rendlio.Text.Tests/TextFixtures.cs`, over the sfnt writer in
`tests/Rendlio.Text.Tests/SyntheticSfnt.cs`, and
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the committed
bytes to it. To rebuild:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

It is a complete TrueType file — `OS/2`, `cmap`, `glyf`, `head`, `hhea`, `hmtx`, `loca`, `maxp`,
`name`, `post`, in the ascending tag order the format requires — of 672 bytes. Eleven glyphs
(`.notdef` and the ten digits), every one of them empty, every advance 500/1000 em. Nothing about
FS-06 §1 turns on an outline; the tables that carry something are the ones resolution reads:

- `name` IDs 1 and 16 both say `Rendlio Fixture Sans` (Windows platform, BMP encoding, en-US), and
  ID 2 says `Regular`.
- `OS/2.fsSelection` sets REGULAR (`0x0040`) and `head.macStyle` is `0`, so the two style sources
  agree.
- `OS/2.fsType` is `0` — installable embedding, the permissive value. The restricted one is the
  sibling fixture's subject.

The family name is one no vendor ships, so a host's own font set can never satisfy the request by
accident; and it carries a space and mixed case, so the matcher's trim and its case-fold both have
something to do.

**Why not a real font.** Vendoring one would mean either shipping a family Rendlio does not
otherwise need, or editing an existing one — and the bundled set is out of the question: every
family in it ships under the SIL OFL with its name *reserved*, and a modified copy of any of them
sitting beside the pristine vendored set would turn `src/Rendlio.Text/Assets/manifest.json`'s
provenance into something a reader has to check rather than read.

**Licence.** Written for this repository, from the sfnt format, deriving nothing from any
third-party font — so no upstream licence attaches to it and it needs no row in
`spec/dependency-policy.json` or in `docs/adr/011-bundled-fonts-carlito-caladea.md`. The
vendored-asset provenance those two govern is `src/Rendlio.Text/Assets/`, which this file is not
part of.

## Assertions

`tests/Rendlio.Text.Tests/ResolveFixtureTests.cs`, class `ResolveFontsDirFixtureTests`:

| case | what it pins |
|---|---|
| the face answers the request | `Source = UserDir`, `SourceSha256` = the committed face's digest, `SubstitutionReason` null, `IrFontId` 0, and no deviation reported — no warnings, no `fonts.substitutions[]`, no `fonts.missing[]`; `features[]` carries exactly the two `rendered` entries the faithful path owes, `F-TXT-resolution` and `F-TXT-fonts-dir`, which is what backs this fixture's claim on the second id |
| its control | the same key with **no** fonts directory falls past every step that could honour it and is answered by step 5b's sans class (`Source = FamilyClass`, Carlito), so the first case is step 1 answering and not the family being resolvable anyway |
| a bundled family beside it | requesting `Carlito` with the directory present still resolves `Source = Bundled`, silently — `features[]` is `F-TXT-resolution` `rendered` and nothing else, the fonts directory having answered nothing |
| Bold is not shipped | `Source = UserDir` with the family honoured, `UsedBold` false, reason **null** and `fonts.substitutions[]` empty — plus `W5009` (info) and an `F-TXT-synthetic-style` occurrence, `approximated`, whose detail names the emboldening FS-06 §14.1 then applies to the Regular face. The synthesis itself is the subject of `TXT/synthetic-bold` and `TXT/synthetic-oblique`; here it is the downgrade that reaches it |
| system fonts default OFF | a family only the injected step-2 source knows does **not** resolve without `--use-system-fonts`, and does with it — through the seam, never the host's real font set, because FS-06 §1 turns step 2 off precisely so machine state cannot reach the output. Off, the run reports the fall-through's `F-TXT-resolution` `approximated`; on, it reports `F-TXT-system-fonts` `rendered`, which is what backs this fixture's claim on that id |
| determinism | two scans of this directory produce the same faces, the same ids and a byte-identical compat report |

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence**. FS-01 §6 turns a
workbook style record into the `FontKey` FS-06 §1 resolves, and FS-03 places the resolved face; both
are unmerged, so nothing can walk this workbook end to end. The targeted assertions above are what
satisfy the registry's REG005 in the meantime, and `input.xlsx` is the input the end-to-end
assertion will use when the two arrive.

## Excel

Desktop Excel opens this workbook: it is an ordinary package — content types, package and workbook
relationships, one worksheet, a style table naming the family, and a schema-complete theme part
(`a:ea`/`a:cs` beside `a:latin`, and every `a:fmtScheme` style list at `CT_StyleMatrix`'s minimum of
three entries). Nothing in it is meant to be refused. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.
